using System.Text.Json.Serialization;

namespace TypeFlow.Core.Models;

public enum ThemePreference
{
    SystemDefault,
    Light,
    Dark
}

public enum SpeechEngineMode
{
    Cloud = 0,
    Local = 1
}

public enum CloudProviderPreset
{
    Groq = 0,
    OpenAI = 1,
    Custom = 2
}

public enum CleanupProviderPreset
{
    SameAsCloudStt = 0,
    Groq = 1,
    OpenAI = 2,
    GoogleGemini = 3,
    Ollama = 4,
    Custom = 5
}

public enum CleanupLevel
{
    None = 0,
    Light = 1,
    Medium = 2
}

public enum HotkeyPreset
{
    CtrlWin = 0,
    RightAlt = 1,
    RightCtrl = 2,
    CtrlSpace = 3,
    F8 = 4,
    F9 = 5,
    CtrlShiftSpace = 6,
    CtrlAltSpace = 7,
    None = 99
}

public enum PasteMode
{
    ClipboardCtrlV = 0,
    UnicodeTyping = 1
}

public enum OverlayPosition
{
    BottomCenter = 0,
    TopNotch = 1
}

public sealed class AppSettings
{
    public ThemePreference Appearance { get; set; } = ThemePreference.SystemDefault;
    public SpeechEngineMode EngineMode { get; set; } = SpeechEngineMode.Cloud;

    // Hotkeys & Ergonomics
    public HotkeyPreset HoldHotkey { get; set; } = HotkeyPreset.CtrlWin;
    public HotkeyPreset ToggleHotkey { get; set; } = HotkeyPreset.CtrlShiftSpace;
    // Missing arrays come from preset-based settings. An empty array explicitly disables the shortcut.
    public int[]? HoldKeys { get; set; }
    public int[]? ToggleKeys { get; set; }
    public KeyboardShortcut GetHoldShortcut() => HoldKeys is null ? KeyboardShortcut.FromPreset(HoldHotkey) : new(HoldKeys);
    public KeyboardShortcut GetToggleShortcut() => ToggleKeys is null ? KeyboardShortcut.FromPreset(ToggleHotkey) : new(ToggleKeys);
    public bool EnableAutoStopOnPause { get; set; } = true;
    public int PauseStopMs { get; set; } = 1500;
    public int ReleaseTailMs { get; set; } = 150;

    // Audio
    public int SelectedMicDeviceNumber { get; set; } = -1;
    public int MinRecordingMs { get; set; } = 250;
    public float SilenceRmsThreshold { get; set; } = 0.0025f;
    public string Language { get; set; } = "hinglish-en";

    // Cloud STT
    public CloudProviderPreset CloudSttPreset { get; set; } = CloudProviderPreset.Groq;
    public string CloudSttBaseUrl { get; set; } = "https://api.groq.com/openai/v1/audio/transcriptions";
    public string CloudSttModel { get; set; } = GetDefaultCloudStt(CloudProviderPreset.Groq).Model;
    public string CloudSttApiKeyEncrypted { get; set; } = string.Empty;

    [JsonIgnore]
    public string CloudSttApiKey { get; set; } = string.Empty;

    // Local Offline STT (Whisper.net) & Low-End PC Safeguards
    public string LocalModelId { get; set; } = "ggml-base-q5_1";
    public int LocalModelIdleUnloadSeconds { get; set; } = 120;
    public int LocalCpuThreads { get; set; } = 0; // 0 = auto
    public bool LowEndPcMode { get; set; } = DetectLowEndHardware();

    // Auto-Editing, Fluency & Grammar
    public CleanupLevel CleanupLevel { get; set; } = CleanupLevel.Light;
    public bool EnableAiCleanup { get; set; } = true;
    public bool EnableAppAwareFormatting { get; set; } = true;
    public bool EnableLocalFillerRemoval { get; set; } = true;
    public bool EnableBacktrackingAndLists { get; set; } = true;
    public bool EnableGrammarAndPunctuation { get; set; } = true;
    public CleanupProviderPreset CleanupPreset { get; set; } = CleanupProviderPreset.SameAsCloudStt;
    public string CleanupBaseUrl { get; set; } = "https://api.groq.com/openai/v1/chat/completions";
    public string CleanupModel { get; set; } = "llama-3.1-8b-instant";
    public string CleanupApiKeyEncrypted { get; set; } = string.Empty;

    [JsonIgnore]
    public string CleanupApiKey { get; set; } = string.Empty;

    // Behavior
    public OverlayPosition PillPosition { get; set; } = OverlayPosition.BottomCenter;
    public PasteMode PasteMode { get; set; } = PasteMode.ClipboardCtrlV;
    public bool RestoreClipboardAfterPaste { get; set; } = true;
    public bool LaunchAtStartup { get; set; } = false;
    public bool StartupPromptAsked { get; set; } = false;
    public int MaxHistoryItems { get; set; } = 300;

    // Dictionary & Snippets
    public List<DictionaryEntry> Dictionary { get; set; } = [];

    public static bool IsHinglishMode(string? language)
        => string.Equals(language?.Trim(), "hinglish-en", StringComparison.OrdinalIgnoreCase);

    public static bool SupportsHinglishOutput(string? language)
    {
        string code = language?.Trim() ?? "hinglish-en";
        return IsHinglishMode(code) || string.IsNullOrWhiteSpace(code) || string.Equals(code, "auto", StringComparison.OrdinalIgnoreCase);
    }

    public static bool RequiresMultilingualModel(string? language)
    {
        return !string.Equals(language?.Trim(), "en", StringComparison.OrdinalIgnoreCase);
    }

    public static (string? ApiLanguage, string EffectivePrompt) ResolveWhisperLanguageAndPrompt(
        AppSettings settings,
        string? customVocabPrompt)
    {
        string lang = settings.Language?.Trim() ?? "hinglish-en";
        string vocab = customVocabPrompt?.Trim() ?? string.Empty;

        // A Whisper prompt is previous transcript context. An example sentence can
        // bias language detection or appear verbatim when the recording is unclear.
        return (SupportsHinglishOutput(lang) ? null : lang.ToLowerInvariant(), vocab);
    }

    public static (string BaseUrl, string Model) GetDefaultCloudStt(CloudProviderPreset preset) => preset switch
    {
        CloudProviderPreset.OpenAI => ("https://api.openai.com/v1/audio/transcriptions", "gpt-transcribe"),
        _ => ("https://api.groq.com/openai/v1/audio/transcriptions", "whisper-large-v3")
    };

    public static (string BaseUrl, string Model) GetDefaultCleanup(CleanupProviderPreset preset, CloudProviderPreset sttPreset) => preset switch
    {
        CleanupProviderPreset.SameAsCloudStt => sttPreset switch
        {
            CloudProviderPreset.OpenAI => ("https://api.openai.com/v1/chat/completions", "gpt-4o-mini"),
            CloudProviderPreset.Custom => (string.Empty, string.Empty),
            _ => ("https://api.groq.com/openai/v1/chat/completions", "llama-3.1-8b-instant")
        },
        CleanupProviderPreset.Groq => ("https://api.groq.com/openai/v1/chat/completions", "llama-3.1-8b-instant"),
        CleanupProviderPreset.OpenAI => ("https://api.openai.com/v1/chat/completions", "gpt-4o-mini"),
        CleanupProviderPreset.GoogleGemini => ("https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", "gemini-2.5-flash"),
        CleanupProviderPreset.Ollama => ("http://localhost:11434/v1/chat/completions", "llama3.2:3b"),
        _ => ("https://api.groq.com/openai/v1/chat/completions", "llama-3.1-8b-instant")
    };

    public static (string Label, string Url)? GetCloudApiKeyPage(CloudProviderPreset preset) => preset switch
    {
        CloudProviderPreset.Groq => ("Groq Console", "https://console.groq.com/keys"),
        CloudProviderPreset.OpenAI => ("OpenAI API Keys", "https://platform.openai.com/api-keys"),
        _ => null
    };

    public static (string Label, string Url)? GetCleanupApiKeyPage(CleanupProviderPreset preset, CloudProviderPreset sttPreset) => preset switch
    {
        CleanupProviderPreset.SameAsCloudStt => GetCloudApiKeyPage(sttPreset),
        CleanupProviderPreset.Groq => ("Groq Console", "https://console.groq.com/keys"),
        CleanupProviderPreset.OpenAI => ("OpenAI API Keys", "https://platform.openai.com/api-keys"),
        CleanupProviderPreset.GoogleGemini => ("Google AI Studio", "https://aistudio.google.com/apikey"),
        CleanupProviderPreset.Ollama => ("Ollama Download", "https://ollama.com/download"),
        _ => null
    };

    public static bool DetectLowEndHardware()
    {
        try
        {
            long totalBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            bool lowRam = totalBytes > 0 && totalBytes <= 8L * 1024 * 1024 * 1024;
            bool lowCores = Environment.ProcessorCount <= 4;
            return lowRam || lowCores;
        }
        catch
        {
            return false;
        }
    }

    public static string FormatHotkeyDisplay(HotkeyPreset preset) => preset switch
    {
        HotkeyPreset.CtrlWin => "Ctrl + Win",
        HotkeyPreset.RightAlt => "Right Alt",
        HotkeyPreset.RightCtrl => "Right Ctrl",
        HotkeyPreset.CtrlSpace => "Ctrl + Space",
        HotkeyPreset.F8 => "F8",
        HotkeyPreset.F9 => "F9",
        HotkeyPreset.CtrlShiftSpace => "Ctrl + Shift + Space",
        HotkeyPreset.CtrlAltSpace => "Ctrl + Alt + Space",
        HotkeyPreset.None => "Disabled",
        _ => preset.ToString()
    };

    public AppSettings Clone()
    {
        return new AppSettings
        {
            Appearance = Appearance,
            EngineMode = EngineMode,
            HoldHotkey = HoldHotkey,
            ToggleHotkey = ToggleHotkey,
            HoldKeys = HoldKeys is null ? null : [.. HoldKeys],
            ToggleKeys = ToggleKeys is null ? null : [.. ToggleKeys],
            EnableAutoStopOnPause = EnableAutoStopOnPause,
            PauseStopMs = PauseStopMs,
            ReleaseTailMs = ReleaseTailMs,
            SelectedMicDeviceNumber = SelectedMicDeviceNumber,
            MinRecordingMs = MinRecordingMs,
            SilenceRmsThreshold = SilenceRmsThreshold,
            Language = Language,
            CloudSttPreset = CloudSttPreset,
            CloudSttBaseUrl = CloudSttBaseUrl,
            CloudSttModel = CloudSttModel,
            CloudSttApiKeyEncrypted = CloudSttApiKeyEncrypted,
            CloudSttApiKey = CloudSttApiKey,
            LocalModelId = LocalModelId,
            LocalModelIdleUnloadSeconds = LocalModelIdleUnloadSeconds,
            LocalCpuThreads = LocalCpuThreads,
            LowEndPcMode = LowEndPcMode,
            CleanupLevel = CleanupLevel,
            EnableAiCleanup = EnableAiCleanup,
            EnableAppAwareFormatting = EnableAppAwareFormatting,
            EnableLocalFillerRemoval = EnableLocalFillerRemoval,
            EnableBacktrackingAndLists = EnableBacktrackingAndLists,
            EnableGrammarAndPunctuation = EnableGrammarAndPunctuation,
            CleanupPreset = CleanupPreset,
            CleanupBaseUrl = CleanupBaseUrl,
            CleanupModel = CleanupModel,
            CleanupApiKeyEncrypted = CleanupApiKeyEncrypted,
            CleanupApiKey = CleanupApiKey,
            PillPosition = PillPosition,
            PasteMode = PasteMode,
            RestoreClipboardAfterPaste = RestoreClipboardAfterPaste,
            LaunchAtStartup = LaunchAtStartup,
            StartupPromptAsked = StartupPromptAsked,
            MaxHistoryItems = MaxHistoryItems,
            Dictionary = Dictionary.Select(d => new DictionaryEntry
            {
                Id = d.Id,
                Kind = d.Kind,
                Trigger = d.Trigger,
                Replacement = d.Replacement,
                Enabled = d.Enabled
            }).ToList()
        };
    }
}
