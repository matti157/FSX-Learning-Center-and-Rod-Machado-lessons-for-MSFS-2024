using RodMachado.FsxAssets;

namespace RodMachado.FsxAssets.Tests;

public sealed class FsxInstallationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("fsx-test-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void TryOpen_SucceedsWhenAllLessonFoldersExist()
    {
        foreach (var folder in FsxInstallation.RequiredFolders)
            Directory.CreateDirectory(Path.Combine(_root, folder));

        var fsx = FsxInstallation.TryOpen(_root, out var missing);

        Assert.NotNull(fsx);
        Assert.Empty(missing);
        Assert.Equal(Path.Combine(_root, "sound", "lessons"), fsx.LessonSoundsFolder);
    }

    [Fact]
    public void TryOpen_ReportsMissingFolders()
    {
        Directory.CreateDirectory(Path.Combine(_root, "lessons"));

        var fsx = FsxInstallation.TryOpen(_root, out var missing);

        Assert.Null(fsx);
        Assert.Contains(Path.Combine("sound", "lessons"), missing);
        Assert.DoesNotContain("lessons", missing);
    }

    [Fact]
    public void Fs2002FillsOnlyTheClipsFsxLacks()
    {
        foreach (var folder in FsxInstallation.RequiredFolders)
            Directory.CreateDirectory(Path.Combine(_root, folder));
        WriteWav(Path.Combine(_root, "sound", "lessons", "S3-60.wav"), 2);
        WriteWav(Path.Combine(_root, "sound", "lessons", "S3-61.wav"), 2);   // an FSX that has it: kept
        var fs2002 = Path.Combine(_root, "FS2002");
        var sounds = Path.Combine(fs2002, "Sound", "Lessons");
        Directory.CreateDirectory(sounds);
        foreach (var name in new[] { "s3-60", "s3-61", "s3-62", "s5-15", "s9-99" }) WriteWav(Path.Combine(sounds, name + ".wav"), 3);
        File.WriteAllText(Path.Combine(sounds, "s3-63.wav"), "not a wav");

        var fsx = FsxInstallation.TryOpen(_root, out _)!;
        var added = fsx.AddFs2002Clips(fs2002);

        Assert.Equal(["s3-62", "s5-15"], added.Select(Path.GetFileNameWithoutExtension));
        Assert.Empty(fsx.AddFs2002Clips(fs2002));   // twice: nothing new
        Assert.Equal(4, fsx.VoiceClips().Count());
        Assert.Empty(fsx.AddFs2002Clips(Path.Combine(_root, "nothing")));

        // the lengths for the instructor include the FS2002 clips
        var copy = Path.Combine(_root, "copy");
        FsxLocalCopy.Create(fsx, copy);
        var durations = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, double>>(
            File.ReadAllText(Path.Combine(copy, "sound", "lessons", FsxLocalCopy.DurationsFile)))!;
        Assert.Equal(2, durations["S3-61"]);
        Assert.Equal(3, durations["s3-62"]);
        Assert.Equal(3, durations["s5-15"]);
        Assert.False(durations.ContainsKey("s9-99"));
    }

    /// <summary>The real FS2002 clips (FS2002_ROOT, a folder with sound\lessons): 22 kHz MS ADPCM, decoded to PCM.</summary>
    [Fact]
    public void TheFs2002ClipsDecode()
    {
        if (Environment.GetEnvironmentVariable("FS2002_ROOT") is not { } fs2002) return;
        var sounds = FsxInstallation.ResolveFolderCaseInsensitive(fs2002, Path.Combine("sound", "lessons"))!;
        foreach (var file in Directory.EnumerateFiles(sounds, "*.wav"))
        {
            var pcm = Audio.MsAdpcmDecoder.ToPcmWav(File.ReadAllBytes(file));
            Assert.Equal(1, BitConverter.ToInt16(pcm, 20));
            var seconds = WavLength.Seconds(pcm, pcm.Length)!.Value;
            Assert.InRange(seconds, WavLength.Seconds(file)!.Value - 0.1, WavLength.Seconds(file)!.Value + 0.1);
            var samples = Enumerable.Range(0, (pcm.Length - 44) / 2).Select(i => (double)BitConverter.ToInt16(pcm, 44 + i * 2)).ToArray();
            var rms = Math.Sqrt(samples.Average(x => x * x));
            Assert.InRange(rms, 200, 15000);   // a voice, not silence nor noise
        }
    }

    private static void WriteWav(string path, int seconds)
    {
        const int rate = 1000;
        var data = new byte[rate * 2 * seconds];
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + data.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(data.Length); w.Write(data);
    }
}
