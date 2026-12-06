namespace TypeFlow.Core.Models;

public enum AppCategory
{
    General = 0,
    Coding = 1,
    Email = 2,
    Chat = 3,
    Document = 4,
    Browser = 5
}

public sealed record ActiveWindowContext(
    string ProcessName,
    string WindowTitle,
    AppCategory Category)
{
    public nint WindowHandle { get; init; }
    public static ActiveWindowContext Empty { get; } = new(string.Empty, string.Empty, AppCategory.General);

    public static AppCategory Classify(string? processName, string? windowTitle)
    {
        var proc = (processName ?? string.Empty).Trim().ToLowerInvariant();
        var title = (windowTitle ?? string.Empty).Trim().ToLowerInvariant();

        if (proc is "code" or "cursor" or "windsurf" or "devenv" or "rider64" or "idea64" or "pycharm64"
            or "wt" or "windowsterminal" or "powershell" or "pwsh" or "cmd" or "alacritty" or "wezterm-gui"
            or "sublime_text" or "notepad++" or "zed" or "antigravity")
        {
            return AppCategory.Coding;
        }

        if (proc is "outlook" or "olk" or "thunderbird" or "hxmail")
        {
            return AppCategory.Email;
        }

        if (proc is "slack" or "teams" or "ms-teams" or "discord" or "telegram" or "whatsapp" or "signal" or "zoom")
        {
            return AppCategory.Chat;
        }

        if (proc is "winword" or "obsidian" or "notion" or "onenote" or "notion.exe" or "typora" or "logseq")
        {
            return AppCategory.Document;
        }

        if (proc is "chrome" or "msedge" or "firefox" or "brave" or "arc" or "opera" or "vivaldi")
        {
            if (title.Contains("gmail") || title.Contains("outlook") || title.Contains("mail") || title.Contains("proton"))
            {
                return AppCategory.Email;
            }

            if (title.Contains("slack") || title.Contains("discord") || title.Contains("teams") || title.Contains("whatsapp") || title.Contains("messages"))
            {
                return AppCategory.Chat;
            }

            if (title.Contains("github") || title.Contains("gitlab") || title.Contains("stack overflow") || title.Contains("codespace"))
            {
                return AppCategory.Coding;
            }

            if (title.Contains("google docs") || title.Contains("notion") || title.Contains("confluence"))
            {
                return AppCategory.Document;
            }

            return AppCategory.Browser;
        }

        return AppCategory.General;
    }
}
