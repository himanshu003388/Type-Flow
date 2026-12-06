using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

public interface IAudioCaptureService : IDisposable
{
    event Action<float>? LevelUpdated;
    bool IsCapturing { get; }
    void StartCapture(int deviceNumber);
    byte[] StopCapture();
    void CancelCapture();
}

public interface ITextInjector
{
    Task<bool> InjectTextAsync(string text, AppSettings settings, CancellationToken cancellationToken = default);
    Task<bool> InjectIntoWindowAsync(string text, AppSettings settings, nint window, CancellationToken cancellationToken)
        => InjectTextAsync(text, settings, cancellationToken);
}
