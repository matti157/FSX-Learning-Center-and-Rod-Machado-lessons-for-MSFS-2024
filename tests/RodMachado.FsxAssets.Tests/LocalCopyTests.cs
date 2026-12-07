using RodMachado.FsxAssets;

namespace RodMachado.FsxAssets.Tests;

/// <summary>Local copy of the FSX files (the mod works without FSX).</summary>
public class LocalCopyTests
{
    [Fact]
    public void WavLength_FromTheHeader()
    {
        // PCM 8 kHz mono 16 bit: 16000 bytes per second, 24000 bytes of data = 1.5 s
        var header = new List<byte>();
        void Add(string s) => header.AddRange(System.Text.Encoding.ASCII.GetBytes(s));
        void Int(int v) => header.AddRange(BitConverter.GetBytes(v));
        void Short(short v) => header.AddRange(BitConverter.GetBytes(v));
        Add("RIFF"); Int(36 + 24000); Add("WAVE");
        Add("fmt "); Int(16); Short(1); Short(1); Int(8000); Int(16000); Short(2); Short(16);
        Add("data"); Int(24000);
        Assert.Equal(1.5, WavLength.Seconds([.. header], header.Count + 24000)!.Value, 3);
    }

    [Fact]
    public void LocalCopy_IsCompleteOnlyWithTheMarker()
    {
        var folder = Path.Combine(Path.GetTempPath(), "rml-copy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "lessons"));
        Assert.False(FsxLocalCopy.IsComplete(folder));
        File.WriteAllText(Path.Combine(folder, FsxLocalCopy.MarkerFile), "x");
        Assert.True(FsxLocalCopy.IsComplete(folder));
        Directory.Delete(folder, true);
    }

    /// <summary>The folders of FSX are copied, found whatever their case (FSWeb, Scenery\\Base: 20/11 the installer found none).</summary>
    [Fact]
    public void LocalCopy_CopiesTheFoldersWhateverTheirCase()
    {
        var fsxRoot = Path.Combine(Path.GetTempPath(), "rml-fsx-" + Guid.NewGuid().ToString("N"));
        foreach (var folder in FsxInstallation.RequiredFolders) Directory.CreateDirectory(Path.Combine(fsxRoot, folder));
        void Write(string relative, string text)
        {
            var path = Path.Combine(fsxRoot, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        Write(Path.Combine("lessons", "Student", "lesson 1.abl"), "x");
        Write(Path.Combine("script", "lib", "stdLib.abl"), "x");
        Write(Path.Combine("messages", "msg.xml"), "x");
        Write(Path.Combine("FSWeb", "Lessons", "Student", "Studentlessons01.htm"), "x");
        Write(Path.Combine("Scenery", "Base", "Scenery", "MAGDEC.BGL"), "x");
        var fsx = FsxInstallation.TryOpen(fsxRoot, out var missing)!;
        Assert.Empty(missing);
        var target = Path.Combine(Path.GetTempPath(), "rml-copy-" + Guid.NewGuid().ToString("N"));
        var log = new List<string>();
        var files = FsxLocalCopy.Create(fsx, target, log.Add);
        Assert.DoesNotContain(log, l => l.Contains("not found"));
        Assert.Equal(5, files);
        Assert.True(File.Exists(Path.Combine(target, "lessons", "Student", "lesson 1.abl")));
        Assert.True(File.Exists(Path.Combine(target, "FSWeb", "Lessons", "Student", "Studentlessons01.htm")));
        Assert.True(File.Exists(Path.Combine(target, "scenery", "BASE", "Scenery", "magdec.bgl")));
        Assert.True(FsxLocalCopy.IsComplete(target));
        Directory.Delete(fsxRoot, true);
        Directory.Delete(target, true);
    }
}
