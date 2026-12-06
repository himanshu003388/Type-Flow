using System.Buffers.Binary;
using System.IO;

namespace TypeFlow.Core.Services;

public static class WavEncoder
{
    public const int TargetSampleRate = 16000;
    public const int TargetChannels = 1;
    public const int TargetBitsPerSample = 16;

    public static byte[] EncodePcm16ToWav(ReadOnlySpan<byte> pcm16Bytes, int sampleRate = TargetSampleRate, short channels = TargetChannels)
    {
        int byteRate = sampleRate * channels * (TargetBitsPerSample / 8);
        short blockAlign = (short)(channels * (TargetBitsPerSample / 8));
        int dataSize = pcm16Bytes.Length;

        byte[] wav = new byte[44 + dataSize];
        Span<byte> header = wav.AsSpan(0, 44);

        // RIFF chunk
        "RIFF"u8.CopyTo(header[0..4]);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..8], 36 + dataSize);
        "WAVE"u8.CopyTo(header[8..12]);

        // fmt sub-chunk
        "fmt "u8.CopyTo(header[12..16]);
        BinaryPrimitives.WriteInt32LittleEndian(header[16..20], 16); // PCM subchunk size
        BinaryPrimitives.WriteInt16LittleEndian(header[20..22], 1);  // AudioFormat = 1 (PCM)
        BinaryPrimitives.WriteInt16LittleEndian(header[22..24], channels);
        BinaryPrimitives.WriteInt32LittleEndian(header[24..28], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(header[28..32], byteRate);
        BinaryPrimitives.WriteInt16LittleEndian(header[32..34], blockAlign);
        BinaryPrimitives.WriteInt16LittleEndian(header[34..36], TargetBitsPerSample);

        // data sub-chunk
        "data"u8.CopyTo(header[36..40]);
        BinaryPrimitives.WriteInt32LittleEndian(header[40..44], dataSize);

        pcm16Bytes.CopyTo(wav.AsSpan(44));
        return wav;
    }

    public static float ComputeRmsPcm16(ReadOnlySpan<byte> pcm16Bytes)
    {
        int sampleCount = pcm16Bytes.Length / 2;
        if (sampleCount == 0)
        {
            return 0f;
        }

        double sumSquares = 0;
        for (int i = 0; i < sampleCount * 2; i += 2)
        {
            short sample = BinaryPrimitives.ReadInt16LittleEndian(pcm16Bytes.Slice(i, 2));
            double normalized = sample / 32768.0;
            sumSquares += normalized * normalized;
        }

        return (float)Math.Sqrt(sumSquares / sampleCount);
    }

    public static float[] Pcm16BytesToNormalizedFloats(ReadOnlySpan<byte> pcm16Bytes)
    {
        int sampleCount = pcm16Bytes.Length / 2;
        float[] samples = new float[sampleCount];
        for (int i = 0; i < sampleCount; i++)
        {
            short sample = BinaryPrimitives.ReadInt16LittleEndian(pcm16Bytes.Slice(i * 2, 2));
            samples[i] = sample / 32768f;
        }

        return samples;
    }

    public static int ComputeDurationMs(int pcmByteCount, int sampleRate = TargetSampleRate, int channels = TargetChannels)
    {
        int bytesPerSecond = sampleRate * channels * (TargetBitsPerSample / 8);
        if (bytesPerSecond <= 0)
        {
            return 0;
        }

        return (int)Math.Round(pcmByteCount * 1000.0 / bytesPerSecond);
    }

    /// <summary>
    /// Trims leading and trailing dead air from 16-bit PCM while preserving padding
    /// around the first and last audible frames so soft consonants are not clipped.
    /// </summary>
    public static byte[] TrimLeadingTrailingSilence(
        byte[] pcm16Bytes,
        float silenceRmsThreshold = 0.004f,
        int paddingMs = 150,
        int sampleRate = TargetSampleRate,
        int channels = TargetChannels)
        => TrimLeadingTrailingSilence(pcm16Bytes, out _, silenceRmsThreshold, paddingMs, sampleRate, channels);

    internal static byte[] TrimLeadingTrailingSilence(
        byte[] pcm16Bytes,
        out int longestAudibleRunMs,
        float silenceRmsThreshold,
        int paddingMs,
        int sampleRate = TargetSampleRate,
        int channels = TargetChannels)
    {
        int blockAlign = Math.Max(2, channels * (TargetBitsPerSample / 8));
        int windowSamples = Math.Max(1, sampleRate * 20 / 1000); // 20 ms windows per channel
        longestAudibleRunMs = 0;
        if (silenceRmsThreshold <= 0f)
        {
            return pcm16Bytes;
        }

        int frameBytes = windowSamples * blockAlign;
        // Round up so the trailing partial frame is still examined; flooring here
        // dropped the last few milliseconds of audio when padding was small.
        int frameCount = (pcm16Bytes.Length + frameBytes - 1) / frameBytes;
        int firstActiveFrame = -1;
        int lastActiveFrame = -1;
        int audibleSamples = 0;

        for (int f = 0; f < frameCount; f++)
        {
            int offset = f * frameBytes;
            int length = Math.Min(frameBytes, pcm16Bytes.Length - offset);
            if (length < blockAlign)
            {
                break;
            }

            float rms = ComputeRmsPcm16(pcm16Bytes.AsSpan(offset, length));
            if (rms >= silenceRmsThreshold)
            {
                if (firstActiveFrame < 0)
                {
                    firstActiveFrame = f;
                }

                lastActiveFrame = f;
                audibleSamples += length / blockAlign;
                longestAudibleRunMs = Math.Max(longestAudibleRunMs, (int)(audibleSamples * 1000L / sampleRate));
            }
            else audibleSamples = 0;
        }

        if (firstActiveFrame < 0 || lastActiveFrame < firstActiveFrame)
        {
            return pcm16Bytes;
        }

        int padBytes = Math.Max(0, paddingMs) * sampleRate * blockAlign / 1000;
        padBytes -= padBytes % blockAlign;

        int startByte = Math.Max(0, firstActiveFrame * frameBytes - padBytes);
        int endByte = Math.Min(pcm16Bytes.Length, (lastActiveFrame + 1) * frameBytes + padBytes);
        endByte -= endByte % blockAlign;

        if (endByte <= startByte || endByte - startByte >= pcm16Bytes.Length * 0.9)
        {
            return pcm16Bytes;
        }

        return pcm16Bytes.AsSpan(startByte, endByte - startByte).ToArray();
    }
}
