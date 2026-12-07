using System.Text.Json;
using RodMachado.FsxAssets;

namespace RodMachado.FsxAssets.Tests;

public sealed class CommunityPackageWriterTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("pkg-test-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void WritesLayoutWithEveryFile_AndManifest()
    {
        var source = Path.Combine(_root, "clip.wav");
        File.WriteAllBytes(source, new byte[123]);
        var writer = new CommunityPackageWriter(Path.Combine(_root, "pkg"));

        writer.AddFile(source, "sound/lessons/p1-1.wav");
        writer.WriteMetadata("Test", "0.1.0");

        using var layout = JsonDocument.Parse(File.ReadAllText(Path.Combine(writer.PackageFolder, "layout.json")));
        var entry = Assert.Single(layout.RootElement.GetProperty("content").EnumerateArray());
        Assert.Equal("sound/lessons/p1-1.wav", entry.GetProperty("path").GetString());
        Assert.Equal(123, entry.GetProperty("size").GetInt64());

        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(writer.PackageFolder, "manifest.json")));
        Assert.Equal("00000000000000000123", manifest.RootElement.GetProperty("total_package_size").GetString());
    }
}
