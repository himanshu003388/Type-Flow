using System.IO;
using TypeFlow.Core.Services;
using NAudio.Wave;

namespace TypeFlow.App.Platform;

public sealed record AudioDeviceInfo(int DeviceNumber, string Name);

public sealed class AudioCaptureService : IAudioCaptureService
{
    private readonly Lock _gate = new();
    private readonly Lock _lifecycle = new();
    private WaveInEvent? _waveIn;
    private MemoryStream? _buffer;
    private ManualResetEventSlim? _stoppedSignal;

    public event Action<float>? LevelUpdated;

    public bool IsCapturing
    {
        get
        {
            lock (_gate)
            {
                return _waveIn is not null;
            }
        }
    }

    public static IReadOnlyList<AudioDeviceInfo> GetInputDevices()
    {
        var list = new List<AudioDeviceInfo> { new(-1, "System Default Microphone") };
        int count = WaveInEvent.DeviceCount;
        for (int i = 0; i < count; i++)
        {
            var caps = WaveInEvent.GetCapabilities(i);
            list.Add(new AudioDeviceInfo(i, caps.ProductName));
        }

        return list;
    }

    public void StartCapture(int deviceNumber)
    {
        lock (_lifecycle)
        lock (_gate)
        {
            if (_waveIn is not null)
            {
                return;
            }

            if (WaveInEvent.DeviceCount <= 0)
            {
                throw new InvalidOperationException("No microphone input device detected.");
            }

            int targetDevice = deviceNumber >= 0 && deviceNumber < WaveInEvent.DeviceCount
                ? deviceNumber
                : -1; // WAVE_MAPPER selects the current Windows default input.

            _buffer = new MemoryStream(capacity: 64 * 1024);
            _stoppedSignal = new ManualResetEventSlim(false);

            var waveIn = new WaveInEvent
            {
                DeviceNumber = targetDevice,
                WaveFormat = new WaveFormat(WavEncoder.TargetSampleRate, WavEncoder.TargetBitsPerSample, WavEncoder.TargetChannels),
                BufferMilliseconds = 40
            };

            waveIn.DataAvailable += OnDataAvailable;
            waveIn.RecordingStopped += OnRecordingStopped;

            _waveIn = waveIn;
            try
            {
                waveIn.StartRecording();
            }
            catch
            {
                waveIn.DataAvailable -= OnDataAvailable;
                waveIn.RecordingStopped -= OnRecordingStopped;
                _waveIn = null;
                _buffer.Dispose();
                _buffer = null;
                _stoppedSignal.Dispose();
                _stoppedSignal = null;
                waveIn.Dispose();
                throw;
            }
        }
    }

    public byte[] StopCapture()
    {
        lock (_lifecycle)
        {
            return StopCaptureCore();
        }
    }

    private byte[] StopCaptureCore()
    {
        WaveInEvent? waveIn;
        MemoryStream? buffer;
        ManualResetEventSlim? signal;

        lock (_gate)
        {
            waveIn = _waveIn;
            buffer = _buffer;
            signal = _stoppedSignal;
            if (waveIn is null)
            {
                return [];
            }
        }

        try
        {
            waveIn.StopRecording();
            signal?.Wait(millisecondsTimeout: 300);
            lock (_gate)
            {
                return buffer?.ToArray() ?? [];
            }
        }
        finally
        {
            waveIn.DataAvailable -= OnDataAvailable;
            waveIn.RecordingStopped -= OnRecordingStopped;
            waveIn.Dispose();
            lock (_gate)
            {
                _waveIn = null;
                _buffer = null;
                _stoppedSignal = null;
                signal?.Dispose();
                buffer?.Dispose();
            }
        }

    }

    public void CancelCapture()
    {
        _ = StopCapture();
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0)
        {
            return;
        }

        lock (_gate)
        {
            if (!ReferenceEquals(sender, _waveIn)) return;
            _buffer?.Write(e.Buffer, 0, e.BytesRecorded);
        }

        float dbLevel = AdaptiveNoiseFloor.ComputeDbLevel(e.Buffer.AsSpan(0, e.BytesRecorded));
        LevelUpdated?.Invoke(dbLevel);
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        lock (_gate)
        {
            if (ReferenceEquals(sender, _waveIn)) _stoppedSignal?.Set();
        }
    }

    public void Dispose()
    {
        CancelCapture();
    }
}
