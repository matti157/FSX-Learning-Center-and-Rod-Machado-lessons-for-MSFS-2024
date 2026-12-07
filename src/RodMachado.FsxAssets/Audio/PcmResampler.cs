namespace RodMachado.FsxAssets.Audio;

/// <summary>
/// Brings a 16-bit PCM WAV down to a lower sample rate that divides it (22,050 → 11,025 Hz). The clips of Rod taken from
/// FS2002 are 22 kHz, every FSX clip is 11 kHz: in MSFS 2024 the 22 kHz ones were not heard (Student 3, 1/12/2026), so
/// they are brought to the rate of the FSX ones. Low-pass first (windowed sinc at the new Nyquist), then decimation.
/// </summary>
public static class PcmResampler
{
    /// <summary>Sample rate of a PCM WAV (0 if it is not one).</summary>
    public static int SampleRate(string wavPath)
    {
        using var reader = new BinaryReader(File.OpenRead(wavPath));
        if (reader.BaseStream.Length < 44) return 0;
        reader.BaseStream.Position = 24;
        return reader.ReadInt32();
    }

    /// <summary>Rewrites the file at <paramref name="targetRate"/> when its rate is an integer multiple of it; false otherwise.</summary>
    public static bool DownsampleFile(string wavPath, int targetRate)
    {
        var bytes = File.ReadAllBytes(wavPath);
        if (Downsample(bytes, targetRate) is not { } result) return false;
        File.WriteAllBytes(wavPath, result);
        return true;
    }

    /// <summary>Mono or stereo 16-bit PCM WAV (as MsAdpcmDecoder writes it) at a lower rate; null when not possible.</summary>
    public static byte[]? Downsample(byte[] wav, int targetRate)
    {
        if (wav.Length < 44 || BitConverter.ToInt16(wav, 20) != 1 || BitConverter.ToInt16(wav, 34) != 16) return null;
        var channels = BitConverter.ToInt16(wav, 22);
        var rate = BitConverter.ToInt32(wav, 24);
        if (targetRate <= 0 || rate <= targetRate || rate % targetRate != 0) return null;
        var factor = rate / targetRate;
        var (dataStart, dataLength) = DataChunk(wav);
        if (dataStart < 0) return null;
        var frames = dataLength / (2 * channels);

        // windowed sinc low-pass at the new Nyquist (cutoff 0.45 of the new rate, Blackman window)
        const int half = 32;
        var taps = new double[2 * half + 1];
        var cutoff = 0.45 / factor;
        for (var i = -half; i <= half; i++)
        {
            var sinc = i == 0 ? 2 * cutoff : Math.Sin(2 * Math.PI * cutoff * i) / (Math.PI * i);
            var n = i + half;
            var window = 0.42 - 0.5 * Math.Cos(2 * Math.PI * n / (2 * half)) + 0.08 * Math.Cos(4 * Math.PI * n / (2 * half));
            taps[n] = sinc * window;
        }
        var sum = taps.Sum();
        for (var i = 0; i < taps.Length; i++) taps[i] /= sum;

        var outFrames = frames / factor;
        var output = new byte[44 + outFrames * 2 * channels];
        for (var f = 0; f < outFrames; f++)
            for (var c = 0; c < channels; c++)
            {
                var centre = f * factor;
                var acc = 0.0;
                for (var k = -half; k <= half; k++)
                {
                    var s = Math.Clamp(centre + k, 0, frames - 1);
                    acc += taps[k + half] * BitConverter.ToInt16(wav, dataStart + (s * channels + c) * 2);
                }
                BitConverter.TryWriteBytes(output.AsSpan(44 + (f * channels + c) * 2), (short)Math.Clamp(Math.Round(acc), short.MinValue, short.MaxValue));
            }

        // canonical 44-byte header
        var dataBytes = outFrames * 2 * channels;
        "RIFF"u8.CopyTo(output.AsSpan(0));
        BitConverter.TryWriteBytes(output.AsSpan(4), 36 + dataBytes);
        "WAVEfmt "u8.CopyTo(output.AsSpan(8));
        BitConverter.TryWriteBytes(output.AsSpan(16), 16);
        BitConverter.TryWriteBytes(output.AsSpan(20), (short)1);
        BitConverter.TryWriteBytes(output.AsSpan(22), channels);
        BitConverter.TryWriteBytes(output.AsSpan(24), targetRate);
        BitConverter.TryWriteBytes(output.AsSpan(28), targetRate * 2 * channels);
        BitConverter.TryWriteBytes(output.AsSpan(32), (short)(2 * channels));
        BitConverter.TryWriteBytes(output.AsSpan(34), (short)16);
        "data"u8.CopyTo(output.AsSpan(36));
        BitConverter.TryWriteBytes(output.AsSpan(40), dataBytes);
        return output;
    }

    private static (int Start, int Length) DataChunk(byte[] wav)
    {
        var position = 12;
        while (position + 8 <= wav.Length)
        {
            var id = System.Text.Encoding.ASCII.GetString(wav, position, 4);
            var size = BitConverter.ToInt32(wav, position + 4);
            if (id == "data") return (position + 8, Math.Min(size, wav.Length - position - 8));
            position += 8 + size + (size & 1);
        }
        return (-1, 0);
    }
}
