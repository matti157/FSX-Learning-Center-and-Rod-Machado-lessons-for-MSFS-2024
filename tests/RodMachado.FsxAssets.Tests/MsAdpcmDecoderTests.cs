using RodMachado.FsxAssets.Audio;

namespace RodMachado.FsxAssets.Tests;

public class MsAdpcmDecoderTests
{
    // One 12-byte MS ADPCM block: predictor 0 (coefficients 256/0), delta 16, sample1 100, sample2 50,
    // then five zero bytes = ten "no change" nibbles -> 2 + 10 samples.
    private static byte[] SyntheticAdpcm()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        short[] coefficients = [256, 0, 512, -256, 0, 0, 192, 64, 240, 0, 460, -208, 392, -232];
        var block = new byte[] { 0, 16, 0, 100, 0, 50, 0, 0, 0, 0, 0, 0 };
        w.Write("RIFF"u8); w.Write(0); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(50); w.Write((short)2); w.Write((short)1); w.Write(11025); w.Write(5512);
        w.Write((short)block.Length); w.Write((short)4); w.Write((short)32); w.Write((short)12); w.Write((short)7);
        foreach (var c in coefficients) w.Write(c);
        w.Write("data"u8); w.Write(block.Length); w.Write(block);
        w.Flush();
        return stream.ToArray();
    }

    [Fact]
    public void DecodesABlockToPcm()
    {
        var pcm = MsAdpcmDecoder.ToPcmWav(SyntheticAdpcm());

        Assert.Equal(1, BitConverter.ToInt16(pcm, 20));      // PCM
        Assert.Equal(16, BitConverter.ToInt16(pcm, 34));     // 16 bit
        Assert.Equal(11025, BitConverter.ToInt32(pcm, 24));
        Assert.Equal(12 * 2, BitConverter.ToInt32(pcm, 40)); // 12 samples
        Assert.Equal(50, BitConverter.ToInt16(pcm, 44));     // sample2 first
        Assert.Equal(100, BitConverter.ToInt16(pcm, 46));
        Assert.Equal(100, BitConverter.ToInt16(pcm, 48));    // zero nibble with coefficients 256/0 keeps the value
    }
}
