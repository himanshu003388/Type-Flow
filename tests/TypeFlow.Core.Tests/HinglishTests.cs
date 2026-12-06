using System.Net;
using System.Text;
using TypeFlow.Core.Models;
using TypeFlow.Core.Services;
using Xunit;

namespace TypeFlow.Core.Tests;

public sealed class HinglishTests
{
    [Fact]
    public void Transliterator_ConvertsDevanagariToNaturalRomanHinglishPreservingEnglish()
    {
        string input = "कल 3 बजे meeting रखते हैं, please report भेज देना।";
        string output = HinglishTransliterator.ToRomanHinglish(input);

        Assert.Equal("kal 3 baje meeting rakhte hain, please report bhej dena.", output);
    }

    [Fact]
    public void Transliterator_LeavesPureEnglishUntouched()
    {
        string english = "Please deploy the release build today.";
        Assert.Equal(english, HinglishTransliterator.ToRomanHinglish(english));
    }

    [Fact]
    public void Transliterator_UsesAttestedHindiAndLoanwordSpellings()
    {
        Assert.Equal("company ki pariksha agle saptah hai.", HinglishTransliterator.ToRomanHinglish("कंपनी की परीक्षा अगले सप्ताह है।"));
    }

    [Fact]
    public void SpellingRespectsWritingStyleSetting()
    {
        var settings = new AppSettings { EnableGrammarAndPunctuation = false };
        string output = LocalFluencyEngine.Process("please recieve the file", settings, ActiveWindowContext.Empty);
        Assert.Contains("recieve", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Kal 3 Bajay, please send the report.", "Kal 3 baje, please send the report.")]
    [InlineData("Send it to Bajay.", "Send it to Bajay.")]
    public void RomanTimeSpellingRequiresAnHour(string input, string expected)
    {
        Assert.Equal(expected, LocalFluencyEngine.Process(input, new AppSettings(), ActiveWindowContext.Empty));
    }

    [Fact]
    public void LocalFluencyEngine_HandlesMixedHinglishAndEnglishWithBacktracking()
    {
        var settings = new AppSettings
        {
            Language = "hinglish-en",
            CleanupLevel = CleanupLevel.Light,
            EnableLocalFillerRemoval = true,
            EnableBacktrackingAndLists = true,
            EnableGrammarAndPunctuation = true
        };

        string mixed = LocalFluencyEngine.Process(
            "um कल 2 baje meeting रखते हैं, nahi wait, 3 baje",
            settings,
            ActiveWindowContext.Empty);

        Assert.Equal("Kal 3 baje meeting rakhte hain.", mixed);

        string mixedShortPivot = LocalFluencyEngine.Process(
            "kal 2 baje, matlab 3 baje call karte hain",
            settings,
            ActiveWindowContext.Empty);

        Assert.Equal("Kal 3 baje call karte hain.", mixedShortPivot);

        string mixedDevanagari = LocalFluencyEngine.Process(
            "मैं घर जा रहा हूँ और i dont need anything else",
            settings,
            ActiveWindowContext.Empty);

        Assert.Equal("Main ghar ja raha hoon aur I don't need anything else.", mixedDevanagari);
    }

    [Fact]
    public void Transliterator_PreservesCommonEnglishLoanwordsWrittenInDevanagari()
    {
        string input = "कल मीटिंग में प्रोजेक्ट कोड चेक कर लेना, प्लीज फाइल शेयर कर दो।";
        string output = HinglishTransliterator.ToRomanHinglish(input);

        Assert.Contains("meeting", output);
        Assert.Contains("project", output);
        Assert.Contains("code", output);
        Assert.Contains("check", output);
        Assert.Contains("please", output);
        Assert.Contains("file", output);
        Assert.Contains("share", output);
    }

    [Fact]
    public void LocalFluencyEngine_TransliteratesDevanagariInAutoModeButPreservesExplicitHindiMode()
    {
        var autoSettings = new AppSettings { Language = "auto", CleanupLevel = CleanupLevel.Light };
        string autoOut = LocalFluencyEngine.Process("कल मीटिंग है", autoSettings, ActiveWindowContext.Empty);
        Assert.DoesNotContain('क', autoOut);
        Assert.Contains("meeting", autoOut, StringComparison.OrdinalIgnoreCase);

        var hindiSettings = new AppSettings { Language = "hi", CleanupLevel = CleanupLevel.Light };
        string hindiOut = LocalFluencyEngine.Process("कल मिलते हैं", hindiSettings, ActiveWindowContext.Empty);
        Assert.True(HinglishTransliterator.ContainsDevanagari(hindiOut));
    }

    [Fact]
    public void LocalFluencyEngine_RepairsCommonHinglishPhoneticSttTypos()
    {
        var settings = new AppSettings { Language = "auto", CleanupLevel = CleanupLevel.Light };
        string fixedText = LocalFluencyEngine.Process("Kya tum zun pa rhe ho, kal meeting krna h.", settings, ActiveWindowContext.Empty);

        Assert.Contains("sun pa rahe", fixedText);
        Assert.Contains("karna", fixedText);
    }

    [Fact]
    public async Task CloudWhisperTranscriber_PreservesAcknowledgementsAndRecoversDroppedHinglishTail()
    {
        // A normal acknowledgement with good confidence is valid dictation.
        int calls = 0;
        var hallHandler = new StubHandler(_ =>
        {
            calls++;
            string body = calls == 1
                ? """{"text":"Thank you.","language":"english","segments":[{"end":1.2,"avg_logprob":-0.3}]}"""
                : """{"text":"क्या तुम सुन पा रहे हो?","language":"hindi","segments":[{"end":1.8,"avg_logprob":-0.2}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        });

        using var http1 = new HttpClient(hallHandler);
        var t1 = new CloudWhisperTranscriber(http1);
        var autoSettings = new AppSettings { Language = "auto", CloudSttApiKey = "gsk_test", CloudSttModel = "whisper-large-v3-turbo" };
        var res1 = await t1.TranscribeAsync(new byte[WavEncoder.TargetSampleRate * 2 * 2], autoSettings, null);

        Assert.True(res1.Success);
        Assert.Equal(1, calls);
        Assert.Equal("Thank you.", res1.Text);
        Assert.Null(res1.AlternateText);

        // Case 2: Mixed 4.5s clip where English-locked pass stops at 1.5s and drops Hinglish tail
        calls = 0;
        var dropHandler = new StubHandler(_ =>
        {
            calls++;
            string body = calls == 1
                ? """{"text":"Check the dashboard.","language":"english","segments":[{"end":1.5,"avg_logprob":-0.25}]}"""
                : """{"text":"चेक द डैशबोर्ड कल सुबह मिलना है","language":"hindi","segments":[{"end":4.2,"avg_logprob":-0.22}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        });

        using var http2 = new HttpClient(dropHandler);
        var t2 = new CloudWhisperTranscriber(http2);
        var hinglishSettings = new AppSettings { Language = "hinglish-en", CloudSttApiKey = "gsk_test", CloudSttModel = "whisper-large-v3-turbo" };
        var res2 = await t2.TranscribeAsync(new byte[WavEncoder.TargetSampleRate * 9 / 2 * 2], hinglishSettings, null);

        Assert.True(res2.Success);
        Assert.Equal(2, calls);
        Assert.Equal("चेक द डैशबोर्ड कल सुबह मिलना है", res2.Text);
        Assert.Equal("Check the dashboard.", res2.AlternateText);
    }

    [Fact]
    public async Task LlmTextCleaner_IncludesBothDraftsWhenDualDraftSupplied()
    {
        string? captured = null;
        var handler = new StubHandler(async req =>
        {
            captured = await req.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"choices":[{"message":{"content":"Check the dashboard kal subah milna hai."}}]}""", Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var cleaner = new LlmTextCleaner(http);
        var settings = new AppSettings { Language = "hinglish-en", EnableAiCleanup = true, CloudSttApiKey = "gsk_test" };

        string cleaned = await cleaner.CleanAsync(
            "चेक द डैशबोर्ड कल सुबह मिलना है",
            "Check the dashboard.",
            settings,
            ActiveWindowContext.Empty);

        Assert.Equal("Check the dashboard kal subah milna hai.", cleaned);
        Assert.Contains("Primary transcript (Hindi-anchored)", captured!);
        Assert.Contains("Secondary draft (English-hearing)", captured!);
    }

    [Fact]
    public void ResolveWhisperLanguageAndPrompt_UsesOnlyRequestedVocabulary()
    {
        var settings = new AppSettings { Language = "hinglish-en" };
        var (apiLang, prompt) = AppSettings.ResolveWhisperLanguageAndPrompt(settings, "Type Flow");

        Assert.Null(apiLang);
        Assert.Equal("Type Flow", prompt);
        Assert.Equal(string.Empty, AppSettings.ResolveWhisperLanguageAndPrompt(settings, null).EffectivePrompt);
    }

    [Fact]
    public async Task CloudWhisperTranscriber_UsesAutoDetectForHinglishWithoutSendingInvalidLanguageField()
    {
        string? capturedBody = null;
        var handler = new StubHandler(async req =>
        {
            capturedBody = await req.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"text":"kal meeting 3 baje hai"}""", Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var transcriber = new CloudWhisperTranscriber(http);
        var settings = new AppSettings
        {
            Language = "hinglish-en",
            CloudSttApiKey = "gsk_test"
        };

        var res = await transcriber.TranscribeAsync(new byte[3200], settings, null);

        Assert.True(res.Success);
        Assert.DoesNotContain("hinglish-en", capturedBody!);
        Assert.DoesNotMatch(@"name=""?prompt""?\s", capturedBody!);
    }

    [Fact]
    public void LlmTextCleaner_PromptIncludesHinglishInstructionsWhenHinglishModeActive()
    {
        var settings = new AppSettings { Language = "hinglish-en" };
        string prompt = LlmTextCleaner.BuildSystemPrompt(settings, ActiveWindowContext.Empty);

        Assert.Contains("Romanized Hinglish", prompt);
        Assert.Contains("nahi wait", prompt);

        var autoSettings = new AppSettings { Language = "auto" };
        string autoPrompt = LlmTextCleaner.BuildSystemPrompt(autoSettings, ActiveWindowContext.Empty);
        Assert.Contains("Romanized Hinglish", autoPrompt);
    }

    [Fact]
    public async Task CloudWhisperTranscriber_RetriesWithHindiAnchorWhenGroqMisdetectsUrduOrLowConfidenceEnglish()
    {
        int calls = 0;
        string? secondBody = null;
        var handler = new StubHandler(async req =>
        {
            calls++;
            string body = await req.Content!.ReadAsStringAsync();
            if (calls == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"text":"کل تین بجے میٹنگ ہے","language":"urdu","segments":[{"avg_logprob":-0.45}]}""", Encoding.UTF8, "application/json")
                };
            }

            secondBody = body;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"text":"kal 3 baje meeting hai","language":"hindi","segments":[{"avg_logprob":-0.22}]}""", Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var transcriber = new CloudWhisperTranscriber(http);
        var settings = new AppSettings { Language = "hinglish-en", CloudSttApiKey = "gsk_test", CloudSttModel = "whisper-large-v3-turbo" };

        var res = await transcriber.TranscribeAsync(new byte[3200], settings, null);

        Assert.True(res.Success);
        Assert.Equal(2, calls);
        Assert.Contains("kal 3 baje meeting hai", res.Text);
        Assert.Matches(@"name=""?language""?\s+hi\b", secondBody!);

        // Verify low-confidence forced English also retries with Hindi anchor
        calls = 0;
        var lowConfHandler = new StubHandler(_ =>
        {
            calls++;
            string payload = calls == 1
                ? """{"text":"yard call theek","language":"english","segments":[{"avg_logprob":-0.85}]}"""
                : """{"text":"yaar kal theek hai","language":"hindi","segments":[{"avg_logprob":-0.24}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            });
        });

        using var http2 = new HttpClient(lowConfHandler);
        var t2 = new CloudWhisperTranscriber(http2);
        var res2 = await t2.TranscribeAsync(new byte[3200], settings, null);
        Assert.Equal(2, calls);
        Assert.Equal("yaar kal theek hai", res2.Text);

        // Verify clean high-confidence English takes only 1 request
        calls = 0;
        var cleanEnglishHandler = new StubHandler(_ =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"text":"Schedule the sprint review.","language":"english","segments":[{"avg_logprob":-0.18}]}""", Encoding.UTF8, "application/json")
            });
        });

        using var http3 = new HttpClient(cleanEnglishHandler);
        var t3 = new CloudWhisperTranscriber(http3);
        var res3 = await t3.TranscribeAsync(new byte[3200], settings, null);
        Assert.Equal(1, calls);
        Assert.Equal("Schedule the sprint review.", res3.Text);
    }

    [Theory]
    [InlineData("क्या तुम मेरी आवाज सुनपा रहे हो?", "Kya tum meri awaaz sun pa rahe ho?")]
    [InlineData("कल, तुम, क्या, कर, रहे, हो?", "Kal tum kya kar rahe ho?")]
    [InlineData("Kya, yeh, system, theek, se, kaam, kar raha hai?", "Kya yeh system theek se kaam kar raha hai?")]
    [InlineData("Kal chai, coffee, pani, juice le aana.", "Kal chai, coffee, pani, juice le aana.")]
    [InlineData("Kal meeting hai, phir ghar chalte hain.", "Kal meeting hai, phir ghar chalte hain.")]
    [InlineData("₹1,25,000", "₹1,25,000")]
    public void HinglishRepair_PreservesListsAndClauseBreaks(string raw, string expected)
    {
        string output = LocalFluencyEngine.Process(raw, new AppSettings(), ActiveWindowContext.Empty, alreadyCleanedByLlm: true);
        Assert.Equal(expected, output);
    }

    [Fact]
    public void HinglishWithEditingOff_StillUsesRomanScript()
    {
        var settings = new AppSettings { CleanupLevel = CleanupLevel.None };
        Assert.Equal("kal meeting hai", LocalFluencyEngine.Process("कल meeting है", settings, ActiveWindowContext.Empty));
    }

    [Theory]
    [InlineData("", "hindi", "hi", "काम है")]
    [InlineData(".", "english", "en", "Ready.")]
    [InlineData("Kya, yeh, kaam, kar, raha, hai?", "hindi", "hi", "काम है")]
    [InlineData("some other words", "marathi", "hi", "काम है")]
    public async Task GroqHinglish_RetriesMissedShortOrFragmentedSpeech(string first, string language, string anchor, string recovered)
    {
        int calls = 0;
        var handler = new StubHandler(async request =>
        {
            string transcript = first;
            if (++calls == 2)
            {
                var fields = ((MultipartFormDataContent)request.Content!).ToDictionary(
                    part => part.Headers.ContentDisposition!.Name!.Trim('"'));
                Assert.Equal(anchor, await fields["language"].ReadAsStringAsync());
                Assert.False(fields.ContainsKey("prompt"));
                transcript = recovered;
                language = anchor;
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new { text = transcript, language }))
            };
        });
        using var http = new HttpClient(handler);
        var settings = new AppSettings { CloudSttApiKey = "test" };
        var result = await new CloudWhisperTranscriber(http).TranscribeAsync(new byte[12_800], settings, null);
        Assert.True(result.Success);
        Assert.Equal(2, calls);
        Assert.Equal(recovered, result.Text);
        if (first.Contains(',')) Assert.Null(result.AlternateText);
    }

    [Fact]
    public void Transliterator_ResolvesModernAndUnlistedEnglishLoanwordsAndConversationalHindi()
    {
        string input = "भाई ये डिटेक्शन एल्गोरिदम प्रॉपर्ली काम नहीं कर रहा है, मैंने पहले ही बता दिया था।";
        string output = HinglishTransliterator.ToRomanHinglish(input);

        Assert.Equal("bhai yeh detection algorithm properly kaam nahi kar raha hai, maine pehle hi bata diya tha.", output);

        // Unlisted phonetic Devanagari English loanwords (via phonetic recovery)
        string unlisted = HinglishTransliterator.ToRomanHinglish("प्लीज ऑटोमेशन कन्फिगरेशन और रजिस्ट्रेशन चेक करो");
        Assert.Contains("automation", unlisted);
        Assert.Contains("configuration", unlisted);
        Assert.Contains("registration", unlisted);
        Assert.DoesNotContain("ksh", unlisted);
    }

    [Fact]
    public void DualDraftAlignment_RestoresUnlistedEnglishEvenWithoutLlmCleanup()
    {
        var settings = new AppSettings
        {
            Language = "hinglish-en",
            EnableAiCleanup = false,
            CleanupLevel = CleanupLevel.Light
        };

        string merged = LocalFluencyEngine.Process(
            "कल मीटिंग है, प्लीज़ चेक द रैंडम डिटेक्शन एल्गोरिदम",
            settings,
            ActiveWindowContext.Empty,
            alreadyCleanedByLlm: false,
            alternateDraft: "Call meeting high, please check the random detection algorithm.");

        Assert.Equal("Kal meeting hai, please check the random detection algorithm.", merged);
    }

    [Fact]
    public async Task CloudWhisperTranscriber_SwitchesToEnglishWhenHindiPassIsEnglishInDevanagari()
    {
        var languagesSent = new List<string>();
        using var http = new HttpClient(new StubHandler(async request =>
        {
            var fields = ((MultipartFormDataContent)request.Content!).ToDictionary(
                p => p.Headers.ContentDisposition!.Name!.Trim('"'));
            string lang = fields.TryGetValue("language", out var part) ? await part.ReadAsStringAsync() : "auto";
            languagesSent.Add(lang);
            string payload = lang == "en"
                ? """{"text":"If I talk in English, it puts random words.","language":"english","segments":[{"avg_logprob":-0.18}]}"""
                : """{"text":"इफ आई टॉक इन इंग्लिश इट पुट्स रैंडम वर्ड्स","language":"hindi","segments":[{"avg_logprob":-0.25}]}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        }));

        var transcriber = new CloudWhisperTranscriber(http);
        var settings = new AppSettings { Language = "hinglish-en", CloudSttApiKey = "gsk_test", CloudSttModel = "whisper-large-v3" };
        var result = await transcriber.TranscribeAsync(new byte[32_000], settings, null);

        Assert.True(result.Success);
        Assert.Equal(["auto", "en"], languagesSent);
        Assert.Equal("If I talk in English, it puts random words.", result.Text);
        Assert.Null(result.AlternateText);
    }

    [Fact]
    public async Task CloudWhisperTranscriber_RetainsMixedHindiPrimaryWithEnglishAlternateDraft()
    {
        int calls = 0;
        using var http = new HttpClient(new StubHandler(_ =>
        {
            calls++;
            string payload = calls == 1
                ? """{"text":"कल मीटिंग है, प्लीज़ चेक द डिटेक्शन एल्गोरिदम","language":"hindi","segments":[{"avg_logprob":-0.20}]}"""
                : """{"text":"Call meeting high, please check the detection algorithm.","language":"english","segments":[{"avg_logprob":-0.24}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            });
        }));

        var transcriber = new CloudWhisperTranscriber(http);
        var settings = new AppSettings { Language = "hinglish-en", CloudSttApiKey = "gsk_test", CloudSttModel = "whisper-large-v3" };
        var result = await transcriber.TranscribeAsync(new byte[32_000], settings, null);

        Assert.True(result.Success);
        Assert.Equal(2, calls);
        Assert.Equal("कल मीटिंग है, प्लीज़ चेक द डिटेक्शन एल्गोरिदम", result.Text);
        Assert.Equal("Call meeting high, please check the detection algorithm.", result.AlternateText);
    }

    [Fact]
    public async Task CloudWhisperTranscriber_ReplacesMisheardEnglishWithNonWordsByHindiRetry()
    {
        int calls = 0;
        using var http = new HttpClient(new StubHandler(_ =>
        {
            calls++;
            string payload = calls == 1
                ? """{"text":"Toom kase ho bhai","language":"english","segments":[{"avg_logprob":-0.38}]}"""
                : """{"text":"तुम कैसे हो भाई","language":"hindi","segments":[{"avg_logprob":-0.24}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            });
        }));

        var transcriber = new CloudWhisperTranscriber(http);
        var settings = new AppSettings { Language = "hinglish-en", CloudSttApiKey = "gsk_test", CloudSttModel = "whisper-large-v3" };
        var result = await transcriber.TranscribeAsync(new byte[32_000], settings, null);

        Assert.True(result.Success);
        Assert.Equal(2, calls);
        Assert.Equal("तुम कैसे हो भाई", result.Text);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> fn) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => fn(request);
    }
}
