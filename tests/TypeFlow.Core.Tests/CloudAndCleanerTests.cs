using System.Net;
using System.Text;
using TypeFlow.Core.Models;
using TypeFlow.Core.Services;
using Xunit;

namespace TypeFlow.Core.Tests;

public sealed class CloudAndCleanerTests
{
    [Fact]
    public void SameProviderCleanup_MigratesStaleGroqEndpointAfterOpenAiSwitch()
    {
        var settings = new AppSettings
        {
            CloudSttPreset = CloudProviderPreset.OpenAI,
            CloudSttBaseUrl = AppSettings.GetDefaultCloudStt(CloudProviderPreset.OpenAI).BaseUrl,
            CloudSttApiKey = "speech-key"
        };
        var (endpoint, key, model) = LlmTextCleaner.ResolveEndpoint(settings);
        Assert.Equal("api.openai.com", new Uri(endpoint).Host);
        Assert.Equal("speech-key", key);
        Assert.Equal("gpt-4o-mini", model);
    }

    [Theory]
    [InlineData("https://other.example/v1/chat/completions")]
    [InlineData("http://api.groq.com/openai/v1/chat/completions")]
    [InlineData("https://api.groq.com:1234/v1/chat/completions")]
    public void CustomCleanup_UsesOnlyExplicitKeyAcrossOrigins(string endpoint)
    {
        var settings = new AppSettings { CloudSttApiKey = "speech-key", CleanupPreset = CleanupProviderPreset.Custom, CleanupBaseUrl = endpoint };
        Assert.Empty(LlmTextCleaner.ResolveEndpoint(settings).ApiKey);
        settings.CleanupApiKey = "cleanup-key";
        Assert.Equal("cleanup-key", LlmTextCleaner.ResolveEndpoint(settings).ApiKey);
    }

    [Theory]
    [InlineData("https://api.example/v1", "<html>Gateway error</html>")]
    [InlineData("https://api.example/v1", "[]")]
    [InlineData("invalid-url", "{}")]
    public async Task BrokenCloudEndpoint_ReportsFailure(string endpoint, string body)
    {
        using var http = new HttpClient(new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        })));
        var settings = new AppSettings { CloudSttPreset = CloudProviderPreset.Custom, CloudSttBaseUrl = endpoint };
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[3200], settings, null);
        Assert.False(result.Success);
        Assert.Empty(result.Text);
    }

    [Fact]
    public async Task TruncatedCleanup_PreservesFullOriginalTranscript()
    {
        using var http = new HttpClient(new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"choices":[{"finish_reason":"length","message":{"content":"partial"}}]}""")
        })));
        var settings = new AppSettings { CloudSttApiKey = "speech-key" };
        var cleaned = await new LlmTextCleaner(http).CleanAsync("all of the words", settings, ActiveWindowContext.Empty);
        Assert.Equal("all of the words", cleaned);
    }

    [Fact]
    public async Task CloudWhisperTranscriber_SendsBearerAndParsesJson()
    {
        string? authHeader = null;
        string? bodyText = null;
        var handler = new StubHttpMessageHandler(async req =>
        {
            authHeader = req.Headers.Authorization?.ToString();
            bodyText = await req.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"text":"Hello Type Flow"}""", Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var transcriber = new CloudWhisperTranscriber(http);
        var settings = new AppSettings
        {
            CloudSttPreset = CloudProviderPreset.Groq,
            CloudSttApiKey = "gsk_test_key",
            CloudSttModel = "whisper-large-v3-turbo",
            Language = "en"
        };

        var result = await transcriber.TranscribeAsync(new byte[3200], settings, "Type Flow");

        Assert.True(result.Success);
        Assert.Equal("Hello Type Flow", result.Text);
        Assert.Equal("Bearer gsk_test_key", authHeader);
        Assert.Contains("whisper-large-v3-turbo", bodyText);
        Assert.Contains("Type Flow", bodyText);
    }

    [Fact]
    public async Task CloudWhisperTranscriber_FailsClearlyWhenKeyMissing()
    {
        using var http = new HttpClient(new StubHttpMessageHandler(_ =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))));
        var transcriber = new CloudWhisperTranscriber(http);
        var settings = new AppSettings { CloudSttPreset = CloudProviderPreset.Groq, CloudSttApiKey = "" };

        var result = await transcriber.TranscribeAsync(new byte[3200], settings, null);

        Assert.False(result.Success);
        Assert.Contains("API key", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LlmTextCleaner_FallsBackToRawTextOnHttpError()
    {
        using var http = new HttpClient(new StubHttpMessageHandler(_ =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError))));
        var cleaner = new LlmTextCleaner(http);
        var settings = new AppSettings
        {
            EnableAiCleanup = true,
            CloudSttApiKey = "gsk_test_key"
        };

        string cleaned = await cleaner.CleanAsync(
            "raw dictated sentence",
            settings,
            new ActiveWindowContext("Code", "Test.cs", AppCategory.Coding));

        Assert.Equal("raw dictated sentence", cleaned);
    }

    [Fact]
    public async Task LlmTextCleaner_ReturnsCleanedAssistantOutput()
    {
        string? capturedPayload = null;
        using var http = new HttpClient(new StubHttpMessageHandler(async req =>
        {
            capturedPayload = await req.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"choices":[{"message":{"content":"Cleaned sentence."}}]}""",
                    Encoding.UTF8,
                    "application/json")
            };
        }));

        var cleaner = new LlmTextCleaner(http);
        var settings = new AppSettings
        {
            EnableAiCleanup = true,
            EnableAppAwareFormatting = true,
            CloudSttApiKey = "gsk_test_key"
        };

        string cleaned = await cleaner.CleanAsync(
            "um cleaned sentence",
            settings,
            new ActiveWindowContext("outlook", "Inbox", AppCategory.Email));

        Assert.Equal("Cleaned sentence.", cleaned);
        Assert.Contains("email client", capturedPayload!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CloudWhisperTranscriber_UsesVerboseJsonForWhisperAndFallsBackFromBadRequest()
    {
        var formats = new List<string>();
        using var http = new HttpClient(new StubHttpMessageHandler(async req =>
        {
            string body = await req.Content!.ReadAsStringAsync();
            string fmt = body.Contains("verbose_json") ? "verbose_json" : "json";
            formats.Add(fmt);
            if (fmt == "verbose_json" && formats.Count == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("""{"error":{"message":"verbose_json unsupported"}}""", Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"text":"Fallback ok"}""", Encoding.UTF8, "application/json")
            };
        }));

        var transcriber = new CloudWhisperTranscriber(http);
        var whisperSettings = new AppSettings
        {
            CloudSttPreset = CloudProviderPreset.Groq,
            CloudSttApiKey = "gsk_test",
            CloudSttModel = "whisper-large-v3-turbo",
            Language = "en"
        };

        var res1 = await transcriber.TranscribeAsync(new byte[3200], whisperSettings, null);
        Assert.True(res1.Success);
        Assert.Equal(["verbose_json", "json"], formats);

        formats.Clear();
        var gpt4oSettings = new AppSettings
        {
            CloudSttPreset = CloudProviderPreset.OpenAI,
            CloudSttApiKey = "sk_test",
            CloudSttModel = "gpt-4o-mini-transcribe",
            Language = "en"
        };

        var res2 = await transcriber.TranscribeAsync(new byte[3200], gpt4oSettings, null);
        Assert.True(res2.Success);
        Assert.Equal(["json"], formats);
    }

    [Theory]
    [InlineData("Thank you.")]
    [InlineData("I")]
    [InlineData("Hum the main theme.")]
    [InlineData("Open the MATLAB project.")]
    public async Task MixedMode_PreservesEnglishWithoutASecondRequest(string spoken)
    {
        int calls = 0;
        using var http = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            calls++;
            return Task.FromResult(JsonResponse(new
            {
                text = spoken, language = "english", segments = new[] { new { avg_logprob = -0.63, end = 2.9 } }
            }));
        }));
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[96_000], new AppSettings { CloudSttApiKey = "test" }, null);
        Assert.True(result.Success);
        Assert.Equal(spoken, result.Text);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(1.6, -0.5)]
    [InlineData(3.95, -0.21)]
    public async Task MixedMode_DoesNotChooseUnrelatedForcedHindi(double retryEnd, double retryConfidence)
    {
        int calls = 0;
        using var http = new HttpClient(new StubHttpMessageHandler(_ => Task.FromResult(++calls == 1
            ? JsonResponse(new { text = "Open the folder.", language = "english", segments = new[] { new { end = 1.5, avg_logprob = -0.3 } } })
            : JsonResponse(new { text = "कल भी बहुत काम करना है", language = "hindi", segments = new[] { new { end = retryEnd, avg_logprob = retryConfidence } } }))));
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[128_000], new AppSettings { CloudSttApiKey = "test" }, null);
        Assert.Equal(2, calls);
        Assert.Equal("Open the folder.", result.Text);
        Assert.Null(result.AlternateText);
    }

    [Theory]
    [InlineData("hinglish-en", "es", "Abre la ventana", true, "Open the window.")]
    [InlineData("en", "en", "请开窗", true, "Open the window.")]
    [InlineData("hinglish-en", "es", "Abre la ventana", false, "")]
    public async Task RestrictedMode_RecoversOrDeclinesWrongLanguage(string mode, string detected, string first,
        bool validRetry, string expected)
    {
        int calls = 0;
        using var http = new HttpClient(new StubHttpMessageHandler(async request =>
        {
            if (++calls == 1) return JsonResponse(new { text = first, language = detected });
            var form = (MultipartFormDataContent)request.Content!;
            Assert.Equal(calls == 2 ? "en" : "hi", await form.Single(part => part.Headers.ContentDisposition!.Name!.Trim('"') == "language").ReadAsStringAsync());
            return validRetry ? JsonResponse(new { text = expected, language = "english" })
                : JsonResponse(new { text = "No se puede.", language = "spanish" });
        }));
        var settings = new AppSettings { Language = mode, CloudSttApiKey = "test" };
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[32_000], settings, null);
        Assert.Equal(validRetry ? 2 : 3, calls);
        Assert.Equal(validRetry, result.Success);
        Assert.Equal(expected, result.Text);
    }

    [Theory]
    [InlineData("english", -1.759, false)]
    [InlineData("welsh", -0.779, true)]
    public async Task MixedMode_RecoversHindiAfterFailedEnglishDecode(string detected, double confidence, bool expectEnglishRetry)
    {
        var requests = new List<string>();
        using var http = new HttpClient(new StubHttpMessageHandler(async request =>
        {
            var language = ((MultipartFormDataContent)request.Content!).FirstOrDefault(p => p.Headers.ContentDisposition!.Name!.Trim('"') == "language");
            string anchor = language is null ? "auto" : await language.ReadAsStringAsync();
            requests.Add(anchor);
            return anchor switch
            {
                "auto" => JsonResponse(new { text = "Unclear hearing.", language = detected, segments = new[] { new { avg_logprob = confidence } } }),
                "en" => JsonResponse(new { text = "Unclear hearing.", language = "english", segments = new[] { new { avg_logprob = -1.158 } } }),
                _ => JsonResponse(new { text = "क्या तुम सुन रहे हो?", language = "hindi", segments = new[] { new { avg_logprob = -0.434 } } })
            };
        }));
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[32_000], new AppSettings { CloudSttApiKey = "test" }, null);
        Assert.True(result.Success);
        Assert.Equal("क्या तुम सुन रहे हो?", result.Text);
        Assert.Equal(expectEnglishRetry ? ["auto", "en", "hi"] : new[] { "auto", "hi" }, requests);
    }

    [Theory]
    [InlineData(-0.49, false)]
    [InlineData(-0.19, true)]
    public async Task UnattestedDevanagariWords_RequireCorroborationOnAnUncertainRescue(double confidence, bool accepted)
    {
        const string unfamiliar = "झृघ्थौ ध्वॉन्द्रू क्ष्म्झौ";
        int calls = 0;
        using var http = new HttpClient(new StubHttpMessageHandler(_ => Task.FromResult(++calls == 2
            ? JsonResponse(new { text = unfamiliar, language = "hindi", segments = new[] { new { avg_logprob = confidence } } })
            : JsonResponse(new { text = "Uncertain hearing", language = "english", segments = new[] { new { avg_logprob = -1.15 } } }))));
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[32_000], new AppSettings { CloudSttApiKey = "test" }, null);
        Assert.Equal(accepted, result.Success);
        Assert.Equal(accepted ? unfamiliar : string.Empty, result.Text);
        Assert.Equal(accepted ? 2 : 3, calls);
    }

    [Fact]
    public async Task AutoMode_PreservesDetectedUrdu()
    {
        int calls = 0;
        using var http = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            calls++;
            return Task.FromResult(JsonResponse(new { text = "یہ کتاب ہے", language = "urdu" }));
        }));
        var settings = new AppSettings { Language = "auto", CloudSttApiKey = "test" };
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[32_000], settings, null);
        Assert.True(result.Success);
        Assert.Equal("یہ کتاب ہے", result.Text);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(false, "We are ready.")]
    [InlineData(true, "")]
    public async Task VerboseWhisper_FiltersOnlySegmentsThatMeetBothSilenceCriteria(bool allSilent, string expected)
    {
        int calls = 0;
        using var http = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            calls++;
            return Task.FromResult(JsonResponse(new
            {
                text = "We are ready. Thanks for watching.",
                language = "english",
                segments = new[]
                {
                    new { text = "We are ready.", no_speech_prob = 0.82, avg_logprob = allSilent ? -1.04 : -0.12 },
                    new { text = "Thanks for watching.", no_speech_prob = 0.93, avg_logprob = -1.3 }
                }
            }));
        }));
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[32_000], new AppSettings { CloudSttApiKey = "test" }, null);
        Assert.True(result.Success);
        Assert.Equal(expected, result.Text);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData("hinglish-en", "en hi")]
    [InlineData("en", "en")]
    [InlineData("auto", "")]
    public async Task GptTranscribe_UsesDocumentedLanguageArray(string mode, string expectedLanguages)
    {
        using var http = new HttpClient(new StubHttpMessageHandler(async request =>
        {
            var form = (MultipartFormDataContent)request.Content!;
            Assert.DoesNotContain(form, part => part.Headers.ContentDisposition!.Name!.Trim('"') == "language");
            var languages = form.Where(part => part.Headers.ContentDisposition!.Name!.Trim('"') == "languages[]");
            Assert.Equal(expectedLanguages, string.Join(" ", await Task.WhenAll(languages.Select(part => part.ReadAsStringAsync()))));
            return JsonResponse(new { text = "Hello.", languages = new[] { new { code = "en" } } });
        }));
        var settings = new AppSettings { Language = mode, CloudSttApiKey = "test", CloudSttModel = "gpt-transcribe" };
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[32_000], settings, null);
        Assert.Equal("Hello.", result.Text);
    }

    [Theory]
    [InlineData("Could you open the window?", "Yes, of course!")]
    [InlineData("Meeting kal hai.", "The meeting is tomorrow.")]
    [InlineData("I finished the report", "I finished the report and sent the invoice yesterday.")]
    [InlineData("Please send the report today", "Please please please please please.")]
    [InlineData("Hello there", "こんにちは")]
    public async Task UnrelatedCleanup_FallsBackToDictation(string spoken, string rewrite)
    {
        using var http = new HttpClient(new StubHttpMessageHandler(_ => Task.FromResult(
            JsonResponse(new { choices = new[] { new { message = new { content = rewrite } } } }))));
        var settings = new AppSettings { CloudSttApiKey = "test" };
        Assert.Equal(spoken, await new LlmTextCleaner(http).CleanAsync(spoken, settings, ActiveWindowContext.Empty));
    }

    private static HttpResponseMessage JsonResponse(object payload) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
    };

    [Theory]
    [InlineData("text/plain", "The build passed.")]
    [InlineData("application/json", "{\"text\":\"The build passed.\"}")]
    public async Task CustomServer_WorksWithKeylessMinimalResponses(string contentType, string payload)
    {
        int calls = 0;
        using var http = new HttpClient(new StubHttpMessageHandler(async request =>
        {
            Assert.Null(request.Headers.Authorization);
            var form = (MultipartFormDataContent)request.Content!;
            var format = await form.Single(p => p.Headers.ContentDisposition!.Name!.Trim('"') == "response_format").ReadAsStringAsync();
            if (++calls == 1)
            {
                Assert.Equal("verbose_json", format);
                return new HttpResponseMessage(HttpStatusCode.UnprocessableEntity);
            }
            Assert.Equal("json", format);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, contentType) };
        }));
        var settings = new AppSettings { CloudSttPreset = CloudProviderPreset.Custom, CloudSttBaseUrl = "http://localhost/v1/audio/transcriptions", CloudSttModel = "whisper-1" };
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[32_000], settings, null);
        Assert.Equal(2, calls);
        Assert.True(result.Success);
        Assert.Equal("The build passed.", result.Text);
    }

    [Fact]
    public async Task Gpt4oTranscribe_UsesTokenConfidenceWhenLanguageMetadataIsMissing()
    {
        int calls = 0;
        using var http = new HttpClient(new StubHttpMessageHandler(async request =>
        {
            var form = (MultipartFormDataContent)request.Content!;
            Assert.Equal("logprobs", await form.Single(p => p.Headers.ContentDisposition!.Name!.Trim('"') == "include[]").ReadAsStringAsync());
            return ++calls == 1
                ? JsonResponse(new { text = "zrough", logprobs = new[] { new { logprob = -2.3 } } })
                : JsonResponse(new { text = "Growth.", logprobs = new[] { new { logprob = -0.2 } } });
        }));
        var settings = new AppSettings { CloudSttApiKey = "test", CloudSttModel = "gpt-4o-mini-transcribe" };
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[32_000], settings, null);
        Assert.Equal(2, calls);
        Assert.Equal("Growth.", result.Text);
    }

    [Theory]
    [InlineData("hinglish-en")]
    [InlineData("en")]
    public async Task JsonOnlyResponse_RecoversWhenForeignLatinTextIsReturned(string mode)
    {
        int calls = 0;
        using var http = new HttpClient(new StubHttpMessageHandler(_ => Task.FromResult(++calls == 1
            ? JsonResponse(new { text = "Abre la ventana ahora" })
            : JsonResponse(new { text = "Open the window now." }))));

        var settings = new AppSettings { Language = mode, CloudSttApiKey = "test", CloudSttModel = "gpt-4o-mini-transcribe" };
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[32_000], settings, null);

        Assert.True(result.Success);
        Assert.Equal(2, calls);
        Assert.Equal("Open the window now.", result.Text);
    }

    [Fact]
    public async Task AutoMode_RescuesSuspiciousWhisperMisdetectionToEnglish()
    {
        int calls = 0;
        using var http = new HttpClient(new StubHttpMessageHandler(_ => Task.FromResult(++calls == 1
            ? JsonResponse(new { text = "Mae hyn yn anghywir", language = "welsh", segments = new[] { new { avg_logprob = -0.62 } } })
            : JsonResponse(new { text = "My hinge is working.", language = "english", segments = new[] { new { avg_logprob = -0.21 } } }))));

        var settings = new AppSettings { Language = "auto", CloudSttApiKey = "test", CloudSttModel = "whisper-large-v3" };
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[32_000], settings, null);

        Assert.True(result.Success);
        Assert.Equal(2, calls);
        Assert.Equal("My hinge is working.", result.Text);
    }

    [Fact]
    public async Task LlmTextCleaner_AcceptsPhoneticSpellingRepairsOfDevanagariTransliteration()
    {
        using var http = new HttpClient(new StubHttpMessageHandler(_ => Task.FromResult(
            JsonResponse(new { choices = new[] { new { message = new { content = "If I talk in English, it puts random words." } } } }))));

        var settings = new AppSettings { Language = "hinglish-en", CloudSttApiKey = "test" };
        string cleaned = await new LlmTextCleaner(http).CleanAsync(
            "इफ आई टॉक इन इंग्लिश इट पुट्स रैंडम वर्ड्स",
            settings,
            ActiveWindowContext.Empty);

        Assert.Equal("If I talk in English, it puts random words.", cleaned);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request);
    }
}
