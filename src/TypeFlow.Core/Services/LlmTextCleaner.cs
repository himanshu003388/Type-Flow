using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

public interface ITextCleaner
{
    Task<string> CleanAsync(
        string rawText,
        AppSettings settings,
        ActiveWindowContext windowContext,
        CancellationToken cancellationToken = default);

    Task<string> CleanAsync(
        string rawText,
        string? alternateDraft,
        AppSettings settings,
        ActiveWindowContext windowContext,
        CancellationToken cancellationToken = default)
        => CleanAsync(rawText, settings, windowContext, cancellationToken);
}

public sealed class LlmTextCleaner : ITextCleaner
{
    private readonly HttpClient _http;

    public LlmTextCleaner(HttpClient http)
    {
        _http = http;
    }

    public Task<string> CleanAsync(
        string rawText,
        AppSettings settings,
        ActiveWindowContext windowContext,
        CancellationToken cancellationToken = default)
        => CleanAsync(rawText, null, settings, windowContext, cancellationToken);

    public async Task<string> CleanAsync(
        string rawText,
        string? alternateDraft,
        AppSettings settings,
        ActiveWindowContext windowContext,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawText) ||
            settings.CleanupLevel == CleanupLevel.None ||
            !settings.EnableAiCleanup ||
            !IsConfigured(settings))
        {
            return rawText;
        }

        var (endpoint, apiKey, model) = ResolveEndpoint(settings);
        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(model))
        {
            return rawText;
        }

        string systemPrompt = BuildSystemPrompt(settings, windowContext, !string.IsNullOrWhiteSpace(alternateDraft));
        string userMessage = string.IsNullOrWhiteSpace(alternateDraft)
            ? rawText
            : $"Primary transcript (Hindi-anchored): {rawText}\nSecondary draft (English-hearing): {alternateDraft}";

        // max_tokens is a token budget, not a character budget. Using the raw string
        // length under-counted badly for long takes and the old 1024 cap truncated the
        // cleaned output. Estimate tokens (~4 chars each) and leave generous headroom.
        int estimatedInputTokens = (userMessage.Length / 4) + 64;
        int maxTokens = Math.Clamp(estimatedInputTokens * 2, 256, 4096);

        var payload = new
        {
            model,
            temperature = 0.0,
            max_tokens = maxTokens,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userMessage }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(6));

            using var response = await _http.SendAsync(request, timeoutCts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return rawText;
            }

            string body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            string? cleaned = TryExtractAssistantContent(body);
            return string.IsNullOrWhiteSpace(cleaned) ||
                !TranscriptLanguagePolicy.IsScriptCompatible(cleaned, settings.Language) ||
                !KeepsDictatedWords(rawText, alternateDraft, cleaned, settings.Language)
                ? rawText : cleaned.Trim();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or JsonException)
        {
            return rawText;
        }
    }

    public static bool IsConfigured(AppSettings settings)
    {
        var (endpoint, apiKey, model) = ResolveEndpoint(settings);
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || string.IsNullOrWhiteSpace(model))
        {
            return false;
        }

        bool requiresKey = settings.CleanupPreset is not CleanupProviderPreset.Ollama and not CleanupProviderPreset.Custom;
        if (settings.CleanupPreset == CleanupProviderPreset.SameAsCloudStt && settings.CloudSttPreset == CloudProviderPreset.Custom)
            requiresKey = false;
        return !requiresKey || !string.IsNullOrWhiteSpace(apiKey);
    }

    public static (string Endpoint, string ApiKey, string Model) ResolveEndpoint(AppSettings settings)
    {
        string endpoint = settings.CleanupBaseUrl?.Trim() ?? string.Empty;
        string model = settings.CleanupModel?.Trim() ?? string.Empty;
        bool sameOrigin = Uri.TryCreate(settings.CloudSttBaseUrl, UriKind.Absolute, out var speechUri) &&
            Uri.TryCreate(endpoint, UriKind.Absolute, out var cleanupUri) &&
            Uri.Compare(speechUri, cleanupUri, UriComponents.SchemeAndServer,
                UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;

        if (settings.CleanupPreset == CleanupProviderPreset.SameAsCloudStt)
        {
            var defaults = AppSettings.GetDefaultCleanup(settings.CleanupPreset, settings.CloudSttPreset);
            if (!sameOrigin)
            {
                // Older settings can retain Groq's cleanup URL after switching speech providers.
                if (settings.CloudSttPreset == CloudProviderPreset.Custom ||
                    !Uri.TryCreate(defaults.BaseUrl, UriKind.Absolute, out var defaultUri) ||
                    speechUri is null || !string.Equals(defaultUri.Authority, speechUri.Authority, StringComparison.OrdinalIgnoreCase) ||
                    defaultUri.Scheme != speechUri.Scheme)
                    return (string.Empty, string.Empty, string.Empty);

                endpoint = defaults.BaseUrl;
                model = defaults.Model;
                sameOrigin = true;
            }
            if (string.IsNullOrWhiteSpace(model)) model = defaults.Model;
        }

        string key = settings.CleanupApiKey?.Trim() ?? string.Empty;
        if (key.Length == 0 && sameOrigin) key = settings.CloudSttApiKey?.Trim() ?? string.Empty;
        return (endpoint, settings.CleanupPreset == CleanupProviderPreset.Ollama ? string.Empty : key, model);
    }

    public static string BuildSystemPrompt(AppSettings settings, ActiveWindowContext context, bool hasDualDraft = false)
    {
        var sb = new StringBuilder();
        sb.Append(settings.CleanupLevel == CleanupLevel.Medium
            ? "You are a dictation editor. Fix grammar, punctuation, capitalization, clear filler words and explicit self-corrections. Format spoken lists. Preserve the speaker's wording, names, and meaning. "
            : "You are a dictation text cleaner. Rewrite the user's spoken transcript ONLY by fixing punctuation, capitalization, grammar, removing speech fillers (um, uh), formatting spoken lists, and resolving self-corrections (e.g. 'meet Tuesday no Wednesday' -> 'meet Wednesday'). ");
        if (AppSettings.IsHinglishMode(settings.Language))
        {
            sb.Append("The speaker may use English, Hindi, or both. Preserve English sentences in English. Write Hindi in Romanized Hinglish and keep the original language of each phrase. Ensure every word is a real, properly spelled English word or natural Romanized Hindi word (fixing phonetic STT or Devanagari-transliterated English typos such as 'ditekshan' -> 'detection', 'raindam' -> 'random', 'krna' -> 'karna') without translating Hindi phrases into English. Preserve unfamiliar proper names and technical terms. Resolve explicit Hinglish self-corrections such as 'nahi wait'. ");
        }
        else if (AppSettings.SupportsHinglishOutput(settings.Language))
        {
            sb.Append("If the speaker mixes English and Hindi (Hinglish), keep English words in English and render Hindi words naturally in Romanized Hinglish Latin letters, fixing obvious phonetic Hinglish STT typos (like 'zun' -> 'sun', 'rhe' -> 'rahe', 'ditekshan' -> 'detection') without translating Hindi phrases into English. ");
        }
        if (AppSettings.SupportsHinglishOutput(settings.Language))
            sb.Append("Write connected phrases as continuous sentences. Remove commas inserted between individual words while keeping genuine lists and clause breaks. ");
        if (hasDualDraft)
        {
            sb.Append("Use the Primary transcript as the source. The Secondary draft is an alternate hearing of the same audio. Use it only to restore English spellings at matching positions in the Primary transcript. ");
        }
        sb.Append("Do NOT answer questions, do NOT add new information, and do NOT wrap output in quotes or explanations. Output ONLY the final cleaned text.");

        if (settings.EnableAppAwareFormatting)
        {
            sb.Append(context.Category switch
            {
                AppCategory.Coding => " Context: code editor or terminal. Preserve technical identifiers, camelCase/snake_case symbols, CLI flags, and file names.",
                AppCategory.Email => " Context: email client. Use clean, polite sentences and paragraph breaks where natural.",
                AppCategory.Chat => " Context: team chat. Keep tone concise and natural without overly formal formatting.",
                AppCategory.Document => " Context: document/notes. Use clear prose and punctuation.",
                _ => string.Empty
            });
        }

        string vocab = TextPostProcessor.BuildWhisperPromptHint(settings.Dictionary, 250);
        if (!string.IsNullOrWhiteSpace(vocab))
        {
            sb.Append(" Preferred spellings: ").Append(vocab).Append('.');
        }

        return sb.ToString();
    }

    private static readonly Regex Words = new(@"[\p{L}\p{M}\p{Nd}]+", RegexOptions.CultureInvariant);

    private static bool KeepsDictatedWords(string raw, string? alternate, string cleaned, string? language)
    {
        // An editor sometimes answers a dictated question or translates the entire take.
        // Compare against both hearings in a common script before accepting a rewrite.
        string[] Tokens(string draft)
        {
            if (AppSettings.SupportsHinglishOutput(language))
                draft = HinglishTransliterator.ToRomanHinglish(draft);
            return Words.Matches(draft).Select(m => m.Value).ToArray();
        }

        var original = Tokens(raw);
        var output = Tokens(cleaned);
        if (output.Length == 0 || output.Length > original.Length + Math.Max(1, original.Length / 3) ||
            output.Length * 3 < original.Length)
            return false;

        var counts = original.CountBy(word => word, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(alternate))
        {
            foreach (var (word, count) in Tokens(alternate).CountBy(word => word, StringComparer.OrdinalIgnoreCase))
                counts[word] = Math.Max(counts.GetValueOrDefault(word), count);
        }
        int matched = 0;
        var unmatchedOutput = new List<string>();
        foreach (string word in output)
        {
            if (counts.GetValueOrDefault(word) > 0)
            {
                counts[word]--;
                matched++;
            }
            else
            {
                unmatchedOutput.Add(word);
            }
        }

        // Allow phonetic spelling repairs (e.g., "aai" -> "I", "ditekshan" -> "detection",
        // "tok" -> "talk", "recieve" -> "receive") against remaining pool words while still
        // rejecting translations or chatbot answers.
        if (unmatchedOutput.Count > 0)
        {
            var remainingPool = counts.Where(kv => kv.Value > 0).Select(kv => kv.Key).ToList();
            foreach (string outWord in unmatchedOutput)
            {
                string? phoneticHit = remainingPool.FirstOrDefault(rawWord =>
                    counts.GetValueOrDefault(rawWord) > 0 && RealWordValidator.ArePhoneticallyRelated(rawWord, outWord));
                if (phoneticHit is not null)
                {
                    counts[phoneticHit]--;
                    matched++;
                }
            }
        }

        return matched * 2 > output.Length;
    }

    private static string? TryExtractAssistantContent(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("choices", out var choices) &&
            choices.ValueKind == JsonValueKind.Array &&
            choices.GetArrayLength() > 0)
        {
            var first = choices[0];
            if (first.ValueKind == JsonValueKind.Object &&
                first.TryGetProperty("finish_reason", out var finish) &&
                finish.ValueKind == JsonValueKind.String && finish.GetString() == "length") return null;
            if (first.ValueKind == JsonValueKind.Object && first.TryGetProperty("message", out var msg) &&
                msg.ValueKind == JsonValueKind.Object &&
                msg.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String)
            {
                return content.GetString();
            }
        }

        return null;
    }
}
