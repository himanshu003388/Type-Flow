using System.Buffers.Binary;
using System.IO;
using TypeFlow.Core.Models;
using TypeFlow.Core.Services;
using Xunit;

namespace TypeFlow.Core.Tests;

public sealed class DictationCoordinatorTests : IDisposable
{
    private readonly string _tempDir;
    private readonly HistoryStore _history;

    public DictationCoordinatorTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "TypeFlowCoordTests_" + Guid.NewGuid().ToString("N"));
        _history = new HistoryStore(new AppPaths(_tempDir));
    }

    [Fact]
    public async Task StopAndProcessAsync_RunsPipelineInjectsAndSavesHistory()
    {
        var pcm = CreateAudiblePcm(durationMs: 600);
        var audio = new FakeAudioCapture(pcm);
        var cloud = new FakeTranscriber(new TranscriptionResult(true, "um hello type flow", null, "Cloud"));
        var local = new FakeTranscriber(new TranscriptionResult(true, "local", null, "Local"));
        var cleaner = new FakeCleaner("hello type flow");
        var detector = new FakeDetector(new ActiveWindowContext("Code", "Main.cs", AppCategory.Coding));
        var injector = new FakeInjector();
        var settings = new AppSettings
        {
            EngineMode = SpeechEngineMode.Cloud,
            EnableAiCleanup = true,
            Dictionary = [new DictionaryEntry { Kind = EntryKind.Vocabulary, Trigger = "type flow", Replacement = "Type Flow" }]
        };

        using var coordinator = new DictationCoordinator(
            audio, cloud, local, cleaner, detector, injector, _history, () => settings);

        Assert.True(coordinator.TryStartRecording());
        Assert.Equal(DictationState.Listening, coordinator.CurrentState);

        var record = await coordinator.StopAndProcessAsync();

        Assert.NotNull(record);
        Assert.Equal("Hello Type Flow", record!.FinalText);
        Assert.Equal("Hello Type Flow", injector.LastInjected);
        Assert.Single(_history.GetAll());
        Assert.Equal(DictationState.Idle, coordinator.CurrentState);
    }

    [Fact]
    public async Task StopAndProcessAsync_IgnoresSilentAudioWithoutCallingTranscriber()
    {
        var silent = new byte[16000]; // 500ms of silence
        var audio = new FakeAudioCapture(silent);
        var cloud = new FakeTranscriber(new TranscriptionResult(true, "should not run"));
        var local = new FakeTranscriber(new TranscriptionResult(true, "should not run"));
        var cleaner = new FakeCleaner("should not run");
        var detector = new FakeDetector(ActiveWindowContext.Empty);
        var injector = new FakeInjector();
        var settings = new AppSettings();

        using var coordinator = new DictationCoordinator(
            audio, cloud, local, cleaner, detector, injector, _history, () => settings);

        Assert.True(coordinator.TryStartRecording());
        var record = await coordinator.StopAndProcessAsync();

        Assert.Null(record);
        Assert.Equal(0, cloud.CallCount);
        Assert.Null(injector.LastInjected);
        Assert.Empty(_history.GetAll());
        Assert.Equal(DictationState.Idle, coordinator.CurrentState);
    }

    [Fact]
    public async Task StopAndProcessAsync_IgnoresIsolatedKeyClick()
    {
        var pcm = new byte[WavEncoder.TargetSampleRate * 2];
        BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(4000), short.MaxValue);
        var stt = new FakeTranscriber(new TranscriptionResult(true, "spurious words"));
        var injector = new FakeInjector();
        using var coordinator = new DictationCoordinator(new FakeAudioCapture(pcm), stt, stt, new FakeCleaner(""),
            new FakeDetector(ActiveWindowContext.Empty), injector, _history, () => new AppSettings());
        Assert.True(coordinator.TryStartRecording());
        Assert.Null(await coordinator.StopAndProcessAsync());
        Assert.Equal(0, stt.CallCount);
        Assert.Null(injector.LastInjected);
    }

    [Theory]
    [InlineData("en", "आज meeting है", null)]
    [InlineData("hinglish-en", "Open the документ", null)]
    [InlineData("hinglish-en", "कल ३ बजे meeting है", "kal 3 baje meeting hai")]
    [InlineData("en", "Renée paid ₹50 😊", "Renée paid ₹50 😊")]
    [InlineData("auto", "こんにちは", "こんにちは")]
    public async Task LanguagePolicyControlsWhatReachesTypingAndHistory(string language, string raw, string? expected)
    {
        var settings = new AppSettings { Language = language, CleanupLevel = CleanupLevel.None };
        var stt = new FakeTranscriber(new TranscriptionResult(true, raw));
        var injector = new FakeInjector();
        using var coordinator = new DictationCoordinator(new FakeAudioCapture(CreateAudiblePcm(600)), stt, stt,
            new FakeCleaner(""), new FakeDetector(ActiveWindowContext.Empty), injector, _history,
            () => settings);
        Assert.True(coordinator.TryStartRecording());
        var record = await coordinator.StopAndProcessAsync();
        Assert.Equal(expected, injector.LastInjected);
        Assert.Equal(expected, record?.FinalText);
        Assert.Equal(expected is null ? 0 : 1, _history.GetAll().Count);
    }

    [Theory]
    [InlineData("en", "send it to Renée", "रिपोर्ट भेजो", "Send it to Renée.")]
    [InlineData("hinglish-en", "कल meeting है", "無關的文字", "Kal meeting hai.")]
    [InlineData("hinglish-en", "कल meeting है", " ", "Kal meeting hai.")]
    public async Task UnusableCleanupFallsBackToRecognizedSpeech(string language, string raw, string cleaned, string expected)
    {
        var settings = new AppSettings { Language = language, EnableAiCleanup = true };
        var stt = new FakeTranscriber(new TranscriptionResult(true, raw));
        var injector = new FakeInjector();
        using var coordinator = new DictationCoordinator(new FakeAudioCapture(CreateAudiblePcm(600)), stt, stt,
            new FakeCleaner(cleaned), new FakeDetector(ActiveWindowContext.Empty), injector,
            _history, () => settings);
        Assert.True(coordinator.TryStartRecording());
        var record = await coordinator.StopAndProcessAsync();
        Assert.Equal(raw, record?.RawText);
        Assert.Equal(expected, injector.LastInjected);
    }

    [Fact]
    public async Task StopAndProcessAsync_AppliesLocalFluencyWhenAiCleanupDisabled()
    {
        var pcm = CreateAudiblePcm(durationMs: 600);
        var audio = new FakeAudioCapture(pcm);
        var cloud = new FakeTranscriber(new TranscriptionResult(true, "um i dont know, let's meet at 2, actually 3", null, "Local"));
        var local = new FakeTranscriber(new TranscriptionResult(true, "um i dont know, let's meet at 2, actually 3", null, "Local"));
        var cleaner = new FakeCleaner("should not be called");
        var detector = new FakeDetector(new ActiveWindowContext("outlook", "Inbox", AppCategory.Email));
        var injector = new FakeInjector();
        var settings = new AppSettings
        {
            EngineMode = SpeechEngineMode.Local,
            EnableAiCleanup = false,
            CleanupLevel = CleanupLevel.Light
        };

        using var coordinator = new DictationCoordinator(
            audio, cloud, local, cleaner, detector, injector, _history, () => settings);

        Assert.True(coordinator.TryStartRecording());
        var record = await coordinator.StopAndProcessAsync();

        Assert.NotNull(record);
        Assert.Equal("I don't know, let's meet at 3.", record!.FinalText);
        Assert.Equal("I don't know, let's meet at 3.", injector.LastInjected);
    }

    [Fact]
    public async Task PromoteToHandsFree_SwitchesActiveSessionWithoutDroppingRecording()
    {
        var pcm = CreateAudiblePcm(durationMs: 400);
        var audio = new FakeAudioCapture(pcm);
        var cloud = new FakeTranscriber(new TranscriptionResult(true, "hands free works", null, "Cloud"));
        var local = new FakeTranscriber(new TranscriptionResult(true, "local"));
        var cleaner = new FakeCleaner("Hands free works.");
        var detector = new FakeDetector(ActiveWindowContext.Empty);
        var injector = new FakeInjector();
        var settings = new AppSettings { EnableAiCleanup = false, EnableAutoStopOnPause = false };

        using var coordinator = new DictationCoordinator(
            audio, cloud, local, cleaner, detector, injector, _history, () => settings);

        Assert.True(coordinator.TryStartRecording(handsFree: false));
        Assert.False(coordinator.IsHandsFreeActive);

        coordinator.PromoteToHandsFree();
        Assert.True(coordinator.IsHandsFreeActive);

        var record = await coordinator.StopAndProcessAsync(applyTail: false);
        Assert.NotNull(record);
        Assert.Equal("Hands free works.", record!.FinalText);
        Assert.False(coordinator.IsHandsFreeActive);
    }

    [Fact]
    public async Task TryStartRecording_PrewarmsTranscriberAndTrimsSilenceBeforeTranscribing()
    {
        int sr = WavEncoder.TargetSampleRate;
        byte[] padded = new byte[sr * 3 * 2]; // 3s total: 1.2s silent + 0.6s speech + 1.2s silent
        int speechOffset = (int)(sr * 1.2) * 2;
        int speechSamples = (int)(sr * 0.6);
        for (int i = 0; i < speechSamples; i++)
        {
            short v = (short)(Math.Sin(i * 0.2) * 12000);
            BinaryPrimitives.WriteInt16LittleEndian(padded.AsSpan(speechOffset + i * 2, 2), v);
        }

        var audio = new FakeAudioCapture(padded);
        var cloud = new FakeTranscriber(new TranscriptionResult(true, "trimmed ok", null, "Cloud"));
        var local = new FakeTranscriber(new TranscriptionResult(true, "trimmed ok", null, "Local"));
        var cleaner = new FakeCleaner("Trimmed ok.");
        var detector = new FakeDetector(ActiveWindowContext.Empty);
        var injector = new FakeInjector();
        var settings = new AppSettings { EngineMode = SpeechEngineMode.Local, EnableAiCleanup = false };

        using var coordinator = new DictationCoordinator(
            audio, cloud, local, cleaner, detector, injector, _history, () => settings);

        Assert.True(coordinator.TryStartRecording());
        await local.WaitForPrewarmAsync();
        Assert.True(local.PrewarmCount >= 1);
        Assert.Equal(0, cloud.PrewarmCount);

        var record = await coordinator.StopAndProcessAsync(applyTail: false);
        Assert.NotNull(record);
        Assert.True(local.LastByteLength > 0 && local.LastByteLength < padded.Length / 2);
    }

    [Fact]
    public async Task CancelDuringReleaseTail_ClosesMicAndAllowsNextTake()
    {
        var audio = new FakeAudioCapture(CreateAudiblePcm(400));
        var stt = new FakeTranscriber(new TranscriptionResult(true, "next take"));
        var settings = new AppSettings { ReleaseTailMs = 500, EnableAiCleanup = false };
        using var coordinator = new DictationCoordinator(audio, stt, stt, new FakeCleaner(""),
            new FakeDetector(ActiveWindowContext.Empty), new FakeInjector(), _history, () => settings);
        using var cancellation = new CancellationTokenSource();
        Assert.True(coordinator.TryStartRecording());
        var pending = coordinator.StopAndProcessAsync(true, cancellation.Token);
        cancellation.Cancel();
        Assert.Null(await pending);
        Assert.False(audio.IsCapturing);
        Assert.True(coordinator.TryStartRecording());
        Assert.NotNull(await coordinator.StopAndTranscribeOnlyAsync());
        Assert.Equal(1, stt.CallCount);
    }

    [Fact]
    public async Task TwoStopsForOneTake_OnlyTranscribeAndInsertOnce()
    {
        var audio = new FakeAudioCapture(CreateAudiblePcm(400));
        var stt = new FakeTranscriber(new TranscriptionResult(true, "one take"));
        using var coordinator = new DictationCoordinator(audio, stt, stt, new FakeCleaner(""),
            new FakeDetector(ActiveWindowContext.Empty), new FakeInjector(), _history,
            () => new AppSettings { EnableAiCleanup = false, ReleaseTailMs = 40 });
        Assert.True(coordinator.TryStartRecording());
        var stop = coordinator.StopAndProcessAsync(true);
        Assert.Null(await coordinator.StopAndProcessAsync());
        Assert.NotNull(await stop);
        Assert.Single(_history.GetAll());
        Assert.Equal(1, stt.CallCount);
    }

    [Fact]
    public void SpeedDefaultsCatalogAndWhisperTuningHelpers_MatchFastProfile()
    {
        var defaults = new AppSettings();
        Assert.Equal("ggml-base-q5_1", defaults.LocalModelId);
        Assert.Equal(120, defaults.LocalModelIdleUnloadSeconds);
        Assert.Equal(150, defaults.ReleaseTailMs);

        Assert.Contains(WhisperModelManager.Catalog, m => m.Id == "ggml-base-q5_1");
        Assert.Contains(WhisperModelManager.Catalog, m => m.Id == "ggml-tiny-q5_1");
        Assert.True(WhisperModelManager.IsHeavyCpuModel("ggml-small"));
        Assert.False(WhisperModelManager.IsHeavyCpuModel("ggml-base-q5_1"));

        Assert.Equal(256, LocalWhisperTranscriber.ComputeAudioContextSize(WavEncoder.TargetSampleRate * 2));
        Assert.InRange(LocalWhisperTranscriber.ComputeAudioContextSize(WavEncoder.TargetSampleRate * 8) ?? 0, 448, 640);
        Assert.Null(LocalWhisperTranscriber.ComputeAudioContextSize(WavEncoder.TargetSampleRate * 24));

        Assert.Equal(4, LocalWhisperTranscriber.ResolveOptimalThreads(new AppSettings { LocalCpuThreads = 4, LowEndPcMode = false }));
        Assert.InRange(LocalWhisperTranscriber.ResolveOptimalThreads(new AppSettings { LocalCpuThreads = 6, LowEndPcMode = true }), 1, 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task QuietWordWithPauses_UsesSpeechLevelAfterTrimming(bool hasWord)
    {
        var pcm = new byte[WavEncoder.TargetSampleRate * 2 * 4];
        if (hasWord)
        {
            // Audible in the middle, below the level-event speech gate and below the
            // whole-take RMS threshold when averaged over the surrounding silence.
            for (int i = 0; i < WavEncoder.TargetSampleRate / 2; i++)
                BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(32000 + 2 * i, 2), (short)(Math.Sin(i * 0.2) * 160));
        }
        var audio = new FakeAudioCapture(pcm, startLevel: 0.05f);
        var stt = new FakeTranscriber(new TranscriptionResult(true, "haan"));
        var settings = new AppSettings { EnableAiCleanup = false };
        using var coordinator = new DictationCoordinator(audio, stt, stt, new FakeCleaner(""),
            new FakeDetector(ActiveWindowContext.Empty), new FakeInjector(), _history, () => settings);

        Assert.True(coordinator.TryStartRecording());
        var result = await coordinator.StopAndTranscribeOnlyAsync();
        Assert.Equal(hasWord, result != null);
        Assert.Equal(hasWord ? 1 : 0, stt.CallCount);
    }

    [Fact]
    public async Task StopAndProcessAsync_PassesAlternateDraftToOfflineFluencyWhenAiCleanupDisabled()
    {
        var pcm = CreateAudiblePcm(durationMs: 600);
        var audio = new FakeAudioCapture(pcm);
        var stt = new FakeTranscriber(new TranscriptionResult(
            true,
            "कल मीटिंग है, प्लीज़ चेक द रैंडम डिटेक्शन एल्गोरिदम",
            null,
            "Cloud",
            "Call meeting high, please check the random detection algorithm."));
        var cleaner = new FakeCleaner("should not run");
        var injector = new FakeInjector();
        var settings = new AppSettings
        {
            Language = "hinglish-en",
            EnableAiCleanup = false,
            CleanupLevel = CleanupLevel.Light
        };

        using var coordinator = new DictationCoordinator(
            audio, stt, stt, cleaner, new FakeDetector(ActiveWindowContext.Empty),
            injector, _history, () => settings);

        Assert.True(coordinator.TryStartRecording());
        var record = await coordinator.StopAndProcessAsync();

        Assert.NotNull(record);
        Assert.Equal("Kal meeting hai, please check the random detection algorithm.", record!.FinalText);
        Assert.Equal("Kal meeting hai, please check the random detection algorithm.", injector.LastInjected);
    }

    private static byte[] CreateAudiblePcm(int durationMs)
    {
        int samples = WavEncoder.TargetSampleRate * durationMs / 1000;
        byte[] bytes = new byte[samples * 2];
        for (int i = 0; i < samples; i++)
        {
            short v = (short)(Math.Sin(i * 0.2) * 8000);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2, 2), v);
        }

        return bytes;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class FakeAudioCapture(byte[] payload, float startLevel = 0.2f) : IAudioCaptureService
    {
        public event Action<float>? LevelUpdated;
        public bool IsCapturing { get; private set; }
        public void StartCapture(int deviceNumber)
        {
            IsCapturing = true;
            LevelUpdated?.Invoke(startLevel);
        }
        public byte[] StopCapture()
        {
            IsCapturing = false;
            return payload;
        }
        public void CancelCapture() => IsCapturing = false;
        public void Dispose() { }
    }

    private sealed class FakeTranscriber(TranscriptionResult result) : ISpeechTranscriber
    {
        private readonly TaskCompletionSource _prewarmed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int CallCount { get; private set; }
        public int PrewarmCount { get; private set; }
        public int LastByteLength { get; private set; }
        public string EngineName => "Fake";
        public Task WaitForPrewarmAsync() => _prewarmed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        public Task PrewarmAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            PrewarmCount++;
            _prewarmed.TrySetResult();
            return Task.CompletedTask;
        }
        public Task<TranscriptionResult> TranscribeAsync(byte[] pcm16Bytes, AppSettings settings, string? promptHint, CancellationToken cancellationToken = default)
        {
            CallCount++;
            LastByteLength = pcm16Bytes.Length;
            return Task.FromResult(result);
        }
    }

    private sealed class FakeCleaner(string output) : ITextCleaner
    {
        public Task<string> CleanAsync(string rawText, AppSettings settings, ActiveWindowContext windowContext, CancellationToken cancellationToken = default)
            => Task.FromResult(output);
    }

    private sealed class FakeDetector(ActiveWindowContext ctx) : IAppContextDetector
    {
        public ActiveWindowContext CaptureForegroundContext() => ctx;
    }

    private sealed class FakeInjector : ITextInjector
    {
        public string? LastInjected { get; private set; }
        public Task<bool> InjectTextAsync(string text, AppSettings settings, CancellationToken cancellationToken = default)
        {
            LastInjected = text;
            return Task.FromResult(true);
        }
    }
}
