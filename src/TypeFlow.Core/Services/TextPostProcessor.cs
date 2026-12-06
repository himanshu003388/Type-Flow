using System.Text.RegularExpressions;
using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

public static partial class TextPostProcessor
{
    [GeneratedRegex(@"(?:^|(?<=\s))(?!(?-i:[A-Z]{2,})\b)(?:um+|uh+|er+|ah+|hmm+|erm)(?:[,\.\!\?]*)(?=\s|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex FillerRegex();

    [GeneratedRegex(@"[ \t]{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"[ \t]+([,\.\!\?;:])", RegexOptions.Compiled)]
    private static partial Regex SpaceBeforePunctuationRegex();

    public static string Process(
        string? text,
        IReadOnlyList<DictionaryEntry> dictionary,
        bool removeFillers,
        bool normalizeOutput = true)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        string current = text.Trim();

        if (removeFillers)
        {
            current = RemoveFillerWords(current);
        }

        // 1. Check whole-utterance snippet triggers first (ignoring trailing sentence punctuation)
        string strippedForSnippet = current.TrimEnd('.', '!', '?', ',', ' ');
        foreach (var entry in dictionary)
        {
            if (!entry.Enabled || entry.Kind != EntryKind.Snippet || string.IsNullOrWhiteSpace(entry.Trigger))
            {
                continue;
            }

            if (string.Equals(strippedForSnippet, entry.Trigger.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return entry.Replacement;
            }
        }

        // 2. Inline snippet phrase replacements
        // Normalize the spoken text first so exact spellings and snippet whitespace survive.
        if (normalizeOutput) current = NormalizeSpacingAndLeadingCase(current);
        foreach (var entry in dictionary)
        {
            if (!entry.Enabled || entry.Kind != EntryKind.Snippet || string.IsNullOrWhiteSpace(entry.Trigger))
            {
                continue;
            }

            string pattern = $@"(?<!\w){Regex.Escape(entry.Trigger.Trim())}(?!\w)";
            current = Regex.Replace(current, pattern, _ => entry.Replacement, RegexOptions.IgnoreCase);
        }

        // 3. Vocabulary casing / term normalization
        foreach (var entry in dictionary)
        {
            if (!entry.Enabled || entry.Kind != EntryKind.Vocabulary || string.IsNullOrWhiteSpace(entry.Trigger))
            {
                continue;
            }

            string replacement = string.IsNullOrWhiteSpace(entry.Replacement)
                ? entry.Trigger.Trim()
                : entry.Replacement.Trim();

            string pattern = $@"(?<!\w){Regex.Escape(entry.Trigger.Trim())}(?!\w)";
            current = Regex.Replace(current, pattern, _ => replacement, RegexOptions.IgnoreCase);
        }

        return current;
    }

    public static string BuildWhisperPromptHint(IReadOnlyList<DictionaryEntry> dictionary, int maxLength = 350)
    {
        var terms = dictionary
            .Where(e => e.Enabled && e.Kind == EntryKind.Vocabulary)
            .Select(e => string.IsNullOrWhiteSpace(e.Replacement) ? e.Trigger.Trim() : e.Replacement.Trim())
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        // A partial name can teach Whisper an invented spelling. Include only
        // complete vocabulary entries that fit in the provider's hint budget.
        var included = new List<string>();
        int length = 0;
        foreach (string term in terms)
        {
            int added = term.Length + (included.Count == 0 ? 0 : 2);
            if (added > maxLength - length) continue;
            included.Add(term);
            length += added;
        }

        return string.Join(", ", included);
    }

    private static string RemoveFillerWords(string input)
    {
        string cleaned = FillerRegex().Replace(input, " ");
        cleaned = SpaceBeforePunctuationRegex().Replace(cleaned, "$1");
        cleaned = MultiSpaceRegex().Replace(cleaned, " ").Trim();
        cleaned = cleaned.TrimStart(',', ' ');
        return NormalizeSpacingAndLeadingCase(cleaned);
    }

    private static string NormalizeSpacingAndLeadingCase(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var lines = text.Split(["\r\n", "\n"], StringSplitOptions.None);
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = MultiSpaceRegex().Replace(lines[i], " ").Trim();
        }

        string normalized = string.Join("\r\n", lines).Trim();
        int firstSep = normalized.IndexOfAny([' ', '\r', '\n']);
        string firstToken = firstSep >= 0 ? normalized[..firstSep] : normalized;
        bool startsWithEmailOrUrl = firstToken.Contains('@') || firstToken.Contains("://", StringComparison.Ordinal);

        if (!startsWithEmailOrUrl && normalized.Length > 0 && char.IsLower(normalized[0]))
        {
            normalized = char.ToUpper(normalized[0]) + normalized[1..];
        }

        return normalized;
    }

    public static int CountWords(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        return text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
    }
}
