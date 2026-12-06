using System.Text;
using System.Text.RegularExpressions;
using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

/// <summary>
/// Applies offline dictation editing, including self-corrections, grammar and formatting.
/// </summary>
public static partial class LocalFluencyEngine
{
    private static readonly Dictionary<string, string> ContractionFixes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["i"] = "I",
        ["im"] = "I'm",
        ["i'm"] = "I'm",
        ["ive"] = "I've",
        ["i've"] = "I've",
        ["i'll"] = "I'll",
        ["i'd"] = "I'd",
        ["dont"] = "don't",
        ["cant"] = "can't",
        ["wont"] = "won't",
        ["didnt"] = "didn't",
        ["doesnt"] = "doesn't",
        ["isnt"] = "isn't",
        ["arent"] = "aren't",
        ["wasnt"] = "wasn't",
        ["werent"] = "weren't",
        ["havent"] = "haven't",
        ["hasnt"] = "hasn't",
        ["hadnt"] = "hadn't",
        ["wouldnt"] = "wouldn't",
        ["couldnt"] = "couldn't",
        ["shouldnt"] = "shouldn't",
        ["youre"] = "you're",
        ["theyre"] = "they're",
        ["thats"] = "that's",
        ["whats"] = "what's",
        ["heres"] = "here's",
        ["theres"] = "there's"
    };

    private static readonly string[] OrdinalWords = ["first", "second", "third", "fourth", "fifth"];
    private static readonly string[] OrdinalLyWords = ["firstly", "secondly", "thirdly", "fourthly", "fifthly"];

    [GeneratedRegex(@"[ \t]*\b(?:new paragraph|next paragraph)\b[ \t]*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex NewParagraphCmdRegex();

    [GeneratedRegex(@"[ \t]*\b(?:new line|next line)\b[ \t]*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex NewLineCmdRegex();

    [GeneratedRegex(@"[ \t]*\b(?:question mark)\b[ \t]*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex QuestionMarkCmdRegex();

    [GeneratedRegex(@"[ \t]*\b(?:exclamation mark|exclamation point)\b[ \t]*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ExclamationCmdRegex();

    [GeneratedRegex(@"[ \t]*\b(?:full stop)\b[ \t]*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex FullStopCmdRegex();

    [GeneratedRegex(@"[ \t]*\b(?:semicolon)\b[ \t]*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SemicolonCmdRegex();

    [GeneratedRegex(@"(?:^|(?<=\s))(?!(?-i:[A-Z]{2,})\b)(?:um+|uh+|er+|ah+|hmm+|erm)(?:[,\.\!\?]*)(?=\s|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex FillerRegex();

    [GeneratedRegex(@"(?:^|(?<=\s))(?:you know what i mean|you know|sort of|kind of)(?:,)?(?=\s)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex MediumFillerRegex();

    // Limit stutter removal to common function words. Repetition carries
    // meaning in both "very very" and Hindi phrases such as "baar baar".
    [GeneratedRegex(@"\b(i|we|you|they|the|a|an)[ \t]+\1\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DuplicateWordRegex();

    [GeneratedRegex(@"(?:,|\.{3}|\s)\s*\b(?:scratch that|never mind|cancel that|chhodo|rehne do)\b[,\.\!\?]?\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex CancelPivotRegex();

    [GeneratedRegex(@"(?:(?:,|\.{3})\s*(?:actually(?:\s+make\s+it)?|wait,?\s+no|no,?\s+wait|nahi,?\s+wait|wait,?\s+nahi|sorry,?\s+actually|i\s+mean|(?<matlab>(?-i:matlab))|make\s+that|rather)|(?:\s+(?:actually\s+make\s+it|wait,?\s+no|no,?\s+wait|nahi,?\s+wait|wait,?\s+nahi|i\s+mean|make\s+that)))\b[,\.\s]*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex BacktrackPivotRegex();

    [GeneratedRegex(@"[ \t]{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"[ \t]+([,\.\!\?;:])", RegexOptions.Compiled)]
    private static partial Regex SpaceBeforePunctuationRegex();

    [GeneratedRegex(@"(?<!\S)([\p{L}']+[!?])(?=\p{L})", RegexOptions.Compiled)]
    private static partial Regex MissingSpaceAfterPunctRegex();

    [GeneratedRegex(@"\b(best regards|warm regards|kind regards|sincerely|thanks|cheers),\s+([a-z]+)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex EmailSignoffRegex();

    // Only join runs of comma-separated single words with evidence of a Hindi sentence.
    // Numeric grouping, ordinary clause breaks, and enumerations of nouns stay intact.
    [GeneratedRegex(@"(?<![\w'-])\p{L}+(?:[ \t]*,[ \t]*\p{L}+){3,}(?![\w'-])")]
    private static partial Regex CommaSeparatedWords();

    [GeneratedRegex(@"\b(?:kya|kyun|kaise|mujhe|tumhe|yeh|hai|hain|hoon|raha|rahi|rahe|sakta|sakti|sakte|kar|karna|ko|mein|ki|ke)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HindiGrammarWord();

    internal static string RepairFragmentedHinglish(string text)
    {
        if (!text.Contains(',')) return text;
        return CommaSeparatedWords().Replace(text, match =>
        {
            if (HindiGrammarWord().Count(match.Value) < 2) return match.Value;
            return string.Join(' ', match.Value.Split(',', StringSplitOptions.TrimEntries));
        });
    }

    public static string Process(
        string? text,
        AppSettings settings,
        ActiveWindowContext context,
        bool alreadyCleanedByLlm = false)
        => Process(text, settings, context, alreadyCleanedByLlm, alternateDraft: null);

    public static string Process(
        string? text,
        AppSettings settings,
        ActiveWindowContext context,
        bool alreadyCleanedByLlm,
        string? alternateDraft)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        string current = text.Trim();
        bool hinglish = AppSettings.IsHinglishMode(settings.Language ?? "hinglish-en");
        bool supportsHinglish = AppSettings.SupportsHinglishOutput(settings.Language);

        // Roman script is the requested output language even when editing is off.
        if (hinglish || (supportsHinglish && settings.CleanupLevel != CleanupLevel.None))
        {
            current = HinglishTransliterator.ToRomanHinglish(current, alreadyCleanedByLlm ? null : alternateDraft);
        }

        if (settings.CleanupLevel == CleanupLevel.None)
            return TextPostProcessor.Process(current, settings.Dictionary, removeFillers: false, normalizeOutput: false);

        if (settings.EnableGrammarAndPunctuation && supportsHinglish)
            current = RepairFragmentedHinglish(current);

        if (settings.EnableGrammarAndPunctuation && context.Category != AppCategory.Coding &&
            (supportsHinglish || string.Equals(settings.Language?.Trim(), "en", StringComparison.OrdinalIgnoreCase)))
        {
            current = RepairSpellings(current, settings.Dictionary, supportsHinglish, repairEnglish: true);
        }

        if (!alreadyCleanedByLlm)
        {
            if (settings.EnableGrammarAndPunctuation)
            {
                current = ApplySpokenPunctuationCommands(current);
            }

            if (settings.EnableLocalFillerRemoval)
            {
                current = RemoveFillersAndStutters(current, settings.CleanupLevel == CleanupLevel.Medium);
            }

            if (settings.EnableBacktrackingAndLists)
            {
                current = ApplyBacktracking(current);
                current = FormatSpokenLists(current);
            }

            if (settings.EnableGrammarAndPunctuation)
            {
                current = ApplyGrammarAndCapitalization(current, context);
            }

            if (settings.EnableAppAwareFormatting)
            {
                current = ApplyAppAwareStyle(current, context);
            }
        }

        // Always apply user dictionary & snippets consistently
        return TextPostProcessor.Process(current, settings.Dictionary, removeFillers: false);
    }

    public static string RepairRomanHinglishTypos(string input)
        => RepairSpellings(input, [], repairHinglish: true, repairEnglish: false);

    private static string RepairSpellings(string input, IReadOnlyList<DictionaryEntry> dictionary, bool repairHinglish, bool repairEnglish)
        => RealWordValidator.RepairNonRealWords(input, repairHinglish, repairEnglish, dictionary);

    public static string ApplySpokenPunctuationCommands(string input)
    {
        string text = input;
        text = QuestionMarkCmdRegex().Replace(text, "? ");
        text = ExclamationCmdRegex().Replace(text, "! ");
        text = FullStopCmdRegex().Replace(text, ". ");
        text = SemicolonCmdRegex().Replace(text, "; ");
        text = NewParagraphCmdRegex().Replace(text, "\r\n\r\n");
        text = NewLineCmdRegex().Replace(text, "\r\n");

        // Handle trailing "period" / "comma" safely (so "time period" mid-sentence stays intact)
        text = Regex.Replace(text, @"[ \t]+\bperiod\b[\.\s]*$", ".", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"[ \t]+\bcomma\b[\,\s]*$", ",", RegexOptions.IgnoreCase);
        return CleanWhitespacePreservingNewlines(text);
    }

    public static string RemoveFillersAndStutters(string input, bool aggressiveMedium)
    {
        string text = FillerRegex().Replace(input, " ");
        if (aggressiveMedium)
        {
            text = MediumFillerRegex().Replace(text, " ");
        }

        text = DuplicateWordRegex().Replace(text, "$1");

        text = SpaceBeforePunctuationRegex().Replace(text, "$1");
        return CleanWhitespacePreservingNewlines(text).TrimStart(',', ' ');
    }

    public static string ApplyBacktracking(string input)
    {
        string text = input;

        // 1. Handle explicit "scratch that / never mind" cancel phrases
        var cancelMatch = CancelPivotRegex().Match(text);
        while (cancelMatch.Success)
        {
            string before = text[..cancelMatch.Index];
            string after = text[(cancelMatch.Index + cancelMatch.Length)..];
            int lastBoundary = before.LastIndexOfAny(['.', '!', '?', '\n']);
            string prefix = lastBoundary >= 0 ? before[..(lastBoundary + 1)] + " " : string.Empty;
            text = (prefix + after).Trim();
            cancelMatch = CancelPivotRegex().Match(text);
        }

        // 2. Handle course corrections like "meet at 2, actually 3" or "send Tuesday, wait no, Wednesday"
        int guard = 0;
        while (guard++ < 5)
        {
            var match = BacktrackPivotRegex().Matches(text).FirstOrDefault(candidate =>
                !candidate.Groups["matlab"].Success || RealWordValidator.HasNearbyHindiCue(text, candidate.Index, candidate.Index + candidate.Length));
            if (match is null)
            {
                break;
            }

            string before = text[..match.Index].TrimEnd();
            string after = text[(match.Index + match.Length)..].TrimStart();
            if (string.IsNullOrEmpty(after))
            {
                break;
            }

            // Isolate current sentence inside 'before' and first sentence inside 'after'
            int sentBreakBefore = before.LastIndexOfAny(['.', '!', '?', '\n']);
            string priorSentences = sentBreakBefore >= 0 ? before[..(sentBreakBefore + 1)] + " " : string.Empty;
            string currentClause = sentBreakBefore >= 0 ? before[(sentBreakBefore + 1)..].Trim() : before;

            int sentBreakAfter = after.IndexOfAny(['.', '!', '?', '\n']);
            string replacementClause = sentBreakAfter >= 0 ? after[..sentBreakAfter].Trim() : after;
            string remainingSentences = sentBreakAfter >= 0 ? after[sentBreakAfter..] : string.Empty;

            string updatedClause = MergeBacktrackedClause(currentClause, replacementClause);
            text = (priorSentences + updatedClause + remainingSentences).Trim();
        }

        return CleanWhitespacePreservingNewlines(text);
    }

    private static string MergeBacktrackedClause(string beforeClause, string replacement)
    {
        if (string.IsNullOrWhiteSpace(beforeClause))
        {
            return replacement;
        }

        string[] beforeWords = beforeClause.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string[] afterWords = replacement.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (beforeWords.Length == 0 || afterWords.Length == 0)
        {
            return replacement;
        }

        // Anchor match: e.g., "[send it on Tuesday], no wait, [send it on Wednesday]"
        for (int start = 0; start < beforeWords.Length; start++)
        {
            string bNorm = beforeWords[start].Trim(',', '.', ':', ';').ToLowerInvariant();
            string aNorm = afterWords[0].Trim(',', '.', ':', ';').ToLowerInvariant();
            if (bNorm == aNorm && bNorm.Length >= 2)
            {
                string keptPrefix = string.Join(' ', beforeWords[..start]);
                return string.IsNullOrEmpty(keptPrefix) ? replacement : $"{keptPrefix} {replacement}";
            }
        }

        // Continuation splice: e.g., "kal [2 baje], matlab [3 baje call karte hain]"
        for (int aIdx = 1; aIdx < Math.Min(3, afterWords.Length); aIdx++)
        {
            string aNorm = afterWords[aIdx].Trim(',', '.', ':', ';').ToLowerInvariant();
            string bLastNorm = beforeWords[^1].Trim(',', '.', ':', ';').ToLowerInvariant();
            int replaceCount = aIdx + 1;
            if (aNorm.Length >= 2 && aNorm == bLastNorm && beforeWords.Length > replaceCount)
            {
                string keptPrefix = string.Join(' ', beforeWords[..^replaceCount]);
                return $"{keptPrefix} {replacement}";
            }
        }

        // Trailing unit/keyword replacement: e.g., "kal [2 baje] meeting rakhte hain, nahi wait, [3 baje]"
        if (afterWords.Length is >= 2 and <= 3)
        {
            string unitNorm = afterWords[^1].Trim(',', '.', ':', ';').ToLowerInvariant();
            if (unitNorm.Length >= 2)
            {
                for (int u = beforeWords.Length - 1; u >= afterWords.Length - 1; u--)
                {
                    string bUnit = beforeWords[u].Trim(',', '.', ':', ';').ToLowerInvariant();
                    if (bUnit == unitNorm)
                    {
                        int spanStart = u - (afterWords.Length - 1);
                        string head = spanStart > 0 ? string.Join(' ', beforeWords[..spanStart]) : string.Empty;
                        string tail = u + 1 < beforeWords.Length ? string.Join(' ', beforeWords[(u + 1)..]) : string.Empty;
                        return string.Join(' ', new[] { head, replacement, tail }.Where(s => !string.IsNullOrEmpty(s)));
                    }
                }
            }
        }

        // Short value replacement: e.g., "Let's meet at [2], actually [3]" -> replace trailing value tokens
        if (afterWords.Length <= 3 && beforeWords.Length > afterWords.Length)
        {
            int dropCount = afterWords.Length;
            // If before ends with "at 2 PM" (2 tokens) and after is "3", or "2 PM"
            if (dropCount == 1 && beforeWords.Length >= 3 &&
                (beforeWords[^1].Equals("am", StringComparison.OrdinalIgnoreCase) ||
                 beforeWords[^1].Equals("pm", StringComparison.OrdinalIgnoreCase)))
            {
                dropCount = 2;
            }

            string keptPrefix = string.Join(' ', beforeWords[..^dropCount]);
            return $"{keptPrefix} {replacement}";
        }

        // Full clause rewrite fallback
        return replacement;
    }

    public static string FormatSpokenLists(string input)
    {
        // Case 1: Inline numbered items like "1. Apples 2. Bananas 3. Oranges"
        if (Regex.IsMatch(input, @"\b1\.\s+.+?\b2\.\s+", RegexOptions.Singleline))
        {
            string formatted = Regex.Replace(input, @"(?<!\n)\s*(\d+\.)\s+", "\r\n$1 ");
            return formatted.TrimStart('\r', '\n');
        }

        // Case 2: Spoken ordinal lists ("first ... second ... third ...") when at least first + second exist
        if (TryFormatOrdinalList(input, OrdinalWords, out string ordinalFormatted) ||
            TryFormatOrdinalList(input, OrdinalLyWords, out ordinalFormatted))
        {
            return ordinalFormatted;
        }

        return input;
    }

    private static bool TryFormatOrdinalList(string input, string[] markers, out string formatted)
    {
        formatted = input;
        var matches = new List<(int Index, int Length, int Number)>();

        for (int i = 0; i < markers.Length; i++)
        {
            var m = Regex.Match(input, $@"(?:^|(?<=[\s,;:\.]))\b{markers[i]}\b[,\s:]*", RegexOptions.IgnoreCase);
            if (!m.Success)
            {
                break;
            }

            if (matches.Count > 0 && m.Index <= matches[^1].Index)
            {
                break;
            }

            matches.Add((m.Index, m.Length, i + 1));
        }

        if (matches.Count < 2)
        {
            return false;
        }

        var sb = new StringBuilder();
        string intro = input[..matches[0].Index].TrimEnd(' ', ',', '.', ':');
        if (!string.IsNullOrEmpty(intro))
        {
            sb.Append(CapitalizeFirstLetter(intro)).Append(':');
        }

        for (int i = 0; i < matches.Count; i++)
        {
            int contentStart = matches[i].Index + matches[i].Length;
            int contentEnd = i + 1 < matches.Count ? matches[i + 1].Index : input.Length;
            string itemText = input[contentStart..contentEnd].Trim(' ', ',', ';');
            if (string.IsNullOrEmpty(itemText))
            {
                continue;
            }

            if (sb.Length > 0)
            {
                sb.AppendLine();
            }

            sb.Append(matches[i].Number).Append(". ").Append(CapitalizeFirstLetter(itemText));
        }

        formatted = sb.ToString();
        return true;
    }

    public static string ApplyGrammarAndCapitalization(string input, ActiveWindowContext context)
    {
        string text = MissingSpaceAfterPunctRegex().Replace(input, "$1 ");
        text = SpaceBeforePunctuationRegex().Replace(text, "$1");

        // Word-level pronoun & contraction fixes (skip code/URL/email tokens).
        // Coding context is skipped entirely: identifiers like a lone `i` in a loop
        // must not be rewritten to `I`.
        bool applyWordFixes = context.Category != AppCategory.Coding;
        var lines = text.Split(["\r\n", "\n"], StringSplitOptions.None);
        for (int li = 0; li < lines.Length; li++)
        {
            if (!applyWordFixes)
            {
                continue;
            }

            string[] tokens = lines[li].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int ti = 0; ti < tokens.Length; ti++)
            {
                string tok = tokens[ti];
                if (tok.Contains('_') || tok.Contains('/') || tok.Contains("::") || tok.Contains('@'))
                {
                    continue;
                }

                string leading = string.Empty;
                string trailing = string.Empty;
                int start = 0;
                int end = tok.Length - 1;
                while (start <= end && char.IsPunctuation(tok[start]) && tok[start] != '\'') start++;
                while (end >= start && char.IsPunctuation(tok[end]) && tok[end] != '\'') end--;

                if (start > end) continue;
                leading = tok[..start];
                string core = tok[start..(end + 1)];
                trailing = tok[(end + 1)..];

                if (!core.Skip(1).Any(char.IsUpper) && ContractionFixes.TryGetValue(core, out string? fixedWord))
                {
                    tokens[ti] = leading + fixedWord + trailing;
                }
            }

            lines[li] = string.Join(' ', tokens);
        }

        text = string.Join("\r\n", lines);

        // Capitalize first letter of text and after sentence terminators / line breaks
        var chars = text.ToCharArray();
        bool capitalizeNext = true;
        for (int i = 0; i < chars.Length; i++)
        {
            char c = chars[i];
            if (capitalizeNext && char.IsLetter(c))
            {
                // Avoid mangling lowercase URLs or emails like alex@example.com
                int scan = i;
                while (scan < chars.Length && !char.IsWhiteSpace(chars[scan])) scan++;
                string firstTok = new(chars, i, Math.Min(scan - i, 64));
                if (!firstTok.Contains('@') && !firstTok.Contains("://", StringComparison.Ordinal))
                {
                    chars[i] = char.ToUpper(c);
                }

                capitalizeNext = false;
            }
            else if (c == '\n' || (c is '.' or '!' or '?' && (i + 1 >= chars.Length || char.IsWhiteSpace(chars[i + 1]))))
            {
                capitalizeNext = true;
            }
            else if (!char.IsWhiteSpace(c) && c is not '"' and not '\'' and not '(')
            {
                capitalizeNext = false;
            }
        }

        text = new string(chars).Trim();

        // Add terminal period on multi-word declarative sentences outside Chat/Coding
        if (context.Category is not AppCategory.Chat and not AppCategory.Coding &&
            !text.Contains('\n') &&
            TextPostProcessor.CountWords(text) >= 2 &&
            text.Length > 0 &&
            text[^1] is not ('.' or '!' or '?' or ':' or ';'))
        {
            text += ".";
        }

        return text;
    }

    private static string ApplyAppAwareStyle(string input, ActiveWindowContext context)
    {
        if (context.Category == AppCategory.Email)
        {
            string formatted = EmailSignoffRegex().Replace(input, m =>
                $"\r\n\r\n{CapitalizeFirstLetter(m.Groups[1].Value.ToLowerInvariant())},\r\n{CapitalizeFirstLetter(m.Groups[2].Value)}");
            return formatted.Trim();
        }

        return input;
    }

    private static string CleanWhitespacePreservingNewlines(string text)
    {
        var lines = text.Split(["\r\n", "\n"], StringSplitOptions.None);
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = MultiSpaceRegex().Replace(lines[i], " ").Trim();
        }

        return string.Join("\r\n", lines).Trim();
    }

    private static string CapitalizeFirstLetter(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return text;
        }

        return char.IsLower(text[0]) ? char.ToUpper(text[0]) + text[1..] : text;
    }
}
