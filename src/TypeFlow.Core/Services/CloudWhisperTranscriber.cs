using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

public sealed class CloudWhisperTranscriber : ISpeechTranscriber
{
    private static readonly HashSet<string> SuspiciousIndianEnglishMisdetections = new(StringComparer.OrdinalIgnoreCase)
    {
        "cy", "welsh", "mi", "maori", "haw", "hawaiian", "la", "latin",
        "jw", "javanese", "su", "sundanese", "sn", "shona", "yo", "yoruba",
        "so", "somali", "mt", "maltese", "lb", "luxembourgish", "nn", "nynorsk",
        "fo", "faroese", "oc", "occitan", "br", "breton", "gl", "galician",
        "tk", "turkmen", "tt", "tatar", "uz", "uzbek", "ht", "haitian",
        "gd", "ga", "irish", "fy", "frisian", "af", "afrikaans"
    };

    private readonly HttpClient _http;
    private string? _lastWarmedHost;
    private long _lastWarmTicks;

    public string EngineName => "Cloud Whisper";

    public CloudWhisperTranscriber(HttpClient http)
    {
        _http = http;
    }

    public async Task PrewarmAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        string endpoint = settings.CloudSttBaseUrl?.Trim() ?? string.Empty;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
        {
            return;
        }

        long now = Environment.TickCount64;
        if (string.Equals(_lastWarmedHost, uri.Host, StringComparison.OrdinalIgnoreCase) &&
            now - _lastWarmTicks < 90_000)
        {
            return;
        }

        _lastWarmedHost = uri.Host;
        _lastWarmTicks = now;
        try
        {
            await Dns.GetHostAddressesAsync(uri.Host, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
        }
    }

    public async Task<TranscriptionResult> TranscribeAsync(
        byte[] pcm16Bytes,
        AppSettings settings,
        string? promptHint,
        CancellationToken cancellationToken = default)
    {
        string apiKey = settings.CloudSttApiKey?.Trim() ?? string.Empty;
        string endpoint = settings.CloudSttBaseUrl?.Trim() ?? string.Empty;
        string model = string.IsNullOrWhiteSpace(settings.CloudSttModel)
            ? AppSettings.GetDefaultCloudStt(settings.CloudSttPreset).Model
            : settings.CloudSttModel.Trim();

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            return new TranscriptionResult(false, string.Empty, "Enter a valid HTTP or HTTPS cloud transcription URL in Settings.", EngineName);
        }

        // Allow keyless custom local servers (e.g. localhost Faster-Whisper-Server), require key for Groq/OpenAI
        if (settings.CloudSttPreset != CloudProviderPreset.Custom && string.IsNullOrWhiteSpace(apiKey))
        {
            return new TranscriptionResult(
                false,
                string.Empty,
                "Cloud API key is not set. Add your Groq/OpenAI key in Settings or switch to Local Offline mode.",
                EngineName);
        }

        byte[] wavBytes = WavEncoder.EncodePcm16ToWav(pcm16Bytes);
        double audioDurationSec = WavEncoder.ComputeDurationMs(pcm16Bytes.Length) / 1000.0;
        var (apiLanguage, effectivePrompt) = AppSettings.ResolveWhisperLanguageAndPrompt(settings, promptHint);
        bool mixed = AppSettings.IsHinglishMode(settings.Language);
        var detail = model.ToLowerInvariant() switch
        {
            "gpt-4o-transcribe" or "gpt-4o-mini-transcribe" or "gpt-4o-mini-transcribe-2025-12-15" => ResponseDetail.TokenLogProbs,
            _ when model.Contains("whisper", StringComparison.OrdinalIgnoreCase) => ResponseDetail.VerboseJson,
            _ => ResponseDetail.Json
        };
        if (detail == ResponseDetail.TokenLogProbs && mixed)
        {
            effectivePrompt = $"English and Hindi dictation. Retain the spoken language of each phrase. {effectivePrompt}".TrimEnd();
        }

        bool sendTemperature = detail != ResponseDetail.Json;
        var first = await SendSttPassAsync(
            wavBytes, endpoint, apiKey, model, apiLanguage, effectivePrompt, detail, mixed, sendTemperature, cancellationToken).ConfigureAwait(false);

        // Compatible servers can implement basic JSON without optional confidence metadata or temperature.
        if (!first.Success && detail != ResponseDetail.Json &&
            first.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity)
        {
            detail = ResponseDetail.Json;
            sendTemperature = false;
            first = await SendSttPassAsync(
                wavBytes, endpoint, apiKey, model, apiLanguage, effectivePrompt, detail, mixed, sendTemperature, cancellationToken).ConfigureAwait(false);
        }

        string engineLabel = $"{settings.CloudSttPreset} ({model})";
        if (!first.Success)
        {
            return new TranscriptionResult(false, string.Empty, first.ErrorMessage,
                first.StatusCode == 0 ? EngineName : engineLabel);
        }

        var chosen = first;
        string? alternateText = null;
        var dictionary = settings.Dictionary;
        bool firstUsable = IsUsable(first, settings.Language, dictionary);

        foreach (string retryLanguage in GetRetryLanguages(first, settings.Language, audioDurationSec, dictionary))
        {
            // Decode independently. Repeating the same vocabulary prompt can reproduce a bad guess.
            var retry = await SendSttPassAsync(
                wavBytes, endpoint, apiKey, model, retryLanguage, null, detail,
                false, sendTemperature, cancellationToken).ConfigureAwait(false);

            if (!retry.Success && !firstUsable)
            {
                return new TranscriptionResult(false, string.Empty, retry.ErrorMessage, engineLabel);
            }
            if (!retry.Success) continue;
            if (retry.AllSegmentsSilent) break;

            // After failed language identification, weak audio evidence plus a run
            // of unattested Hindi spellings makes this forced hearing unreliable.
            if (retryLanguage == "hi" && !firstUsable && retry.AvgLogProb is < -0.4 &&
                HinglishTransliterator.HasUnattestedWordRun(retry.Text))
            {
                continue;
            }

            string evalLanguage = retryLanguage == "en"
                ? "en"
                : AppSettings.IsHinglishMode(settings.Language) ? settings.Language! : retryLanguage;

            if (!IsUsable(retry, evalLanguage, dictionary))
            {
                continue;
            }

            if (ShouldSwitchToRetry(first, retry, retryLanguage, settings.Language, firstUsable, dictionary, out string? candidateAlt))
            {
                alternateText = candidateAlt;
                chosen = retry;
                break;
            }

            // Keep complementary alternate English hearing when Hindi primary contains English-in-Devanagari words.
            if (firstUsable && retryLanguage == "en" && HinglishTransliterator.ContainsDevanagari(first.Text))
            {
                var deva = HinglishTransliterator.AnalyzeDevanagari(first.Text);
                if (deva.EnglishLoanwords > 0 || deva.UnattestedWords > 0)
                {
                    alternateText = retry.Text.Trim();
                    break;
                }
            }
        }

        if (!chosen.Text.Any(char.IsLetterOrDigit))
        {
            return new TranscriptionResult(true, string.Empty, null, engineLabel);
        }
        if (!IsUsable(chosen, settings.Language, dictionary))
        {
            return new TranscriptionResult(false, string.Empty,
                "Could not recognize the words reliably in the selected language. Please dictate them again.", engineLabel);
        }

        return new TranscriptionResult(true, chosen.Text.Trim(), null, engineLabel, alternateText);
    }

    private enum ResponseDetail { Json, VerboseJson, TokenLogProbs }

    private static bool IsUsable(SttPassOutcome pass, string? language, IReadOnlyList<DictionaryEntry> dictionary)
    {
        if (!pass.Success || !pass.Text.Any(char.IsLetterOrDigit)) return false;
        if (pass.AvgLogProb is < -1.0) return false;

        bool mixed = AppSettings.IsHinglishMode(language);
        bool english = string.Equals(language?.Trim(), "en", StringComparison.OrdinalIgnoreCase);
        if (!mixed && !english) return true;

        if (!TranscriptLanguagePolicy.IsScriptCompatible(pass.Text, language)) return false;
        if (!pass.Languages.All(code => IsEnglish(code) || (mixed && IsHindi(code)))) return false;

        if (english)
        {
            var report = RealWordValidator.AnalyzeTranscript(pass.Text, "en", dictionary);
            if (report.HasForeignOrGibberish) return false;
        }
        else if (mixed && (pass.Languages.Count == 0 || pass.AvgLogProb is < -0.55))
        {
            var report = RealWordValidator.AnalyzeTranscript(pass.Text, "hinglish-en", dictionary);
            if (report.HasForeignOrGibberish) return false;
        }

        return true;
    }

    private static string[] GetRetryLanguages(
        SttPassOutcome first,
        string? language,
        double duration,
        IReadOnlyList<DictionaryEntry> dictionary)
    {
        if (first.AllSegmentsSilent) return [];

        if (string.Equals(language?.Trim(), "en", StringComparison.OrdinalIgnoreCase))
        {
            return first.Text.Any(char.IsLetterOrDigit) && !IsUsable(first, language, dictionary) ? ["en"] : [];
        }

        if (string.Equals(language?.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
        {
            return GetAutoModeRetryLanguages(first, dictionary);
        }

        if (!AppSettings.IsHinglishMode(language)) return [];

        bool hindiScript = HinglishTransliterator.ContainsDevanagari(first.Text) ||
            first.Text.Any(c => c is >= '\u0600' and <= '\u06ff' && char.IsLetter(c));
        bool hindiHint = hindiScript || first.Languages.Any(code => IsHindi(code) ||
            code.ToLowerInvariant() is "ur" or "urd" or "urdu" or "mr" or "marathi" or "ne" or "nepali" or "pa" or "punjabi");
        bool hasHinglishCues = RealWordValidator.ContainsHinglishCue(first.Text);
        bool usable = IsUsable(first, language, dictionary);

        if (!usable)
        {
            // If English decoding already failed acoustically, forcing English often
            // repeats the same error. Stop after the first usable constrained decode.
            bool failedEnglish = first.Languages.Any(IsEnglish) && first.AvgLogProb is < -1.0;
            return hindiHint || hasHinglishCues || failedEnglish ? ["hi", "en"] : ["en", "hi"];
        }

        if (IsFragmented(first.Text)) return ["hi"];

        if (hindiScript || first.Languages.Any(IsHindi))
        {
            var deva = HinglishTransliterator.AnalyzeDevanagari(first.Text);
            if (deva.EnglishLoanwords > 0 &&
                (deva.NativeHindiWords == 0 || deva.EnglishLoanwords >= deva.NativeHindiWords || deva.UnattestedWords > 0))
            {
                return ["en"];
            }
            if (deva.UnattestedWords > 0 || first.AvgLogProb is < -0.45)
            {
                return ["en"];
            }
            if (duration >= 2.2 && first.MaxSegmentEndSec < duration - 1.35)
            {
                return ["en"];
            }
            return [];
        }

        var report = RealWordValidator.AnalyzeTranscript(first.Text, "hinglish-en", dictionary);
        if (hasHinglishCues && (first.AvgLogProb is < -0.45 || report.NonRealWords > 0 || report.HinglishCueCount >= 2))
        {
            return ["hi"];
        }
        if (report.NonRealWords > 0 || first.AvgLogProb is < -0.70)
        {
            return ["hi"];
        }

        // Only consider a missed tail when actual segment timing shows an early stop.
        if (first.Languages.Any(IsEnglish) && duration >= 2.2 &&
            first.MaxSegmentEndSec < duration - 1.35)
        {
            return ["hi"];
        }

        return [];
    }

    private static string[] GetAutoModeRetryLanguages(SttPassOutcome first, IReadOnlyList<DictionaryEntry> dictionary)
    {
        if (!first.Success || !first.Text.Any(char.IsLetterOrDigit)) return [];
        if (first.AvgLogProb is < -1.0) return ["en", "hi"];

        if (first.Languages.Count > 0)
        {
            string primary = first.Languages[0];
            if (IsEnglish(primary))
            {
                var report = RealWordValidator.AnalyzeTranscript(first.Text, "hinglish-en", dictionary);
                if (RealWordValidator.ContainsHinglishCue(first.Text) &&
                    (first.AvgLogProb is < -0.45 || report.UnrecognizedWords > 0))
                {
                    return ["hi"];
                }
                if (report.HasGibberish && report.RepairableWords == 0)
                {
                    return ["en", "hi"];
                }
                return [];
            }

            if (IsHindi(primary))
            {
                var deva = HinglishTransliterator.AnalyzeDevanagari(first.Text);
                if (deva.EnglishLoanwords > deva.NativeHindiWords ||
                    (deva.UnattestedWords > 0 && first.AvgLogProb is < -0.35))
                {
                    return ["en"];
                }
                return [];
            }

            if (SuspiciousIndianEnglishMisdetections.Contains(primary) ||
                (first.AvgLogProb is < -0.55 && first.Text.All(c => c <= '\u024F' || !char.IsLetter(c))))
            {
                return ["en"];
            }
        }
        else if (first.AvgLogProb is < -0.55)
        {
            var report = RealWordValidator.AnalyzeTranscript(first.Text, "hinglish-en", dictionary);
            if (report.HasGibberish) return ["en", "hi"];
        }

        return [];
    }

    private static bool ShouldSwitchToRetry(
        SttPassOutcome first,
        SttPassOutcome retry,
        string retryLanguage,
        string? settingsLanguage,
        bool firstUsable,
        IReadOnlyList<DictionaryEntry> dictionary,
        out string? alternateText)
    {
        alternateText = null;
        if (IsFragmented(retry.Text)) return false;

        if (!firstUsable) return true;
        if (first.MaxSegmentEndSec is double end && retry.MaxSegmentEndSec < end - 0.75) return false;

        if (retryLanguage == "en")
        {
            // When primary was Hindi/other and retry is English, switch if primary had weak
            // native Hindi evidence or was mostly Devanagari-spelled English words.
            var enReport = RealWordValidator.AnalyzeTranscript(retry.Text, "en", dictionary);
            if (enReport.TotalProseWords == 0 || enReport.UnrecognizedWords > 0 || enReport.ValidWordRatio < 0.85)
            {
                return false;
            }

            if (HinglishTransliterator.ContainsDevanagari(first.Text))
            {
                var deva = HinglishTransliterator.AnalyzeDevanagari(first.Text);
                bool hasUnambiguousHindiInEnglish = RealWordValidator.ContainsHinglishCue(retry.Text);
                bool noOrStrayStrictHindi = deva.StrictHindiWords == 0 ||
                                            deva.EnglishLoanwords >= Math.Max(3, deva.StrictHindiWords * 4);
                bool mostlyEnglishInDeva = deva.EnglishLoanwords >= 2 &&
                                           noOrStrayStrictHindi &&
                                           deva.EnglishLoanwords >= deva.NativeHindiWords &&
                                           !hasUnambiguousHindiInEnglish;
                bool pureUnattested = deva.NativeHindiWords == 0 && (deva.EnglishLoanwords > 0 || deva.UnattestedWords > 0);
                if ((mostlyEnglishInDeva || pureUnattested) &&
                    retry.AvgLogProb >= first.AvgLogProb - 0.15)
                {
                    return true;
                }
                return false;
            }

            // Auto-mode rescue from suspicious non-English language (e.g. Welsh/Dutch) to clean English.
            if (string.Equals(settingsLanguage?.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
            {
                return retry.AvgLogProb >= first.AvgLogProb - 0.05 ||
                       (first.Languages.Count > 0 && SuspiciousIndianEnglishMisdetections.Contains(first.Languages[0]));
            }

            return false;
        }

        // retryLanguage == "hi"
        string roman = HinglishTransliterator.ToRomanHinglish(retry.Text);
        if (!RealWordValidator.ContainsHinglishCue(roman)) return false;
        if (retry.AvgLogProb < first.AvgLogProb - 0.08) return false;

        var firstReport = RealWordValidator.AnalyzeTranscript(first.Text, "hinglish-en", dictionary);
        var retryReport = RealWordValidator.AnalyzeTranscript(roman, "hinglish-en", dictionary);

        bool shouldPrefer =
            IsFragmented(first.Text) ||
            (firstReport.NonRealWords > 0 && retryReport.NonRealWords == 0 &&
                retry.AvgLogProb >= first.AvgLogProb - 0.05) ||
            ((RealWordValidator.ContainsHinglishCue(first.Text) || first.AvgLogProb is < -0.65) &&
                retry.AvgLogProb >= first.AvgLogProb + 0.15) ||
            (retry.MaxSegmentEndSec > first.MaxSegmentEndSec + 0.75 &&
                TextPostProcessor.CountWords(retry.Text) >= TextPostProcessor.CountWords(first.Text) + 2 &&
                SharesRecognizedWord(first.Text, roman));

        if (!shouldPrefer) return false;

        if (!HinglishTransliterator.ContainsDevanagari(first.Text) &&
            !IsFragmented(first.Text) &&
            !string.Equals(first.Text.Trim(), retry.Text.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            alternateText = first.Text.Trim();
        }

        return true;
    }

    private static bool SharesRecognizedWord(string first, string retry)
    {
        var words = Regex.Matches(first, @"[\p{L}\p{Nd}]{3,}")
            .Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Regex.Matches(retry, @"[\p{L}\p{Nd}]+")
            .Any(match => words.Contains(match.Value));
    }

    private static bool IsFragmented(string text)
    {
        if (!text.Contains(',')) return false;
        string roman = HinglishTransliterator.ToRomanHinglish(text);
        return RealWordValidator.ContainsHinglishCue(roman) && LocalFluencyEngine.RepairFragmentedHinglish(roman) != roman;
    }

    private static bool IsEnglish(string code) => code.ToLowerInvariant() is "en" or "eng" or "english";
    private static bool IsHindi(string code) => code.ToLowerInvariant() is "hi" or "hin" or "hindi";

    private async Task<SttPassOutcome> SendSttPassAsync(
        byte[] wavBytes,
        string endpoint,
        string apiKey,
        string model,
        string? apiLanguage,
        string? effectivePrompt,
        ResponseDetail detail,
        bool mixed,
        bool sendTemperature,
        CancellationToken cancellationToken)
    {
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(wavBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(fileContent, "file", "dictation.wav");
        form.Add(new StringContent(model), "model");
        form.Add(new StringContent(detail == ResponseDetail.VerboseJson ? "verbose_json" : "json"), "response_format");
        if (detail == ResponseDetail.TokenLogProbs)
        {
            form.Add(new StringContent("logprobs"), "include[]");
        }
        if (sendTemperature)
        {
            form.Add(new StringContent("0"), "temperature");
        }

        if (string.Equals(model, "gpt-transcribe", StringComparison.OrdinalIgnoreCase))
        {
            if (mixed)
            {
                form.Add(new StringContent("en"), "languages[]");
                form.Add(new StringContent("hi"), "languages[]");
            }
            else if (!string.IsNullOrWhiteSpace(apiLanguage))
            {
                form.Add(new StringContent(apiLanguage), "languages[]");
            }
        }
        else if (!string.IsNullOrWhiteSpace(apiLanguage))
        {
            form.Add(new StringContent(apiLanguage), "language");
        }

        if (!string.IsNullOrWhiteSpace(effectivePrompt))
        {
            form.Add(new StringContent(effectivePrompt), "prompt");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = form
        };

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                string providerMessage = TryExtractErrorMessage(body);
                string message = response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Invalid Cloud STT API key (401/403).",
                    HttpStatusCode.TooManyRequests => "Cloud STT rate limit reached (429). Try again shortly.",
                    _ => $"Cloud STT failed ({(int)response.StatusCode}): {providerMessage}"
                };

                return new SttPassOutcome(false, response.StatusCode, string.Empty, [], ErrorMessage: message);
            }

            if (response.Content.Headers.ContentType?.MediaType == "text/plain" &&
                !body.TrimStart().StartsWith('{'))
            {
                return new SttPassOutcome(true, response.StatusCode, body, []);
            }

            return ParseTranscriptionPayload(body, response.StatusCode);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new SttPassOutcome(false, 0, string.Empty, [], ErrorMessage: "Cloud STT request timed out.");
        }
        catch (JsonException)
        {
            return new SttPassOutcome(false, 0, string.Empty, [], ErrorMessage: "Cloud STT returned an invalid transcript.");
        }
        catch (HttpRequestException ex)
        {
            return new SttPassOutcome(false, 0, string.Empty, [], ErrorMessage: $"Network error calling Cloud STT: {ex.Message}");
        }
    }

    private sealed record SttPassOutcome(
        bool Success,
        HttpStatusCode StatusCode,
        string Text,
        IReadOnlyList<string> Languages,
        double? AvgLogProb = null,
        double? MaxSegmentEndSec = null,
        bool AllSegmentsSilent = false,
        string? ErrorMessage = null);

    private static SttPassOutcome ParseTranscriptionPayload(string json, HttpStatusCode status)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("text", out var textElement) ||
            textElement.ValueKind != JsonValueKind.String)
        {
            throw new JsonException("Missing transcript text.");
        }
        string text = textElement.GetString()!;

        var languages = new List<string>();
        if (root.TryGetProperty("language", out var language) && language.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(language.GetString()))
        {
            languages.Add(language.GetString()!.Trim());
        }
        if (root.TryGetProperty("languages", out var detected) && detected.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in detected.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("code", out var code) &&
                    code.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(code.GetString()))
                {
                    languages.Add(code.GetString()!.Trim());
                }
            }
        }

        if (!root.TryGetProperty("segments", out var segments) || segments.ValueKind != JsonValueKind.Array)
        {
            double? tokenAverage = null;
            if (root.TryGetProperty("logprobs", out var tokens) && tokens.ValueKind == JsonValueKind.Array)
            {
                var tokenProbs = tokens.EnumerateArray()
                    .Where(token => token.ValueKind == JsonValueKind.Object)
                    .Select(token => ReadNumber(token, "logprob"))
                    .Where(n => n.HasValue)
                    .Select(n => n!.Value)
                    .ToList();
                if (tokenProbs.Count > 0) tokenAverage = tokenProbs.Average();
            }
            return new SttPassOutcome(true, status, text, languages, tokenAverage);
        }

        var spokenSegments = new List<string>();
        bool removedSilence = false;
        int retained = 0;
        var logProbabilities = new List<double>();
        double? lastEnd = null;
        foreach (var segment in segments.EnumerateArray())
        {
            if (segment.ValueKind != JsonValueKind.Object) continue;
            double? logProb = ReadNumber(segment, "avg_logprob");
            // Whisper's silence rule pairs these measurements on the very same segment.
            if (ReadNumber(segment, "no_speech_prob") is > 0.6 && logProb is <= -1.0)
            {
                removedSilence = true;
                continue;
            }

            retained++;
            if (segment.TryGetProperty("text", out var part) && part.ValueKind == JsonValueKind.String)
            {
                spokenSegments.Add(part.GetString()!.Trim());
            }
            if (logProb.HasValue) logProbabilities.Add(logProb.Value);
            if (ReadNumber(segment, "end") is double end)
            {
                lastEnd = Math.Max(lastEnd ?? 0, end);
            }
        }

        if (removedSilence)
        {
            if (retained != spokenSegments.Count)
            {
                throw new JsonException("Cannot separate silent segments from the transcript.");
            }
            text = string.Join(" ", spokenSegments);
        }
        return new SttPassOutcome(true, status, text, languages,
            logProbabilities.Count == 0 ? null : logProbabilities.Average(),
            lastEnd, AllSegmentsSilent: removedSilence && retained == 0);
    }

    private static double? ReadNumber(JsonElement segment, string name) =>
        segment.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetDouble(out double number) && double.IsFinite(number) ? number : null;

    private static string TryExtractErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return "Empty response";
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var errorObj) &&
                errorObj.ValueKind == JsonValueKind.Object &&
                errorObj.TryGetProperty("message", out var msgEl) &&
                msgEl.ValueKind == JsonValueKind.String)
            {
                return msgEl.GetString() ?? body;
            }
        }
        catch (JsonException)
        {
        }

        return body.Length > 180 ? body[..180] + "..." : body;
    }
}
