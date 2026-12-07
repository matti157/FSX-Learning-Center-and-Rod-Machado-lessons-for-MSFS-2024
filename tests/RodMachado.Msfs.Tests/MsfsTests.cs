using RodMachado.Msfs;

namespace RodMachado.Msfs.Tests;

public class ActionParamsTests
{
    [Fact]
    public void PacksValuesWithoutPadding_AsInTheSdkExample()
    {
        // FocusInstrumentAction example: bool, float, bool, string[256], string[256]
        var bytes = new ActionParams().Bool(true).Float(2.5f).Bool(false).String("YOKE").String("").ToArray();

        Assert.Equal(1 + 4 + 1 + 256 + 256, bytes.Length);
        Assert.Equal(1, bytes[0]);
        Assert.Equal(2.5f, BitConverter.ToSingle(bytes, 1));
        Assert.Equal(0, bytes[5]);
        Assert.Equal((byte)'Y', bytes[6]);
        Assert.Equal(0, bytes[6 + 4]); // zero-terminated
    }

    [Fact]
    public void RejectsStringsThatDoNotFitIn256Bytes() =>
        Assert.Throws<ArgumentException>(() => new ActionParams().String(new string('x', 256)));

    [Fact]
    public void EveryDialogLayoutBuildsParameters()
    {
        foreach (var layout in DialogLayout.All)
            Assert.NotEmpty(layout.Build("text", "p1-1.wav", "pkg"));
    }
}

public class MsfsInstallationTests
{
    [Fact]
    public void ParsesInstalledPackagesPathFromUserCfg()
    {
        const string userCfg = "Version 1\r\nInstalledPackagesPath \"D:\\MSFS 2024\\Packages\"\r\n";

        Assert.Equal(@"D:\MSFS 2024\Packages", MsfsInstallation.ParseInstalledPackagesPath(userCfg));
    }

    [Fact]
    public void ReturnsNullWhenPathIsMissing() =>
        Assert.Null(MsfsInstallation.ParseInstalledPackagesPath("Version 1\n"));

    /// <summary>MSFS 2024 only (22/11): Community2024, never the Community folder that MSFS 2020 reads too.</summary>
    [Fact]
    public void TheModGoesInCommunity2024Only()
    {
        var msfs = new MsfsInstallation("Microsoft Store", "cfg", Path.Combine("D:", "MSFS 2024", "Packages"));
        Assert.Equal(Path.Combine("D:", "MSFS 2024", "Packages", "Community2024"), msfs.CommunityFolder);
        Assert.Equal(Path.Combine("D:", "MSFS 2024", "Packages", "Community"), msfs.SharedCommunityFolder);
        Assert.Null(MsfsInstallation.FolderProblem(msfs.CommunityFolder));
        Assert.NotNull(MsfsInstallation.FolderProblem(msfs.SharedCommunityFolder));
        Assert.NotNull(MsfsInstallation.FolderProblem(msfs.SharedCommunityFolder + Path.DirectorySeparatorChar));
        Assert.NotNull(MsfsInstallation.FolderProblem(Path.Combine("E:", "Sims", "COMMUNITY")));
        Assert.NotNull(MsfsInstallation.FolderProblem(Path.Combine("E:", "Sims", "MyAddons")));
        Assert.Null(MsfsInstallation.FolderProblem(Path.Combine("E:", "Sims", "community2024")));
        // the packages folder of an MSFS 2020 alone: refused; shared with MSFS 2024: Community2024 is fine
        var old = Path.Combine("E:", "MSFS2020");
        Assert.NotNull(MsfsInstallation.FolderProblem(Path.Combine(old, "Community2024"), [old], []));
        Assert.Null(MsfsInstallation.FolderProblem(Path.Combine(old, "Community2024"), [old], [old]));
        Assert.True(MsfsInstallation.SameFolder(Path.Combine("D:", "Pkg") + Path.DirectorySeparatorChar, Path.Combine("D:", "pkg")));
    }

    [Fact]
    public void FindsTheLessonAircraftByTheirPackageFolders()
    {
        var packages = Path.Combine(Path.GetTempPath(), "rml-pkg-" + Guid.NewGuid().ToString("N"));
        try
        {
            // nothing to read: no conclusion
            Assert.All(MsfsInstallation.OwnedAircraft([packages]).Values, Assert.Null);

            // a Standard edition: the G1000 C172 and the 737 MAX; the AI traffic packages do not count
            Directory.CreateDirectory(Path.Combine(packages, "StreamedPackages", "fs24-asobo-aircraft-c172sp-as1000"));
            Directory.CreateDirectory(Path.Combine(packages, "StreamedPackages", "fs24-asobo-aircraft-b737max"));
            Directory.CreateDirectory(Path.Combine(packages, "StreamedPackages", "fs24-asobo-passiveaircraft-baron58family"));
            Directory.CreateDirectory(Path.Combine(packages, "Official2024", "OneStore", "fs24-asobo-passiveaircraft-c172family"));
            var standard = MsfsInstallation.OwnedAircraft([packages]);
            Assert.Equal(false, standard["C172"]);
            Assert.Equal(true, standard["C172G1000"]);
            Assert.Equal(false, standard["BaronG58"]);
            Assert.Equal(true, standard["B737Max8"]);

            // the Classic bought on the Marketplace (Official2024\<store>\<package>) counts too
            Directory.CreateDirectory(Path.Combine(packages, "Official2024", "OneStore", "fs24-asobo-aircraft-c172sp-classic"));
            Assert.Equal(true, MsfsInstallation.OwnedAircraft([packages, Path.Combine(packages, "missing")])["C172"]);
        }
        finally
        {
            if (Directory.Exists(packages)) Directory.Delete(packages, true);
        }
    }
}
