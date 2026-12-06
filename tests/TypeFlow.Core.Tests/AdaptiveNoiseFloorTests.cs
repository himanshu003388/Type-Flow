using System.Buffers.Binary;
using TypeFlow.Core.Services;
using Xunit;

namespace TypeFlow.Core.Tests;

public sealed class AdaptiveNoiseFloorTests
{
    [Fact]
    public void RmsToDbLevel_ScalesLogarithmicallyWithinRange()
    {
        float silent = AdaptiveNoiseFloor.RmsToDbLevel(0f);
        float quietRoom = AdaptiveNoiseFloor.RmsToDbLevel(0.004f); // ~ -48 dBFS
        float speech = AdaptiveNoiseFloor.RmsToDbLevel(0.10f);     // -20 dBFS
        float loud = AdaptiveNoiseFloor.RmsToDbLevel(0.5f);        // -6 dBFS

        Assert.Equal(0f, silent);
        Assert.InRange(quietRoom, 0.10f, 0.30f);
        Assert.InRange(speech, 0.80f, 0.95f);
        Assert.Equal(1.0f, loud);
    }

    [Fact]
    public void UpdateAndCheckVoice_AdaptsToSteadyRoomNoiseAndDetectsSpeechSpike()
    {
        var floor = new AdaptiveNoiseFloor();
        var t0 = DateTimeOffset.UtcNow;

        // Steady fan noise at 0.25 over 6 seconds raises floor smoothly
        for (int i = 0; i <= 12; i++)
        {
            floor.UpdateAndCheckVoice(0.25, t0.AddSeconds(i * 0.5), out _);
        }

        Assert.InRange(floor.CurrentFloor, 0.20, 0.26);

        // Steady fan level should NOT count as speech once adapted
        bool fanIsVoice = floor.UpdateAndCheckVoice(0.26, t0.AddSeconds(6.5), out _);
        Assert.False(fanIsVoice);

        // Voice spike clearly above floor + 0.25 margin DOES count as speech
        bool spikeIsVoice = floor.UpdateAndCheckVoice(0.75, t0.AddSeconds(7.0), out bool aboveGate);
        Assert.True(spikeIsVoice);
        Assert.True(aboveGate);
    }

    [Fact]
    public void ComputeDbLevel_HandlesPcm16Buffer()
    {
        byte[] pcm = new byte[64];
        for (int i = 0; i < 32; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2, 2), 4000);
        }

        float db = AdaptiveNoiseFloor.ComputeDbLevel(pcm);
        Assert.InRange(db, 0.70f, 0.99f);
    }
}
