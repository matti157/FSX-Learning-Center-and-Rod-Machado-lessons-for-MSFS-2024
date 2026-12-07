namespace RodMachado.FsxAssets.Tests;

public class FsxLocatorTests
{
    [Fact]
    public void ReadsTheSteamLibraryFolders()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0"
                {
                    "path"		"C:\\Program Files (x86)\\Steam"
                    "apps" { "314160" "1234" }
                }
                "1"
                {
                    "path"		"D:\\SteamLibrary"
                }
            }
            """;
        Assert.Equal([@"C:\Program Files (x86)\Steam", @"D:\SteamLibrary"], FsxLocator.ParseLibraryFolders(vdf).ToArray());
    }

    [Fact]
    public void TheRememberedFolderComesFirstAndAnInvalidOneIsSkipped()
    {
        var root = Path.Combine(Path.GetTempPath(), "rml-fsx-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(root, FsxLocator.Candidates(root + Path.DirectorySeparatorChar)[0]);
            Directory.CreateDirectory(root);
            Assert.Null(FsxInstallation.TryOpen(root, out _));
            foreach (var folder in FsxInstallation.RequiredFolders) Directory.CreateDirectory(Path.Combine(root, folder));
            Assert.Equal(Path.GetFullPath(root), FsxLocator.Find(root)!.Root);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void ASteamLibraryFolderIsSteam()
    {
        Assert.True(FsxLocator.IsSteamFolder(@"D:\SteamLibrary\steamapps\common\FSX"));
        Assert.True(FsxLocator.IsSteamFolder("C:/Program Files (x86)/Steam/steamapps/common/FSX"));
        Assert.False(FsxLocator.IsSteamFolder(@"C:\Program Files (x86)\Microsoft Games\Microsoft Flight Simulator X"));
    }

    [Fact]
    public void ARegistryPathWithANullCharacterIsCutThere()
    {
        Assert.Equal(@"C:\FSX\", FsxLocator.Text("C:\\FSX\\\0garbage"));
        Assert.Null(FsxLocator.Text("\0"));
        Assert.Null(FsxLocator.Text(42));
        Assert.Null(FsxInstallation.TryOpen("C:\\FSX\0", out _));
    }
}
