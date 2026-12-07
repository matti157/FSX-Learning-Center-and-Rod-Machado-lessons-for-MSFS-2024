using RodMachado.FsxAssets.Audio;

namespace RodMachado.FsxAssets.Tests;

public class PcmResamplerTests
{
    private static byte[] Sine(int rate, double seconds, params double[] hz)
    {
        var frames = (int)(rate * seconds);
        var wav = new byte[44 + frames * 2];
        "RIFF"u8.CopyTo(wav); BitConverter.TryWriteBytes(wav.AsSpan(4), 36 + frames * 2); "WAVEfmt "u8.CopyTo(wav.AsSpan(8));
        BitConverter.TryWriteBytes(wav.AsSpan(16), 16); BitConverter.TryWriteBytes(wav.AsSpan(20), (short)1); BitConverter.TryWriteBytes(wav.AsSpan(22), (short)1);
        BitConverter.TryWriteBytes(wav.AsSpan(24), rate); BitConverter.TryWriteBytes(wav.AsSpan(28), rate * 2); BitConverter.TryWriteBytes(wav.AsSpan(32), (short)2);
        BitConverter.TryWriteBytes(wav.AsSpan(34), (short)16); "data"u8.CopyTo(wav.AsSpan(36)); BitConverter.TryWriteBytes(wav.AsSpan(40), frames * 2);
        for (var i = 0; i < frames; i++)
            BitConverter.TryWriteBytes(wav.AsSpan(44 + i * 2), (short)hz.Sum(f => 8000 * Math.Sin(2 * Math.PI * f * i / rate)));
        return wav;
    }

    private static double Amplitude(byte[] wav, double hz)
    {
        var rate = BitConverter.ToInt32(wav, 24);
        var n = (wav.Length - 44) / 2;
        double re = 0, im = 0;
        for (var i = 0; i < n; i++)
        {
            var s = BitConverter.ToInt16(wav, 44 + i * 2);
            re += s * Math.Cos(2 * Math.PI * hz * i / rate);
            im += s * Math.Sin(2 * Math.PI * hz * i / rate);
        }
        return 2 * Math.Sqrt(re * re + im * im) / n;
    }

    [Fact]
    public void TwentyTwoKilohertzBecomesElevenKeepingTheVoiceBand()
    {
        var wav = Sine(22050, 2, 440, 8000);
        var output = PcmResampler.Downsample(wav, 11025)!;
        Assert.Equal(11025, BitConverter.ToInt32(output, 24));
        Assert.Equal(22050, BitConverter.ToInt32(output, 28));
        Assert.InRange(WavLength.Seconds(output, output.Length)!.Value, 1.99, 2.01);
        Assert.InRange(Amplitude(output, 440), 7600, 8400);   // voice band kept
        Assert.True(Amplitude(output, 11025 - 8000) < 400);   // 8 kHz above the new Nyquist: filtered, no alias at 3 kHz
    }

    [Fact]
    public void OnlyIntegerRatiosOfPcm16()
    {
        Assert.Null(PcmResampler.Downsample(Sine(22050, 0.1, 440), 16000));
        Assert.Null(PcmResampler.Downsample(Sine(11025, 0.1, 440), 11025));
        Assert.Null(PcmResampler.Downsample(Sine(11025, 0.1, 440), 22050));
    }

    /// <summary>The real FS2002 clips (FS2002_ROOT): decoded and brought to 11 kHz with the same length.</summary>
    [Fact]
    public void TheFs2002ClipsGoTo11Kilohertz()
    {
        if (Environment.GetEnvironmentVariable("FS2002_ROOT") is not { } fs2002) return;
        var sounds = FsxInstallation.ResolveFolderCaseInsensitive(fs2002, Path.Combine("sound", "lessons"))!;
        foreach (var file in Directory.EnumerateFiles(sounds, "*.wav"))
        {
            var pcm = MsAdpcmDecoder.ToPcmWav(File.ReadAllBytes(file));
            var output = PcmResampler.Downsample(pcm, 11025)!;
            Assert.Equal(11025, BitConverter.ToInt32(output, 24));
            Assert.InRange(WavLength.Seconds(output, output.Length)!.Value, WavLength.Seconds(file)!.Value - 0.1, WavLength.Seconds(file)!.Value + 0.1);
        }
    }
}
