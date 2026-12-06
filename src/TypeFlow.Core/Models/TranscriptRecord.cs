namespace TypeFlow.Core.Models;

public sealed class TranscriptRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;
    public string ProcessName { get; set; } = string.Empty;
    public string WindowTitle { get; set; } = string.Empty;
    public AppCategory AppCategory { get; set; } = AppCategory.General;
    public string EngineUsed { get; set; } = string.Empty;
    public string RawText { get; set; } = string.Empty;
    public string FinalText { get; set; } = string.Empty;
    public int AudioDurationMs { get; set; }
    public int TranscribeMs { get; set; }
    public int CleanupMs { get; set; }
    public int WordCount { get; set; }
}
