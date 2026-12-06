using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;

namespace TypeFlow.Core.Services;

internal static partial class WindowsEnglishSpelling
{
    private const int CorrectiveActionGetSuggestions = 1;
    private const int CorrectiveActionReplace = 2;

    private static readonly Guid SpellCheckerFactoryClsid = new("7AB36653-1796-484B-BDFA-E74F1DB7C1DC");
    private static readonly string[] EnglishDialects = ["en-IN", "en-US", "en-GB"];

    private static readonly ConcurrentDictionary<string, bool> EnglishWordCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, bool> HindiWordCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, string?> EnglishCorrectionCache = new(StringComparer.OrdinalIgnoreCase);

    // Modern technical, product, and conversational English terms frequently spoken
    // in dictation that older OS lexicons may omit.
    private static readonly HashSet<string> ModernEnglishWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "api", "apis", "app", "apps", "async", "await", "autodetect", "backend", "bitbucket",
        "boolean", "bro", "browser", "browsers", "bug", "bugs", "cached", "caching", "camelcase",
        "chatgpt", "checkbox", "checkboxes", "cli", "cloud", "codebase", "config", "configs",
        "container", "containers", "cpu", "ctrl", "cybersecurity", "dashboard", "dashboards",
        "database", "databases", "debug", "debugged", "debugging", "deploy", "deployed", "deploying",
        "deployment", "devops", "dictate", "dictating", "dictation", "docker", "dropdown", "dropdowns",
        "ebook", "email", "emails", "emoji", "emojis", "endpoint", "endpoints", "enum", "enums",
        "ethernet", "facebook", "filename", "filenames", "frontend", "fullstack", "gemini", "github",
        "gitlab", "gmail", "gonna", "gotta", "groq", "grpc", "gui", "hackathon", "hinglish",
        "hostname", "hotkey", "hotkeys", "http", "https", "ide", "inbox", "instagram", "internet",
        "ios", "javascript", "jira", "json", "jwt", "kinda", "kotlin", "kubernetes", "laptop",
        "laptops", "linux", "llm", "llms", "localhost", "login", "logout", "macos", "markdown",
        "matlab", "metadata", "mic", "mics", "microservice", "microservices", "middleware", "mlops", "multiplayer",
        "navbar", "newline", "nope", "numpy", "oauth", "offline", "ok", "okay", "ollama", "onboarding",
        "online", "openai", "opensource", "os", "outlook", "pandas", "payload", "pdf", "plugin", "plugins",
        "podcast", "popup", "popups", "powershell", "prewarm", "python", "pytorch", "recheck", "refactor", "refactored",
        "refactoring", "regex", "repo", "repos", "resync", "runtime", "saas", "screenshot",
        "screenshots", "sdk", "sdks", "serverless", "setup", "sidebar", "signup", "slack", "sms",
        "snippet", "snippets", "sorta", "sql", "ssh", "startup", "status", "stt", "subagent",
        "subagents", "sudo", "sync", "synced", "syncing", "textbox", "textboxes", "tiktok", "timeout",
        "timeouts", "todo", "todos", "tokenizer", "toml", "tooltip", "tooltips", "transcribe",
        "transcribed", "transcriber", "transcribing", "transcript", "transcripts", "tts", "typeflow",
        "typescript", "ui", "uk", "unicode", "uninstalled", "unlock", "unmute", "url", "urls",
        "us", "usb", "username", "usernames", "ux", "validator", "validators", "vercel", "viewport",
        "voicemail", "vscode", "wanna", "wav", "webapp", "webhook", "webhooks", "webpage", "website",
        "websites", "whatsapp", "whisper", "wifi", "windows", "workflow", "workflows", "workspace",
        "workspaces", "xml", "yaml", "yay", "yeah", "yep", "youtube", "zoom"
    };

    // The Windows SDK spellcheck.h interfaces are IUnknown-based. Methods must
    // retain their exact native vtable order.
    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellCheckerFactory
    {
        IEnumString GetSupportedLanguages();
        [return: MarshalAs(UnmanagedType.Bool)]
        bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string language);
        ISpellChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string language);
    }

    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellChecker
    {
        [return: MarshalAs(UnmanagedType.LPWStr)]
        string GetLanguageTag();
        IEnumSpellingError Check([MarshalAs(UnmanagedType.LPWStr)] string text);
        IEnumString Suggest([MarshalAs(UnmanagedType.LPWStr)] string word);
    }

    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumSpellingError
    {
        [PreserveSig]
        int Next(out ISpellingError? error);
    }

    [ComImport, Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellingError
    {
        uint GetStartIndex();
        uint GetLength();
        int GetCorrectiveAction();
        [return: MarshalAs(UnmanagedType.LPWStr)]
        string? GetReplacement();
    }

    internal static bool ContainsMisspelling(string words)
    {
        if (string.IsNullOrWhiteSpace(words)) return false;
        foreach (string token in words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!IsEnglishWordValid(token))
            {
                return true;
            }
        }
        return false;
    }

    internal static bool IsEnglishWordValid(string? word)
    {
        if (string.IsNullOrWhiteSpace(word)) return false;
        string trimmed = word.Trim();
        if (ModernEnglishWords.Contains(trimmed)) return true;
        if (EnglishWordCache.TryGetValue(trimmed, out bool cached)) return cached;

        bool valid = CheckWordAcrossEnglishCheckers(trimmed);
        CacheIfBounded(EnglishWordCache, trimmed, valid);
        return valid;
    }

    internal static HashSet<string> FindInvalidEnglishWords(IEnumerable<string> words)
    {
        var invalid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var toCheck = new List<string>();
        foreach (string raw in words)
        {
            string word = raw.Trim();
            if (word.Length == 0 || ModernEnglishWords.Contains(word)) continue;
            if (EnglishWordCache.TryGetValue(word, out bool cached))
            {
                if (!cached) invalid.Add(word);
                continue;
            }
            toCheck.Add(word);
        }

        if (toCheck.Count == 0) return invalid;

        using var session = SpellCheckerSession.OpenEnglish();
        if (session.Count == 0) return invalid;

        foreach (string word in toCheck.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            bool valid = session.IsValidInAny(word);
            CacheIfBounded(EnglishWordCache, word, valid);
            if (!valid) invalid.Add(word);
        }

        return invalid;
    }

    internal static bool TryCheckHindiWord(string devanagariWord, out bool isValid)
    {
        isValid = false;
        if (string.IsNullOrWhiteSpace(devanagariWord)) return false;
        if (HindiWordCache.TryGetValue(devanagariWord, out bool cached))
        {
            isValid = cached;
            return true;
        }

        using var session = SpellCheckerSession.OpenLanguage("hi-IN");
        if (session.Count == 0) return false;

        isValid = session.IsValidInAny(devanagariWord);
        if (HindiWordCache.Count < 8192)
        {
            HindiWordCache[devanagariWord] = isValid;
        }
        return true;
    }

    /// <summary>
    /// Attempts to repair a misspelled or phonetically garbled English word using Windows
    /// SpellChecker replacement/suggestions verified by phonetic skeleton and edit distance.
    /// Returns null if the word is already valid or has no high-confidence English match.
    /// </summary>
    internal static string? TrySuggestEnglishCorrection(string word)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Length < 3 || IsEnglishWordValid(word))
        {
            return null;
        }

        if (EnglishCorrectionCache.TryGetValue(word, out string? cached))
        {
            return cached;
        }

        string? result = null;
        using (var session = SpellCheckerSession.OpenEnglish())
        {
            if (session.Count > 0)
            {
                result = ResolveFromSession(session, word, strictPhonetic: false);
            }
        }

        if (EnglishCorrectionCache.Count < 8192)
        {
            EnglishCorrectionCache[word] = result;
        }
        return result;
    }

    /// <summary>
    /// Resolves a naive Roman transliteration of a Devanagari English loanword
    /// (e.g., "ditekshan", "proparli", "solyooshan") to its standard English spelling.
    /// </summary>
    internal static string? TryResolvePhoneticEnglishFromRoman(string romanWord)
    {
        if (string.IsNullOrWhiteSpace(romanWord) || romanWord.Length < 3) return null;
        string lower = romanWord.ToLowerInvariant();
        string cacheKey = "phon:" + lower;
        if (EnglishCorrectionCache.TryGetValue(cacheKey, out string? cached))
        {
            return cached;
        }

        string? resolved = ResolvePhoneticEnglishCore(lower);
        if (EnglishCorrectionCache.Count < 8192)
        {
            EnglishCorrectionCache[cacheKey] = resolved;
        }
        return resolved;
    }

    private static string? ResolvePhoneticEnglishCore(string roman)
    {
        string targetSkeleton = ComputePhoneticSkeleton(roman);
        if (targetSkeleton.Length < 2) return null;

        var expanded = ExpandIndicEnglishForms(roman);
        using var session = SpellCheckerSession.OpenEnglish();
        if (session.Count == 0)
        {
            return expanded.FirstOrDefault(ModernEnglishWords.Contains);
        }

        // Prefer direct orthographic hits whose phonetic skeleton and ending vowel match.
        var directMatches = new List<string>();
        foreach (string form in expanded)
        {
            if (form.Length < 3) continue;
            if ((ModernEnglishWords.Contains(form) || session.IsValidInAny(form)) &&
                ComputePhoneticSkeleton(form) == targetSkeleton &&
                EndsCompatibly(roman, form))
            {
                directMatches.Add(form);
            }
        }

        if (directMatches.Count > 0)
        {
            return directMatches
                .OrderByDescending(c => ScoreEnglishMatch(roman, c))
                .First();
        }

        // Fall back to spellchecker suggestions on top orthographic rewrites, strictly
        // requiring matching phonetic skeleton and compatible ending.
        var suggestions = new List<string>();
        foreach (string form in expanded.Take(12))
        {
            foreach (string candidate in session.GetSuggestions(form))
            {
                if (candidate.Length < 3 || candidate.Contains(' ') || candidate.Contains('-')) continue;
                if (ComputePhoneticSkeleton(candidate) == targetSkeleton && EndsCompatibly(roman, candidate))
                {
                    suggestions.Add(candidate);
                }
            }
        }

        if (suggestions.Count == 0) return null;

        return suggestions
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(c => ScoreEnglishMatch(roman, c))
            .First();
    }

    private static string? ResolveFromSession(SpellCheckerSession session, string word, bool strictPhonetic)
    {
        string lower = word.ToLowerInvariant();
        string targetSkeleton = ComputePhoneticSkeleton(lower);

        // First check if Windows SpellChecker already offers an unambiguous auto-replacement.
        string? directReplace = session.GetDirectReplacement(word);
        if (!string.IsNullOrWhiteSpace(directReplace) &&
            !directReplace.Contains(' ') &&
            DamerauLevenshtein(lower, directReplace.ToLowerInvariant()) <= 2)
        {
            return directReplace;
        }

        var candidates = new List<string>();
        foreach (string suggestion in session.GetSuggestions(word))
        {
            if (suggestion.Length < 2 || suggestion.Contains(' ') || suggestion.Contains('-')) continue;
            if (char.IsLower(word[0]) && char.IsUpper(suggestion[0])) continue;
            string sLower = suggestion.ToLowerInvariant();
            if (sLower == lower) continue;

            int dist = DamerauLevenshtein(lower, sLower);
            bool sameSkel = ComputePhoneticSkeleton(sLower) == targetSkeleton;
            bool closeEnough = sameSkel && dist <= (strictPhonetic ? 3 : 2);
            if (!closeEnough) continue;
            if (!EndsCompatibly(lower, sLower)) continue;

            candidates.Add(suggestion);
        }

        if (candidates.Count == 0) return null;

        // Require a clear phonetic-skeleton match so we never turn an unfamiliar
        // name, product, or Hindi word into an unrelated guess like "matlab" -> "mahlab".
        var ranked = candidates
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(c => ScoreEnglishMatch(lower, c))
            .ToList();

        return ranked[0];
    }

    private static List<string> ExpandIndicEnglishForms(string roman)
    {
        var steps = new Func<string, IEnumerable<string>>[]
        {
            s => [s, Regex.Replace(s, @"kv|kw", "qu")],
            s =>
            [
                s,
                Regex.Replace(s, @"ksh[aeou]?n$", "ction"),
                Regex.Replace(s, @"yoo+sh[aeou]?n$", "ution"),
                Regex.Replace(s, @"sh[aeou]?n$", "tion"),
                Regex.Replace(s, @"sh[aeou]?n$", "sion"),
                Regex.Replace(s, @"(s)t?chan$", "$1tion"),
                Regex.Replace(s, @"tchan$", "tion"),
                Regex.Replace(s, @"ch[au]+l", "ctual"),
                Regex.Replace(s, @"ens$", "ence"),
                Regex.Replace(s, @"ens$", "ance"),
                Regex.Replace(s, @"ans$", "ance"),
                Regex.Replace(s, @"ab[ae]l$", "able"),
                Regex.Replace(s, @"ib[ae]l$", "ible"),
                Regex.Replace(s, @"ment$", "ment")
            ],
            s => [s, Regex.Replace(s, @"li$", "ly"), Regex.Replace(s, @"ti$", "ty"), Regex.Replace(s, @"ri$", "ry")],
            s =>
            [
                s,
                Regex.Replace(s, @"^ri", "re"),
                Regex.Replace(s, @"^di", "de"),
                Regex.Replace(s, @"^bi", "be"),
                Regex.Replace(s, @"^par", "per"),
                Regex.Replace(s, @"^eks", "ex"),
                Regex.Replace(s, @"^ek", "ac"),
                Regex.Replace(s, @"^ek", "ex"),
                Regex.Replace(s, @"^el", "al"),
                Regex.Replace(s, @"^ol", "al"),
                Regex.Replace(s, @"^kon", "con"),
                Regex.Replace(s, @"^kom", "com"),
                Regex.Replace(s, @"^ka", "co")
            ],
            s =>
            [
                s,
                Regex.Replace(s, @"ph", "f"),
                Regex.Replace(s, @"oo([bcdfghjklmnpqrstvwxyz])$", "o$1e"),
                Regex.Replace(s, @"oo", "o"),
                Regex.Replace(s, @"ee", "e"),
                Regex.Replace(s, @"aa", "a"),
                Regex.Replace(s, @"ei", "ai"),
                Regex.Replace(s, @"ai", "i"),
                Regex.Replace(s, @"au", "o"),
                Regex.Replace(s, @"oj$", "ause"),
                Regex.Replace(s, @"k", "c")
            ]
        };

        var current = new LinkedHashSet();
        current.Add(roman);
        foreach (var step in steps)
        {
            var next = new LinkedHashSet();
            foreach (string item in current.Items)
            {
                foreach (string rewritten in step(item))
                {
                    if (next.Count >= 64) break;
                    next.Add(rewritten);
                }
                if (next.Count >= 64) break;
            }
            current = next;
        }
        return current.Items;
    }

    internal static string ComputePhoneticSkeleton(string word)
    {
        if (string.IsNullOrEmpty(word)) return string.Empty;
        string s = word.ToLowerInvariant();
        s = Regex.Replace(s, @"qu|kv|kw", "KW");
        s = Regex.Replace(s, @"ksh[aeou]?n|ction|xion", "KSHN");
        s = Regex.Replace(s, @"yoo+sh[aeou]?n|ution|usion", "USHN");
        s = Regex.Replace(s, @"sh[aeou]?n|tion|sion", "SHN");
        s = Regex.Replace(s, @"ch[au]+l|tual", "CHL");
        s = Regex.Replace(s, @"st?chan|stion", "STN");
        s = Regex.Replace(s, @"ph", "f");
        s = Regex.Replace(s, @"th|dh|t|d", "D");
        s = Regex.Replace(s, @"sh|ch|c(?=[eiy])", "S");
        s = Regex.Replace(s, @"[ckq]+", "K");
        s = Regex.Replace(s, @"[vw]+", "V");
        s = Regex.Replace(s, @"[jgz]+", "J");
        s = Regex.Replace(s, @"([a-zA-Z])\1+", "$1");
        if (s.Length == 0) return string.Empty;

        var sb = new StringBuilder(s.Length);
        char first = s[0];
        sb.Append(first is 'a' or 'e' or 'i' or 'o' or 'u' or 'y' ? 'A' : first);
        for (int i = 1; i < s.Length; i++)
        {
            char c = s[i];
            if (c is 'a' or 'e' or 'i' or 'o' or 'u' or 'y' or 'h') continue;
            if (sb.Length > 0 && sb[^1] == c) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static bool EndsCompatibly(string source, string candidate)
    {
        if (source.Length == 0 || candidate.Length == 0) return true;
        bool srcEndsYLike = source[^1] is 'i' or 'y' || source.EndsWith("ee", StringComparison.Ordinal);
        bool candEndsYLike = candidate[^1] is 'i' or 'y' || candidate.EndsWith("ee", StringComparison.Ordinal) ||
                             candidate.EndsWith("ie", StringComparison.Ordinal) || candidate.EndsWith("ey", StringComparison.Ordinal);
        if (srcEndsYLike && !candEndsYLike && !candidate.EndsWith('e'))
        {
            return false;
        }
        if (!srcEndsYLike && source[^1] is not ('a' or 'e' or 'o' or 'u') && candidate[^1] is 'i' or 'y')
        {
            return false;
        }
        return true;
    }

    private static int ScoreEnglishMatch(string source, string candidate)
    {
        string cLower = candidate.ToLowerInvariant();
        int score = 0;
        if (char.ToLowerInvariant(source[0]) == cLower[0]) score += 20;
        if (ComputePhoneticSkeleton(source) == ComputePhoneticSkeleton(cLower)) score += 40;
        score -= DamerauLevenshtein(source, cLower) * 6;
        score -= Math.Abs(source.Length - cLower.Length) * 3;
        if (ModernEnglishWords.Contains(cLower)) score += 10;
        return score;
    }

    internal static int DamerauLevenshtein(string a, string b)
    {
        int n = a.Length, m = b.Length;
        if (n == 0) return m;
        if (m == 0) return n;

        var d = new int[n + 1, m + 1];
        for (int i = 0; i <= n; i++) d[i, 0] = i;
        for (int j = 0; j <= m; j++) d[0, j] = j;

        for (int i = 1; i <= n; i++)
        {
            for (int j = 1; j <= m; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int val = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    val = Math.Min(val, d[i - 2, j - 2] + cost);
                }
                d[i, j] = val;
            }
        }
        return d[n, m];
    }

    private static bool CheckWordAcrossEnglishCheckers(string word)
    {
        using var session = SpellCheckerSession.OpenEnglish();
        return session.Count == 0 || session.IsValidInAny(word);
    }

    private static void CacheIfBounded(ConcurrentDictionary<string, bool> cache, string key, bool value)
    {
        if (cache.Count < 16384)
        {
            cache[key] = value;
        }
    }

    private sealed class LinkedHashSet
    {
        private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Items { get; } = [];
        public int Count => Items.Count;
        public void Add(string item)
        {
            if (!string.IsNullOrEmpty(item) && _seen.Add(item))
            {
                Items.Add(item);
            }
        }
    }

    private sealed class SpellCheckerSession : IDisposable
    {
        private readonly ISpellCheckerFactory? _factory;
        private readonly List<ISpellChecker> _checkers;

        public int Count => _checkers.Count;

        private SpellCheckerSession(ISpellCheckerFactory? factory, List<ISpellChecker> checkers)
        {
            _factory = factory;
            _checkers = checkers;
        }

        public static SpellCheckerSession OpenEnglish()
        {
            return OpenLanguages(EnglishDialects);
        }

        public static SpellCheckerSession OpenLanguage(string tag)
        {
            return OpenLanguages([tag]);
        }

        private static SpellCheckerSession OpenLanguages(string[] tags)
        {
            ISpellCheckerFactory? factory = null;
            var checkers = new List<ISpellChecker>();
            try
            {
                var type = Type.GetTypeFromCLSID(SpellCheckerFactoryClsid, throwOnError: true)!;
                factory = (ISpellCheckerFactory)Activator.CreateInstance(type)!;
                foreach (string tag in tags)
                {
                    if (factory.IsSupported(tag))
                    {
                        checkers.Add(factory.CreateSpellChecker(tag));
                    }
                }
                if (checkers.Count == 0 && factory is not null)
                {
                    Marshal.ReleaseComObject(factory);
                    factory = null;
                }
                return new SpellCheckerSession(factory, checkers);
            }
            catch (COMException)
            {
                foreach (var c in checkers) Marshal.ReleaseComObject(c);
                if (factory is not null) Marshal.ReleaseComObject(factory);
                return new SpellCheckerSession(null, []);
            }
            catch (Exception ex) when (ex is TypeLoadException or PlatformNotSupportedException)
            {
                foreach (var c in checkers) Marshal.ReleaseComObject(c);
                if (factory is not null) Marshal.ReleaseComObject(factory);
                return new SpellCheckerSession(null, []);
            }
        }

        public bool IsValidInAny(string text)
        {
            if (_checkers.Count == 0) return true;
            foreach (var checker in _checkers)
            {
                IEnumSpellingError? errors = null;
                ISpellingError? err = null;
                try
                {
                    errors = checker.Check(text);
                    if (errors.Next(out err) != 0 || err is null)
                    {
                        return true;
                    }
                }
                catch (COMException)
                {
                }
                finally
                {
                    if (err is not null) Marshal.ReleaseComObject(err);
                    if (errors is not null) Marshal.ReleaseComObject(errors);
                }
            }
            return false;
        }

        public string? GetDirectReplacement(string word)
        {
            foreach (var checker in _checkers)
            {
                IEnumSpellingError? errors = null;
                ISpellingError? err = null;
                try
                {
                    errors = checker.Check(word);
                    if (errors.Next(out err) == 0 && err is not null &&
                        err.GetCorrectiveAction() == CorrectiveActionReplace)
                    {
                        string? repl = err.GetReplacement();
                        if (!string.IsNullOrWhiteSpace(repl)) return repl;
                    }
                }
                catch (COMException)
                {
                }
                finally
                {
                    if (err is not null) Marshal.ReleaseComObject(err);
                    if (errors is not null) Marshal.ReleaseComObject(errors);
                }
            }
            return null;
        }

        public IEnumerable<string> GetSuggestions(string word)
        {
            var results = new List<string>();
            if (_checkers.Count == 0) return results;

            // Use primary English checker (first available) for suggestions to keep latency tiny.
            var checker = _checkers[0];
            IEnumString? suggestions = null;
            try
            {
                suggestions = checker.Suggest(word);
                if (suggestions is null) return results;
                string[] buffer = new string[1];
                while (suggestions.Next(1, buffer, IntPtr.Zero) == 0 && results.Count < 8)
                {
                    if (!string.IsNullOrWhiteSpace(buffer[0]))
                    {
                        results.Add(buffer[0].Trim());
                    }
                }
            }
            catch (COMException)
            {
            }
            finally
            {
                if (suggestions is not null) Marshal.ReleaseComObject(suggestions);
            }
            return results;
        }

        public void Dispose()
        {
            foreach (var checker in _checkers)
            {
                try { Marshal.ReleaseComObject(checker); } catch { }
            }
            _checkers.Clear();
            if (_factory is not null)
            {
                try { Marshal.ReleaseComObject(_factory); } catch { }
            }
        }
    }
}
