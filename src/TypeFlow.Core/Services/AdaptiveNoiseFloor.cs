namespace TypeFlow.Core.Services;

/// <summary>
/// Tracks ambient background noise dynamically (fast fall, slow rise) and converts
/// linear PCM RMS to a perceptual dBFS scale [-55 dBFS .. -15 dBFS] -> [0..1].
/// Inspired by jarvis-main's NoiseFloor for smooth mic responsiveness on any PC.
/// </summary>
public sealed class AdaptiveNoiseFloor
{
    private const double FallTauSeconds = 0.05;
    private const double RiseTauSeconds = 4.0;
    private const double MinVoiceFloor = 0.20;
    private const double AboveFloorMargin = 0.25;
    private const double SpeechGateLevel = 0.15;

    private double _floor;
    private DateTimeOffset? _lastSampleAt;

    public double CurrentFloor => _floor;

    public static float ComputeDbLevel(ReadOnlySpan<byte> pcm16Bytes)
    {
        float rms = WavEncoder.ComputeRmsPcm16(pcm16Bytes);
        return RmsToDbLevel(rms);
    }

    public static float RmsToDbLevel(float rms)
    {
        double db = 20.0 * Math.Log10(Math.Max(rms, 1e-7));
        return (float)Math.Clamp((db + 55.0) / 40.0, 0.0, 1.0);
    }

    public void Reset()
    {
        _floor = 0;
        _lastSampleAt = null;
    }

    public bool UpdateAndCheckVoice(double dbLevel, DateTimeOffset now, out bool aboveSpeechGate)
    {
        aboveSpeechGate = dbLevel > SpeechGateLevel;

        if (_lastSampleAt is null)
        {
            _lastSampleAt = now;
            _floor = dbLevel;
            return dbLevel > MinVoiceFloor;
        }

        double dt = Math.Clamp((now - _lastSampleAt.Value).TotalSeconds, 0.0, 1.0);
        _lastSampleAt = now;

        bool isVoice = dbLevel > Math.Max(MinVoiceFloor, _floor + AboveFloorMargin);
        double tau = dbLevel < _floor ? FallTauSeconds : RiseTauSeconds;
        _floor += (dbLevel - _floor) * Math.Min(1.0, dt / tau);
        return isVoice;
    }
}
