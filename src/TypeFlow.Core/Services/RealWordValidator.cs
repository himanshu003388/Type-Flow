using System.Text.RegularExpressions;
using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

internal static partial class RealWordValidator
{
    internal readonly record struct TranscriptWordReport(
        int TotalProseWords,
        int ValidEnglishWords,
        int ValidHindiWords,
        int RepairableWords,
        int UnrecognizedWords,
        int ProperNounCandidates,
        int HinglishCueCount,
        bool HasDevanagari,
        int DevanagariNativeHindiWords,
        int DevanagariEnglishLoanwords,
        int DevanagariUnattestedWords)
    {
        public int ValidWords => ValidEnglishWords + ValidHindiWords + ProperNounCandidates;
        public int NonRealWords => RepairableWords + UnrecognizedWords;
        public double ValidWordRatio => TotalProseWords == 0 ? 1.0 : (double)ValidWords / TotalProseWords;
        public bool HasForeignOrGibberish =>
            TotalProseWords > 0 &&
            (HasGibberish || ValidWordRatio < 0.65);
        public bool HasGibberish =>
            TotalProseWords > 0 &&
            UnrecognizedWords > 0 &&
            (UnrecognizedWords >= 2 ||
             (TotalProseWords <= 3 && UnrecognizedWords == TotalProseWords) ||
             ValidWordRatio < 0.65);
    }

    // Unambiguous Roman Hindi speech markers (excluding English homographs such as
    // "main", "mere", "hum", "matlab", "agar", "bolo", "wale", "tum", "par", "do", "to", "se", "hi").
    [GeneratedRegex(
        @"\b(?:kya|aap|mera|meri|hai|hain|hoon|nahi|nahin|haan|accha|achha|theek|yaar|bhai|" +
        @"aaj|abhi|subah|shaam|raat|kal|karo|karna|karte|karta|karti|karenge|karunga|" +
        @"bhej|bhejo|bhejna|batao|batana|samjho|samjha|samajh|dekho|dekhna|suno|chalo|" +
        @"rahe|rhe|raha|rha|rahi|rhi|mujhe|tumhe|kaun|kaise|kahan|kyun|kyunki|" +
        @"chhodo|rehne|baje|lekin|magar|isliye|phir|kuch|kuchh|bahut|bohot|thoda|" +
        @"zyada|jyada|bilkul|shayad|zaroor|pehle|ghar|kaam|baat|milte|milna|milenge|" +
        @"hoga|hogi|honge|gaya|gayi|gaye|aaya|aayi|aaye|jaana|aana|waise|itna|kitna|" +
        @"sabhi|apna|apni|apne|uska|uski|uske|iska|iski|iske|unka|unki|unke|aapka|aapki|aapke|hamara|hamari|hamare|waqt|cheez)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled)]
    private static partial Regex HinglishCueRegex();

    [GeneratedRegex(@"(?<!\S)(?<open>[""'“‘(\[]*)(?<word>[A-Za-z]+(?:['’][A-Za-z]+)?)(?<close>[\])""'”’.,!?;:]*)(?!\S)", RegexOptions.Compiled)]
    private static partial Regex ProseWordRegex();

    [GeneratedRegex(@"\b(?:\d{1,2}(?::\d{2})?|ek|do|teen|chaar|paanch|chhe|saat|aath|nau|das|gyaarah|baarah)[ \t]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled)]
    private static partial Regex SpokenHourRegex();

    [GeneratedRegex(@"^[ \t]+(?:pa|paa|rahe|rhe|rahi|rhi|raha|rha|lo|le)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled)]
    private static partial Regex SunComplementRegex();

    [GeneratedRegex(@"\b(?:kya|kyun|kaise|mujhe|tumhe|tum|yeh|hai|hain|hoon|raha|rahi|rahe|sakta|sakti|sakte|karna|karo|kal|nahi|baje|bhej|ho)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled)]
    private static partial Regex HindiContextCueRegex();

    private static readonly HashSet<string> ContractionTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "im", "ive", "dont", "cant", "wont", "didnt", "doesnt", "isnt", "arent",
        "wasnt", "werent", "havent", "hasnt", "hadnt", "wouldnt", "couldnt",
        "shouldnt", "youre", "theyre", "thats", "whats", "heres", "theres"
    };

    private static readonly Regex PrecedingHindiVerbForH = new(
        @"\b(?:karna|krna|kya|raha|rha|rahi|rhi|rahe|rhe|theek|thik|accha|achha|nahi|nhi|hota|hoti|hote|sakta|sakti|sakte|lagta|chalta|bolta|mila|milta|padta|aata|jaata)[ \t]+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Dictionary<string, string> EnglishSpellings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["recieve"] = "receive", ["recieved"] = "received", ["recieving"] = "receiving", ["receieve"] = "receive",
        ["definately"] = "definitely", ["definitly"] = "definitely", ["definetly"] = "definitely",
        ["seperate"] = "separate", ["seperately"] = "separately",
        ["tommorow"] = "tomorrow", ["tomorow"] = "tomorrow", ["langauge"] = "language",
        ["sentance"] = "sentence", ["mesage"] = "message", ["meesage"] = "message",
        ["meetng"] = "meeting", ["confrim"] = "confirm", ["attatchment"] = "attachment",
        ["becuase"] = "because", ["beacuse"] = "because", ["thier"] = "their", ["untill"] = "until",
        ["occured"] = "occurred", ["accomodate"] = "accommodate", ["neccessary"] = "necessary",
        ["beleive"] = "believe", ["freind"] = "friend", ["reccomend"] = "recommend",
        ["enviroment"] = "environment", ["goverment"] = "government", ["independant"] = "independent",
        ["managment"] = "management", ["sucessful"] = "successful", ["truely"] = "truly",
        ["wierd"] = "weird", ["writting"] = "writing", ["buisness"] = "business",
        ["calender"] = "calendar", ["existance"] = "existence", ["immedietly"] = "immediately",
        ["immediatly"] = "immediately", ["knowlege"] = "knowledge", ["persue"] = "pursue",
        ["priviledge"] = "privilege", ["publically"] = "publicly", ["refrence"] = "reference",
        ["similiar"] = "similar", ["technolgy"] = "technology", ["usefull"] = "useful",
        ["sumtimes"] = "sometimes", ["evrything"] = "everything", ["anythng"] = "anything",
        ["smething"] = "something", ["someting"] = "something", ["diffrent"] = "different",
        ["actully"] = "actually", ["probbly"] = "probably", ["basicly"] = "basically",
        ["generly"] = "generally", ["usally"] = "usually", ["specally"] = "specially",
        ["intresting"] = "interesting", ["completly"] = "completely", ["absolutly"] = "absolutely",
        ["litrally"] = "literally", ["exacly"] = "exactly", ["normly"] = "normally",
        ["propely"] = "properly", ["proparli"] = "properly", ["proprali"] = "properly",
        ["proparly"] = "properly", ["ditekshan"] = "detection", ["elgoridam"] = "algorithm",
        ["solyooshan"] = "solution", ["fankshan"] = "function", ["raindam"] = "random",
        ["importent"] = "important", ["ekchuali"] = "actually", ["rimoov"] = "remove",
        ["wurd"] = "word", ["deteks"] = "detects", ["helo"] = "hello", ["thnks"] = "thanks"
    };

    private static readonly Dictionary<string, string> HinglishDirectFixes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["nhi"] = "nahi", ["kch"] = "kuch", ["bhot"] = "bahut",
        ["bhaut"] = "bahut", ["boht"] = "bahut", ["kase"] = "kaise", ["kaisay"] = "kaise",
        ["kese"] = "kaise", ["kyuki"] = "kyunki", ["isiliye"] = "isliye", ["acha"] = "accha",
        ["achha"] = "accha", ["thik"] = "theek", ["theekh"] = "theek", ["gya"] = "gaya",
        ["gyi"] = "gayi", ["gye"] = "gaye", ["pahale"] = "pehle", ["bataana"] = "batana",
        ["jaroor"] = "zaroor", ["kyaa"] = "kya", ["bhaai"] = "bhai",
        ["acchha"] = "accha", ["smjh"] = "samajh", ["btao"] = "batao", ["btana"] = "batana"
    };

    private static readonly Dictionary<string, string> ContextualHinglishFixes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["rhe"] = "rahe", ["rha"] = "raha", ["rhi"] = "rahi", ["krna"] = "karna",
        ["krte"] = "karte", ["kr"] = "kar", ["zun"] = "sun", ["krta"] = "karta",
        ["krti"] = "karti", ["kro"] = "karo", ["krenge"] = "karenge", ["fir"] = "phir"
    };

    internal static bool ContainsHinglishCue(string? text) =>
        !string.IsNullOrWhiteSpace(text) && HinglishCueRegex().IsMatch(text);

    internal static int CountHinglishCues(string? text) =>
        string.IsNullOrWhiteSpace(text) ? 0 : HinglishCueRegex().Count(text);

    internal static bool HasNearbyHindiCue(string text, int start, int end)
    {
        int left = Math.Max(0, start - 60);
        var before = text.AsSpan(left, start - left);
        var after = text.AsSpan(end, Math.Min(60, text.Length - end));
        before = before[(before.LastIndexOfAny(".!?\r\n") + 1)..];
        int boundary = after.IndexOfAny(".!?\r\n");
        if (boundary >= 0) after = after[..boundary];
        return HindiContextCueRegex().IsMatch(before) || HindiContextCueRegex().IsMatch(after);
    }

    internal static TranscriptWordReport AnalyzeTranscript(
        string? text,
        string? language,
        IReadOnlyList<DictionaryEntry> dictionary)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return default;
        }

        bool hasDeva = HinglishTransliterator.ContainsDevanagari(text);
        var devaAnalysis = hasDeva ? HinglishTransliterator.AnalyzeDevanagari(text) : default;
        bool supportsHinglish = AppSettings.SupportsHinglishOutput(language);
        string romanized = hasDeva && supportsHinglish
            ? HinglishTransliterator.ToRomanHinglish(text)
            : text;

        var protectedWords = BuildProtectedWords(dictionary);
        var matches = ProseWordRegex().Matches(romanized);
        var wordsToCheckEnglish = new List<string>();

        foreach (Match m in matches)
        {
            string val = m.Groups["word"].Value;
            if (ShouldSkipWord(val, protectedWords)) continue;
            wordsToCheckEnglish.Add(val);
            if (val.Contains('\'') || val.Contains('’'))
            {
                int apos = val.IndexOfAny(['\'', '’']);
                if (apos > 0) wordsToCheckEnglish.Add(val[..apos]);
            }
        }

        var invalidEnglish = WindowsEnglishSpelling.FindInvalidEnglishWords(wordsToCheckEnglish);

        int total = 0, validEn = 0, validHi = 0, repairable = 0, unrecognized = 0, proper = 0;

        foreach (Match m in matches)
        {
            string val = m.Groups["word"].Value;
            if (ShouldSkipWord(val, protectedWords)) continue;
            if (ContractionTokens.Contains(val))
            {
                total++;
                repairable++;
                continue;
            }
            if (val.Length == 1 && !val.Equals("I", StringComparison.OrdinalIgnoreCase) && !val.Equals("a", StringComparison.OrdinalIgnoreCase))
            {
                if (supportsHinglish && val.Equals("h", StringComparison.OrdinalIgnoreCase) &&
                    HasNearbyHindiCue(romanized, m.Index, m.Index + m.Length))
                {
                    total++;
                    repairable++;
                }
                continue;
            }

            total++;
            bool isValidEn = !invalidEnglish.Contains(val);
            if (!isValidEn && (val.Contains('\'') || val.Contains('’')))
            {
                isValidEn = !invalidEnglish.Contains(val.Replace('’', '\''));
            }

            if (isValidEn)
            {
                validEn++;
                continue;
            }

            if (supportsHinglish && HinglishDirectFixes.ContainsKey(val))
            {
                repairable++;
                continue;
            }

            if (supportsHinglish && HinglishTransliterator.IsKnownRomanWord(val))
            {
                validHi++;
                continue;
            }

            bool isSentenceStart = IsAtSentenceStart(romanized, m.Index);
            if (!isSentenceStart && char.IsUpper(val[0]) && HasReasonablePhonotactics(val))
            {
                proper++;
                continue;
            }

            if (CanRepairWord(val, supportsHinglish))
            {
                repairable++;
                continue;
            }

            unrecognized++;
        }

        if (hasDeva && !supportsHinglish)
        {
            total += devaAnalysis.TotalWords;
            validHi += devaAnalysis.NativeHindiWords;
            unrecognized += devaAnalysis.UnattestedWords;
        }
        else if (hasDeva && supportsHinglish)
        {
            // When Devanagari is unattested gibberish, surface those words as unrecognized even if
            // rule-based transliteration turned them into pseudo-Latin sequences.
            unrecognized = Math.Max(unrecognized, devaAnalysis.UnattestedWords);
        }

        int cues = CountHinglishCues(romanized);
        return new TranscriptWordReport(
            TotalProseWords: total,
            ValidEnglishWords: validEn,
            ValidHindiWords: validHi,
            RepairableWords: repairable,
            UnrecognizedWords: unrecognized,
            ProperNounCandidates: proper,
            HinglishCueCount: cues,
            HasDevanagari: hasDeva,
            DevanagariNativeHindiWords: devaAnalysis.NativeHindiWords,
            DevanagariEnglishLoanwords: devaAnalysis.EnglishLoanwords,
            DevanagariUnattestedWords: devaAnalysis.UnattestedWords);
    }

    internal static string RepairNonRealWords(
        string input,
        bool repairHinglish,
        bool repairEnglish,
        IReadOnlyList<DictionaryEntry> dictionary)
    {
        if (string.IsNullOrWhiteSpace(input)) return input;
        var protectedWords = BuildProtectedWords(dictionary);

        return ProseWordRegex().Replace(input, match =>
        {
            Group wordGroup = match.Groups["word"];
            string value = wordGroup.Value;
            if (ShouldSkipWord(value, protectedWords) || ContractionTokens.Contains(value)) return match.Value;

            if (repairHinglish && value.Equals("h", StringComparison.OrdinalIgnoreCase) &&
                PrecedingHindiVerbForH.IsMatch(input.AsSpan(0, wordGroup.Index)))
            {
                return match.Groups["open"].Value + "hai" + match.Groups["close"].Value;
            }

            if (repairHinglish &&
                (value.Equals("bajay", StringComparison.OrdinalIgnoreCase) || value.Equals("bajey", StringComparison.OrdinalIgnoreCase)) &&
                SpokenHourRegex().IsMatch(input.AsSpan(0, wordGroup.Index)))
            {
                return match.Groups["open"].Value + "baje" + match.Groups["close"].Value;
            }

            string? replacement = null;
            if (repairEnglish)
            {
                EnglishSpellings.TryGetValue(value, out replacement);
            }

            if (replacement is null && repairHinglish)
            {
                if (ContextualHinglishFixes.TryGetValue(value, out string? ctxFix))
                {
                    int end = wordGroup.Index + wordGroup.Length;
                    if (HasNearbyHindiCue(input, wordGroup.Index, end))
                    {
                        bool allow = true;
                        if (value.Equals("zun", StringComparison.OrdinalIgnoreCase) && !SunComplementRegex().IsMatch(input.AsSpan(end)))
                        {
                            allow = false;
                        }
                        if (value.Equals("kr", StringComparison.OrdinalIgnoreCase))
                        {
                            var prefix = input.AsSpan(0, wordGroup.Index).TrimEnd();
                            if (!prefix.IsEmpty && char.IsDigit(prefix[^1])) allow = false;
                        }
                        if (value.Equals("fir", StringComparison.OrdinalIgnoreCase) && WindowsEnglishSpelling.IsEnglishWordValid(value))
                        {
                            // "fir" is an English tree; only rewrite in clear Hindi sentences without English tree context.
                            allow = CountHinglishCues(input) >= 2;
                        }
                        if (allow) replacement = ctxFix;
                    }
                }
                else if (HinglishDirectFixes.TryGetValue(value, out string? directHindiFix))
                {
                    // Guard against mid-sentence proper names like "Acha" or "Thik".
                    if (HasNearbyHindiCue(input, wordGroup.Index, wordGroup.Index + wordGroup.Length) ||
                        !char.IsUpper(value[0]) || IsAtSentenceStart(input, match.Index))
                    {
                        replacement = directHindiFix;
                    }
                }
            }

            // Live real-word fallback for unseen misspelled or phonetically garbled words.
            if (replacement is null && repairEnglish && value.Length >= 3)
            {
                bool alreadyKnown = WindowsEnglishSpelling.IsEnglishWordValid(value) ||
                                    (repairHinglish && HinglishTransliterator.IsKnownRomanWord(value));
                if (!alreadyKnown)
                {
                    bool isMidSentenceProperNoun = char.IsUpper(value[0]) && !IsAtSentenceStart(input, match.Index);
                    bool shortInsideHindiSentence = repairHinglish && value.Length < 5 &&
                        HasNearbyHindiCue(input, wordGroup.Index, wordGroup.Index + wordGroup.Length);
                    if (!isMidSentenceProperNoun && !shortInsideHindiSentence)
                    {
                        replacement = WindowsEnglishSpelling.TrySuggestEnglishCorrection(value);
                        if (replacement is null && repairHinglish)
                        {
                            replacement = WindowsEnglishSpelling.TryResolvePhoneticEnglishFromRoman(value);
                        }
                    }
                }
            }

            if (replacement is null) return match.Value;

            if (char.IsUpper(value[0]))
            {
                if (!IsAtSentenceStart(input, match.Index)) return match.Value;
                replacement = char.ToUpper(replacement[0]) + replacement[1..];
            }

            return match.Groups["open"].Value + replacement + match.Groups["close"].Value;
        });
    }

    internal static bool ArePhoneticallyRelated(string rawWord, string cleanedWord)
    {
        if (string.Equals(rawWord, cleanedWord, StringComparison.OrdinalIgnoreCase)) return true;
        if (rawWord.Length == 0 || cleanedWord.Length == 0) return false;

        string r = rawWord.ToLowerInvariant();
        string c = cleanedWord.ToLowerInvariant();
        if (WindowsEnglishSpelling.ComputePhoneticSkeleton(r) == WindowsEnglishSpelling.ComputePhoneticSkeleton(c))
        {
            return true;
        }

        if (r.Length >= 4 && c.Length >= 4 &&
            (r[0] == c[0] || (IsVowel(r[0]) && IsVowel(c[0]))) &&
            WindowsEnglishSpelling.DamerauLevenshtein(r, c) <= 2)
        {
            return true;
        }

        return false;
    }

    private static bool CanRepairWord(string word, bool supportsHinglish)
    {
        if (EnglishSpellings.ContainsKey(word)) return true;
        if (supportsHinglish && (HinglishDirectFixes.ContainsKey(word) || ContextualHinglishFixes.ContainsKey(word))) return true;
        if (word.Length >= 3 && WindowsEnglishSpelling.TrySuggestEnglishCorrection(word) is not null) return true;
        if (supportsHinglish && word.Length >= 4 && WindowsEnglishSpelling.TryResolvePhoneticEnglishFromRoman(word) is not null) return true;
        return false;
    }

    private static HashSet<string> BuildProtectedWords(IReadOnlyList<DictionaryEntry> dictionary) =>
        dictionary.Where(entry => entry.Enabled)
            .SelectMany(entry => ((entry.Trigger ?? "") + " " + (entry.Replacement ?? ""))
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Select(t => t.Trim(' ', '.', ',', '!', '?', ';', ':', '"', '\''))
            .Where(t => t.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool ShouldSkipWord(string value, HashSet<string> protectedWords)
    {
        if (string.IsNullOrEmpty(value)) return true;
        if (protectedWords.Contains(value)) return true;
        // Skip acronyms (UI, API, MATLAB) and camelCase identifiers (myVar, TypeFlow).
        if (value.Skip(1).Any(char.IsUpper)) return true;
        return false;
    }

    private static bool IsAtSentenceStart(string text, int index)
    {
        var prefix = text.AsSpan(0, index).TrimEnd();
        return prefix.IsEmpty || prefix[^1] is '.' or '!' or '?' or '\n';
    }

    private static bool HasReasonablePhonotactics(string word)
    {
        int consonantRun = 0;
        foreach (char c in word.ToLowerInvariant())
        {
            if (IsVowel(c) || c == 'y')
            {
                consonantRun = 0;
            }
            else if (++consonantRun >= 5)
            {
                return false;
            }
        }
        return true;
    }

    private static bool IsVowel(char c) => c is 'a' or 'e' or 'i' or 'o' or 'u';
}
