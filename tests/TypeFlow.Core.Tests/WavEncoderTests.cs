using System.Buffers.Binary;
using System.Text;
using TypeFlow.Core.Services;
using Xunit;

namespace TypeFlow.Core.Tests;

public sealed class WavEncoderTests
{
    [Fact]
    public void EncodePcm16ToWav_ProducesValidHeaderAndPayload()
    {
        byte[] pcm = new byte[3200]; // 100ms at 16kHz mono 16-bit
        BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(0, 2), 16384);

        byte[] wav = WavEncoder.EncodePcm16ToWav(pcm);

        Assert.Equal(44 + pcm.Length, wav.Length);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal(36 + pcm.Length, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4, 4)));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal("fmt ", Encoding.ASCII.GetString(wav, 12, 4));
        Assert.Equal(16, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(16, 4)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20, 2)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22, 2)));
        Assert.Equal(16000, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24, 4)));
        Assert.Equal(32000, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(28, 4)));
        Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));
        Assert.Equal(pcm.Length, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40, 4)));
        Assert.Equal(16384, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(44, 2)));
    }

    [Fact]
    public void ComputeRmsAndDuration_WorkAsExpected()
    {
        byte[] silent = new byte[32000];
        Assert.Equal(0f, WavEncoder.ComputeRmsPcm16(silent));
        Assert.Equal(1000, WavEncoder.ComputeDurationMs(silent.Length));

        byte[] loud = new byte[4];
        BinaryPrimitives.WriteInt16LittleEndian(loud.AsSpan(0, 2), 16384);
        BinaryPrimitives.WriteInt16LittleEndian(loud.AsSpan(2, 2), -16384);
        float rms = WavEncoder.ComputeRmsPcm16(loud);
        Assert.InRange(rms, 0.49f, 0.51f);
    }

    [Fact]
    public void Pcm16BytesToNormalizedFloats_ScalesCorrectly()
    {
        byte[] pcm = new byte[4];
        BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(0, 2), 16384);
        BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(2, 2), -32768);

        float[] floats = WavEncoder.Pcm16BytesToNormalizedFloats(pcm);

        Assert.Equal(2, floats.Length);
        Assert.InRange(floats[0], 0.499f, 0.501f);
        Assert.InRange(floats[1], -1.001f, -0.999f);
    }

    [Fact]
    public void TrimLeadingTrailingSilence_RemovesDeadAirWhileKeepingPadding()
    {
        int sr = WavEncoder.TargetSampleRate;
        int leadSilenceBytes = sr * 1 * 2;   // 1000ms silence
        int speechBytes = sr / 2 * 2;        // 500ms loud speech
        int tailSilenceBytes = sr * 1 * 2;   // 1000ms silence
        byte[] pcm = new byte[leadSilenceBytes + speechBytes + tailSilenceBytes];

        for (int i = 0; i < speechBytes / 2; i++)
        {
            short v = (short)(Math.Sin(i * 0.2) * 12000);
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(leadSilenceBytes + i * 2, 2), v);
        }

        byte[] trimmed = WavEncoder.TrimLeadingTrailingSilence(pcm, silenceRmsThreshold: 0.01f, paddingMs: 120);

        Assert.True(trimmed.Length < pcm.Length / 2, $"Expected significant trim, got {trimmed.Length} / {pcm.Length}");
        Assert.True(trimmed.Length > speechBytes, "Expected safety padding around speech edges.");
        Assert.True(WavEncoder.ComputeRmsPcm16(trimmed) > 0.1f);
    }

    [Fact]
    public void TrimLeadingTrailingSilence_ReturnsOriginalWhenSilent()
    {
        byte[] silent = new byte[WavEncoder.TargetSampleRate * 2]; // 1000ms zero PCM
        byte[] trimmed = WavEncoder.TrimLeadingTrailingSilence(silent, silenceRmsThreshold: 0.005f, paddingMs: 120);
        Assert.Same(silent, trimmed);
    }
}
