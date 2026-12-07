namespace RodMachado.FsxAssets.Audio;

/// <summary>
/// Converts the FSX lesson voice clips (Microsoft ADPCM, mono, 11025 Hz) to 16-bit PCM WAV,
/// the format every audio engine understands.
/// </summary>
public static class MsAdpcmDecoder
{
    private static readonly int[] Adaptation = [230, 230, 230, 230, 307, 409, 512, 614, 768, 614, 512, 409, 307, 230, 230, 230];

    public static void ConvertFile(string adpcmPath, string pcmPath) =>
        File.WriteAllBytes(pcmPath, ToPcmWav(File.ReadAllBytes(adpcmPath)));

    /// <summary>Returns a PCM WAV; a file that is already PCM is returned unchanged.</summary>
    public static byte[] ToPcmWav(byte[] wav)
    {
        if (wav.Length < 12 || BitConverter.ToUInt32(wav, 0) != 0x46464952 || BitConverter.ToUInt32(wav, 8) != 0x45564157)
            throw new InvalidDataException("Not a RIFF/WAVE file.");

        int format = 0, channels = 0, sampleRate = 0, blockAlign = 0, samplesPerBlock = 0;
        short[] coef1 = [], coef2 = [];
        ReadOnlySpan<byte> data = default;

        for (var pos = 12; pos + 8 <= wav.Length;)
        {
            var id = BitConverter.ToUInt32(wav, pos);
            var size = BitConverter.ToInt32(wav, pos + 4);
            var body = pos + 8;
            size = Math.Min(size, wav.Length - body);
            if (id == 0x20746D66) // "fmt "
            {
                format = BitConverter.ToUInt16(wav, body);
                channels = BitConverter.ToUInt16(wav, body + 2);
                sampleRate = BitConverter.ToInt32(wav, body + 4);
                blockAlign = BitConverter.ToUInt16(wav, body + 12);
                if (format == 2)
                {
                    samplesPerBlock = BitConverter.ToUInt16(wav, body + 18);
                    var count = BitConverter.ToUInt16(wav, body + 20);
                    coef1 = new short[count];
                    coef2 = new short[count];
                    for (var i = 0; i < count; i++)
                    {
                        coef1[i] = BitConverter.ToInt16(wav, body + 22 + i * 4);
                        coef2[i] = BitConverter.ToInt16(wav, body + 24 + i * 4);
                    }
                }
            }
            else if (id == 0x61746164) // "data"
                data = wav.AsSpan(body, size);
            pos = body + size + (size & 1);
        }

        if (format == 1) return wav;
        if (format != 2) throw new InvalidDataException($"Unsupported WAV format {format}.");
        if (channels != 1) throw new InvalidDataException("Only mono MS ADPCM is supported.");

        var samples = new List<short>(data.Length * 2);
        for (var block = 0; block + 7 <= data.Length; block += blockAlign)
        {
            var bytes = data.Slice(block, Math.Min(blockAlign, data.Length - block));
            int predictor = Math.Min((int)bytes[0], coef1.Length - 1);
            int delta = BitConverter.ToInt16(bytes.Slice(1, 2));
            int sample1 = BitConverter.ToInt16(bytes.Slice(3, 2));
            int sample2 = BitConverter.ToInt16(bytes.Slice(5, 2));
            samples.Add((short)sample2);
            samples.Add((short)sample1);
            var produced = 2;

            for (var i = 7; i < bytes.Length && produced < samplesPerBlock; i++)
            foreach (var nibble in new[] { bytes[i] >> 4, bytes[i] & 0x0F })
            {
                if (produced >= samplesPerBlock) break;
                var signed = nibble >= 8 ? nibble - 16 : nibble;
                var prediction = ((sample1 * coef1[predictor]) + (sample2 * coef2[predictor])) >> 8;
                var value = Math.Clamp(prediction + signed * delta, short.MinValue, short.MaxValue);
                sample2 = sample1;
                sample1 = value;
                delta = Math.Max(16, (Adaptation[nibble] * delta) >> 8);
                samples.Add((short)value);
                produced++;
            }
        }
        return PcmWav(samples, sampleRate);
    }

    private static byte[] PcmWav(List<short> samples, int sampleRate)
    {
        var dataBytes = samples.Count * 2;
        using var stream = new MemoryStream(44 + dataBytes);
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8); w.Write(36 + dataBytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(sampleRate); w.Write(sampleRate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(dataBytes);
        foreach (var s in samples) w.Write(s);
        w.Flush();
        return stream.ToArray();
    }
}
