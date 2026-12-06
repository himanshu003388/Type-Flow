using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

public sealed record TranscriptionResult(
    bool Success,
    string Text,
    string? ErrorMessage = null,
    string EngineUsed = "",
    string? AlternateText = null);

public interface ISpeechTranscriber
{
    string EngineName { get; }
    Task PrewarmAsync(AppSettings settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    Task<TranscriptionResult> TranscribeAsync(
        byte[] pcm16Bytes,
        AppSettings settings,
        string? promptHint,
        CancellationToken cancellationToken = default);
}
