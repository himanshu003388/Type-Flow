using System.Diagnostics;
using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

public enum DictationState
{
    Idle = 0,
    Listening = 1,
    Transcribing = 2,
    Cleaning = 3,
    Injecting = 4,
    Error = 5
}

public sealed record DictationStatusChanged(
    DictationState State,
    string Message,
    ActiveWindowContext? Context = null);

public sealed class DictationCoordinator : IDisposable
{
    private readonly IAudioCaptureService _audio;
    private readonly ISpeechTranscriber _cloudTranscriber;
    private readonly ISpeechTranscriber _localTranscriber;
    private readonly ITextCleaner _cleaner;
    private readonly IAppContextDetector _contextDetector;
    private readonly ITextInjector _injector;
    private readonly HistoryStore _history;
    private readonly Func<AppSettings> _getSettings;
    private readonly object _sessionLock = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly AdaptiveNoiseFloor _noiseFloor = new();
    // Guards the take-scoped voice tracking fields that are written by the audio
    // callback thread and read by the pipeline/watchdog threads.
    private readonly object _takeLock = new();

    private volatile DictationStatusChanged _status = new(DictationState.Idle, "Ready");
    private ActiveWindowContext _capturedContext = ActiveWindowContext.Empty;
    private bool _handsFreeSession;
    private bool _spokeInTake;
    private long _activeTakeId;
    private DateTimeOffset _listeningStartedUtc;
    private DateTimeOffset _lastVoiceUtc;
    private Timer? _handsFreeSilenceTimer;
    private volatile bool _disposed;

    public event Action<DictationStatusChanged>? StateChanged;
    public event Action<float>? AudioLevelUpdated;
    public event Action<TranscriptRecord>? TranscriptCompleted;

    public DictationStatusChanged CurrentStatus => _status;
    public DictationState CurrentState => _status.State;
    public bool IsHandsFreeActive => _handsFreeSession && CurrentState == DictationState.Listening;

    public DictationCoordinator(
        IAudioCaptureService audio,
        ISpeechTranscriber cloudTranscriber,
        ISpeechTranscriber localTranscriber,
        ITextCleaner cleaner,
        IAppContextDetector contextDetector,
        ITextInjector injector,
        HistoryStore history,
        Func<AppSettings> getSettings)
    {
        _audio = audio;
        _cloudTranscriber = cloudTranscriber;
        _localTranscriber = localTranscriber;
        _cleaner = cleaner;
        _contextDetector = contextDetector;
        _injector = injector;
        _history = history;
        _getSettings = getSettings;

        _audio.LevelUpdated += OnAudioLevelReceived;
    }

    private void OnAudioLevelReceived(float dbLevel)
    {
        if (CurrentState == DictationState.Listening)
        {
            var now = DateTimeOffset.UtcNow;
            bool aboveSpeechGate;
            lock (_takeLock)
            {
                if (_noiseFloor.UpdateAndCheckVoice(dbLevel, now, out aboveSpeechGate))
                {
                    _lastVoiceUtc = now;
                }

                if (aboveSpeechGate)
                {
                    _spokeInTake = true;
                }
            }
        }

        AudioLevelUpdated?.Invoke(dbLevel);
    }

    public bool TryStartRecording(bool handsFree = false)
    {
        lock (_sessionLock)
        {
            return TryStartRecordingLocked(handsFree);
        }
    }

    private bool TryStartRecordingLocked(bool handsFree)
    {
        if (_disposed || CurrentState != DictationState.Idle)
        {
            return false;
        }

        var settings = _getSettings();
        _capturedContext = _contextDetector.CaptureForegroundContext();
        _handsFreeSession = handsFree;
        _listeningStartedUtc = DateTimeOffset.UtcNow;
        lock (_takeLock)
        {
            _spokeInTake = false;
            _noiseFloor.Reset();
            _lastVoiceUtc = _listeningStartedUtc;
        }
        _activeTakeId++;

        try
        {
            _audio.StartCapture(settings.SelectedMicDeviceNumber);
            FireAndForgetPrewarm(settings);
            SetState(DictationState.Listening, handsFree ? "Hands-free · speak now" : "Listening...", _capturedContext);

            if (handsFree && settings.EnableAutoStopOnPause)
            {
                StartHandsFreePauseWatchdog(settings.PauseStopMs);
            }

            return true;
        }
        catch (Exception ex)
        {
            _handsFreeSession = false;
            StopHandsFreePauseWatchdog();
            SetState(DictationState.Error, $"Mic error: {ex.Message}");

            ScheduleReturnToIdle();
            return false;
        }
    }

    public void PromoteToHandsFree()
    {
        lock (_sessionLock)
        {
            PromoteToHandsFreeLocked();
        }
    }

    private void PromoteToHandsFreeLocked()
    {
        if (_disposed || CurrentState != DictationState.Listening || _handsFreeSession)
        {
            return;
        }

        _handsFreeSession = true;
        var settings = _getSettings();
        SetState(DictationState.Listening, "Hands-free · speak now", _capturedContext);
        if (settings.EnableAutoStopOnPause)
        {
            StartHandsFreePauseWatchdog(settings.PauseStopMs);
        }
    }

    public void CancelRecording()
    {
        lock (_sessionLock)
        {
            CancelRecordingLocked();
        }
    }

    private void CancelRecordingLocked()
    {
        if (CurrentState != DictationState.Listening)
        {
            return;
        }

        _activeTakeId++;
        _handsFreeSession = false;
        StopHandsFreePauseWatchdog();
        _audio.CancelCapture();
        SetState(DictationState.Idle, "Cancelled");
    }

    public Task<TranscriptRecord?> StopAndProcessAsync(bool applyTail = false, CancellationToken cancellationToken = default)
    {
        return StopAndProcessInternalAsync(allowTestInjection: true, applyTail, cancellationToken);
    }

    public Task<TranscriptRecord?> StopAndProcessAsync(CancellationToken cancellationToken)
    {
        return StopAndProcessInternalAsync(allowTestInjection: true, applyTail: false, cancellationToken);
    }

    public Task<TranscriptRecord?> StopAndTranscribeOnlyAsync(CancellationToken cancellationToken = default)
    {
        return StopAndProcessInternalAsync(allowTestInjection: false, applyTail: false, cancellationToken);
    }

    private async Task<TranscriptRecord?> StopAndProcessInternalAsync(
        bool allowTestInjection,
        bool applyTail,
        CancellationToken cancellationToken)
    {
        AppSettings settings;
        CancellationTokenSource sessionCancellation;
        lock (_sessionLock)
        {
            if (_disposed || CurrentState != DictationState.Listening) return null;
            sessionCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdown.Token);
            cancellationToken = sessionCancellation.Token;
            _handsFreeSession = false;
            StopHandsFreePauseWatchdog();
            settings = _getSettings().Clone();
            SetState(DictationState.Transcribing, "Finishing...", _capturedContext);
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (applyTail && settings.ReleaseTailMs > 0)
            {
                await Task.Delay(Math.Clamp(settings.ReleaseTailMs, 0, 500), cancellationToken).ConfigureAwait(false);
            }

            byte[] pcmBytes = await Task.Run(_audio.StopCapture).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            int durationMs = WavEncoder.ComputeDurationMs(pcmBytes.Length);

            bool spoke;
            lock (_takeLock)
            {
                spoke = _spokeInTake;
            }

            if (durationMs < settings.MinRecordingMs)
            {
                SetState(DictationState.Idle, "Recording was too short. Hold the shortcut until you finish speaking.");
                return null;
            }

            // Trim leading/trailing silence so both Cloud uploads and Local Whisper skip dead air
            pcmBytes = WavEncoder.TrimLeadingTrailingSilence(
                pcmBytes,
                out int longestAudibleRunMs,
                silenceRmsThreshold: Math.Max(0.0005f, settings.SilenceRmsThreshold * 0.65f),
                paddingMs: 140);
            durationMs = WavEncoder.ComputeDurationMs(pcmBytes.Length);

            // Measure the audible portion so pauses do not dilute a quiet word below the gate.
            // An isolated key click can spike the live level meter. Require at
            // least three adjacent 20 ms frames before asking a model for words.
            if (longestAudibleRunMs < 60 || (!spoke && WavEncoder.ComputeRmsPcm16(pcmBytes) < settings.SilenceRmsThreshold))
            {
                SetState(DictationState.Idle, "Microphone input was too quiet. Check the input device or microphone level.");
                return null;
            }

            var transcriber = settings.EngineMode == SpeechEngineMode.Local
                ? _localTranscriber
                : _cloudTranscriber;

            SetState(
                DictationState.Transcribing,
                settings.EngineMode == SpeechEngineMode.Local ? "Reading speech..." : "Transcribing...",
                _capturedContext);

            string promptHint = TextPostProcessor.BuildWhisperPromptHint(settings.Dictionary);
            var sttSw = Stopwatch.StartNew();
            var sttResult = await transcriber
                .TranscribeAsync(pcmBytes, settings, promptHint, cancellationToken)
                .ConfigureAwait(false);
            sttSw.Stop();

            if (!sttResult.Success)
            {
                SetState(DictationState.Error, sttResult.ErrorMessage ?? "Transcription failed.");

                ScheduleReturnToIdle();
                return null;
            }

            if (string.IsNullOrWhiteSpace(sttResult.Text))
            {
                SetState(DictationState.Idle, "No speech detected");
                return null;
            }

            string rawText = sttResult.Text.Trim();
            if (!TranscriptLanguagePolicy.IsScriptCompatible(rawText, settings.Language))
            {
                SetState(DictationState.Idle, "Couldn’t recognize that in the selected language. Please repeat.");
                return null;
            }

            string cleanedText = rawText;
            int cleanupMs = 0;
            bool usedLlm = false;

            if (settings.CleanupLevel != CleanupLevel.None &&
                settings.EnableAiCleanup &&
                (_cleaner is not LlmTextCleaner || LlmTextCleaner.IsConfigured(settings)))
            {
                SetState(DictationState.Cleaning, "Polishing...", _capturedContext);
                var cleanSw = Stopwatch.StartNew();
                cleanedText = await _cleaner
                    .CleanAsync(rawText, sttResult.AlternateText, settings, _capturedContext, cancellationToken)
                    .ConfigureAwait(false);
                cleanSw.Stop();
                cleanupMs = (int)cleanSw.ElapsedMilliseconds;
                if (string.IsNullOrWhiteSpace(cleanedText) ||
                    !TranscriptLanguagePolicy.IsScriptCompatible(cleanedText, settings.Language))
                    cleanedText = rawText;
                usedLlm = !string.Equals(cleanedText, rawText, StringComparison.Ordinal);
            }

            string finalText = LocalFluencyEngine.Process(
                cleanedText,
                settings,
                _capturedContext,
                alreadyCleanedByLlm: usedLlm,
                alternateDraft: sttResult.AlternateText);

            if (string.IsNullOrWhiteSpace(finalText))
            {
                SetState(DictationState.Idle, "Empty after cleanup");
                return null;
            }

            if (_disposed) return null;
            cancellationToken.ThrowIfCancellationRequested();
            bool injected = true;
            if (allowTestInjection)
            {
                SetState(DictationState.Injecting, "Typing...", _capturedContext);
                injected = await _injector
                    .InjectIntoWindowAsync(finalText, settings, _capturedContext.WindowHandle, cancellationToken)
                    .ConfigureAwait(false);

            }

            var record = new TranscriptRecord
            {
                TimestampUtc = DateTimeOffset.UtcNow,
                ProcessName = _capturedContext.ProcessName,
                WindowTitle = _capturedContext.WindowTitle,
                AppCategory = _capturedContext.Category,
                EngineUsed = string.IsNullOrWhiteSpace(sttResult.EngineUsed) ? transcriber.EngineName : sttResult.EngineUsed,
                RawText = rawText,
                FinalText = finalText,
                AudioDurationMs = durationMs,
                TranscribeMs = (int)sttSw.ElapsedMilliseconds,
                CleanupMs = cleanupMs,
                WordCount = TextPostProcessor.CountWords(finalText)
            };

            _history.Add(record, settings.MaxHistoryItems);
            TranscriptCompleted?.Invoke(record);

            if (injected)
            {
                SetState(DictationState.Idle, "Ready", _capturedContext);
            }
            else
            {
                SetState(DictationState.Error, "Saved to history (paste target unavailable)");
                ScheduleReturnToIdle();
            }

            return record;
        }
        catch (OperationCanceledException)
        {
            if (!_disposed && CurrentState != DictationState.Idle)
            {
                if (_audio.IsCapturing) _audio.CancelCapture();
                SetState(DictationState.Idle, "Cancelled");
            }

            return null;
        }
        catch (Exception ex)
        {
            if (!_disposed)
            {
                SetState(DictationState.Error, $"Dictation failed: {ex.Message}");
                ScheduleReturnToIdle();
            }

            return null;
        }
        finally
        {
            sessionCancellation.Dispose();
        }
    }

    private void StartHandsFreePauseWatchdog(int pauseStopMs)
    {
        StopHandsFreePauseWatchdog();
        int thresholdMs = Math.Clamp(pauseStopMs, 700, 4000);
        long takeId = _activeTakeId;
        _handsFreeSilenceTimer = new Timer(_ => CheckHandsFreePause(takeId, thresholdMs), null,
            TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(200));
    }

    private void CheckHandsFreePause(long takeId, int thresholdMs)
    {
        lock (_sessionLock)
        {
            if (takeId != _activeTakeId || _disposed || CurrentState != DictationState.Listening || !_handsFreeSession)
            {
                return;
            }

            var now = DateTimeOffset.UtcNow;
            bool spoke;
            DateTimeOffset lastVoice;
            lock (_takeLock)
            {
                spoke = _spokeInTake;
                lastVoice = _lastVoiceUtc;
            }

            if (spoke && (now - lastVoice).TotalMilliseconds >= thresholdMs)
            {
                _ = StopAndProcessAsync(applyTail: false);
            }
            else if (!spoke && (now - _listeningStartedUtc).TotalMilliseconds >= 9000)
            {
                CancelRecording();
            }
        }
    }

    private void StopHandsFreePauseWatchdog()
    {
        _handsFreeSilenceTimer?.Dispose();
        _handsFreeSilenceTimer = null;
    }

    private void SetState(DictationState state, string message, ActiveWindowContext? context = null)
    {
        var status = new DictationStatusChanged(state, message, context);
        _status = status;
        StateChanged?.Invoke(status);
    }

    private void ScheduleReturnToIdle()
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(2400).ConfigureAwait(false);
            if (!_disposed && CurrentState == DictationState.Error)
            {
                SetState(DictationState.Idle, "Ready");
            }
        });
    }

    private void FireAndForgetPrewarm(AppSettings settings)
    {
        var transcriber = settings.EngineMode == SpeechEngineMode.Local
            ? _localTranscriber
            : _cloudTranscriber;

        _ = Task.Run(async () =>
        {
            try
            {
                await transcriber.PrewarmAsync(settings).ConfigureAwait(false);
            }
            catch
            {
            }
        });
    }

    public void Dispose()
    {
        lock (_sessionLock)
        {
            if (_disposed) return;
            _disposed = true;
            _audio.LevelUpdated -= OnAudioLevelReceived;
            StopHandsFreePauseWatchdog();
            _shutdown.Cancel();
            if (_audio.IsCapturing) _audio.CancelCapture();
            _shutdown.Dispose();
        }
    }
}
