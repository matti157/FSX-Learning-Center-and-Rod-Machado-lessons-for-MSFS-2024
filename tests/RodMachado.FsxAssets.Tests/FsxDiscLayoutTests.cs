using RodMachado.FsxAssets.Disc;

namespace RodMachado.FsxAssets.Tests;

/// <summary>The MSI of the FSX disc says where each file of the cabs goes (mappa-dvd-fsx-cab.md).</summary>
public class FsxDiscLayoutTests
{
    private static readonly FsxDiscLayout.DirectoryRow[] Dirs =
    [
        new("TARGETDIR", null, "SourceDir"),
        new("ProgramFilesFolder", "TARGETDIR", "."),
        new("MSGAMES", "ProgramFilesFolder", "MICROS~1|Microsoft Games"),
        new("INSTALLDIR", "MSGAMES", "MICROS~2|Microsoft Flight Simulator X"),
        new("LESSONS", "INSTALLDIR", "Lessons"),
        new("STUDENT", "LESSONS", "student"),
        new("SCRIPT", "INSTALLDIR", "script"),
        new("LIB", "SCRIPT", "lib"),
        new("SOUND", "INSTALLDIR", "sound"),
        new("SOUNDLESSONS", "SOUND", "lessons"),
        new("FSWEB", "INSTALLDIR", "FSWeb"),
        new("SCENERY", "INSTALLDIR", "Scenery"),
        new("BASE", "SCENERY", "BASE"),
        new("BASESCN", "BASE", "Scenery"),
        new("TEXTURE", "INSTALLDIR", "Texture"),
    ];

    private static readonly Dictionary<string, string> Components = new()
    {
        ["cStudent"] = "STUDENT", ["cLib"] = "LIB", ["cVoices"] = "SOUNDLESSONS", ["cWeb"] = "FSWEB", ["cScn"] = "BASESCN", ["cTex"] = "TEXTURE",
    };

    private static readonly FsxDiscLayout.MediaRow[] Media = [new(1, 0, null), new(2, 100, "D1Feat~6.cab"), new(3, 200, "D1Feat~8.cab"), new(4, 300, "D1Fea~10.cab")];

    [Fact]
    public void TheDiscFilesGoUnderTheFsxFolderAndOnlyWhatTheLessonsNeed()
    {
        FsxDiscLayout.FileRow[] files =
        [
            new("abl1", "cStudent", "STUDEN~1.ABL|StudentLesson01.abl", 150),
            new("lib1", "cLib", "STDCHK~1.ABL|stdChkTolerances.abl", 160),
            new("wav1", "cVoices", "s1_01.wav", 50),
            new("web1", "cWeb", "index.htm", 170),
            new("magdec", "cScn", "magdec.bgl", 250),
            new("other", "cScn", "other.bgl", 260),
            new("tex", "cTex", "a.bmp", 270),
        ];
        var wanted = FsxDiscLayout.Wanted(files, Components, Dirs, Media).ToDictionary(f => f.Key);
        Assert.Equal(Path.Combine("Lessons", "student", "StudentLesson01.abl"), wanted["abl1"].RelativePath);
        Assert.Equal("D1Feat~8.cab", wanted["abl1"].Cabinet);
        Assert.Equal(Path.Combine("script", "lib", "stdChkTolerances.abl"), wanted["lib1"].RelativePath);
        Assert.Equal(Path.Combine("sound", "lessons", "s1_01.wav"), wanted["wav1"].RelativePath);
        Assert.Equal("D1Feat~6.cab", wanted["wav1"].Cabinet);
        Assert.Equal(Path.Combine("FSWeb", "index.htm"), wanted["web1"].RelativePath);
        Assert.Equal(Path.Combine("Scenery", "BASE", "Scenery", "magdec.bgl"), wanted["magdec"].RelativePath);
        Assert.Equal("D1Fea~10.cab", wanted["magdec"].Cabinet);
        Assert.False(wanted.ContainsKey("other"));
        Assert.False(wanted.ContainsKey("tex"));
        Assert.True(FsxDiscLayout.HasLessons(wanted.Values));
    }

    [Fact]
    public void AnAccelerationDiscOnlyAddsToTheLessons()
    {
        // Acceleration (FSXX.msi): FSWeb and charts\Lessons, no script\lib
        FsxDiscLayout.DirectoryRow[] dirs =
        [
            new("TARGETDIR", null, "SourceDir"), new("INSTALLDIR", "TARGETDIR", "FSX:."), new("FSWEB", "INSTALLDIR", "FSWeb"),
            new("CHARTS", "INSTALLDIR", "charts"), new("CHARTSLESSONS", "CHARTS", "Lessons"),
        ];
        var components = new Dictionary<string, string> { ["w"] = "FSWEB", ["c"] = "CHARTSLESSONS" };
        var wanted = FsxDiscLayout.Wanted([new("k1", "w", "page.htm", 1), new("k2", "c", "KBFI_ILS_13R.gif", 2)], components, dirs,
            [new FsxDiscLayout.MediaRow(1, 10, "product.cab")]);
        Assert.Equal([Path.Combine("FSWeb", "page.htm"), Path.Combine("charts", "Lessons", "KBFI_ILS_13R.gif")], wanted.Select(w => w.RelativePath));
        Assert.False(FsxDiscLayout.HasLessons(wanted));
        Assert.Equal("Lessons", FsxDiscLayout.TargetName("LESSON~1|Lessons"));
        Assert.Equal("FSX", FsxDiscLayout.TargetName("FSX:."));
    }

    /// <summary>A disc image is read directly, without mounting it (5/12): names at the root and temporary copies.</summary>
    [Fact]
    public void ADiscImageIsReadWithoutMountingIt()
    {
        var iso = Path.Combine(Path.GetTempPath(), "rml-udf-" + Guid.NewGuid().ToString("N") + ".iso");
        using (var gz = new System.IO.Compression.GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "udf-disc.iso.gz")),
                   System.IO.Compression.CompressionMode.Decompress))
        using (var file = File.Create(iso))
            gz.CopyTo(file);
        try
        {
            string copy;
            using (var disc = new IsoFiles(iso))
            {
                Assert.Equal(["D1Feat~8.cab", "Microsoft Flight Simulator X.msi"], disc.RootFiles().Order().ToArray());
                copy = disc.LocalPath("d1feat~8.CAB");
                Assert.Equal("cabdata", File.ReadAllText(copy));
                disc.Release(copy);
                Assert.False(File.Exists(copy));
                copy = disc.LocalPath("Microsoft Flight Simulator X.msi");
            }
            Assert.False(File.Exists(copy));   // closing the image removes its copies
            Assert.Throws<InvalidDataException>(() => new IsoFiles(Path.Combine(AppContext.BaseDirectory, "Data", "udf-disc.iso.gz")));
        }
        finally { File.Delete(iso); }
    }

    /// <summary>Acceleration's product.cab gives read-only files (5/12: "Access to the path … is denied").</summary>
    [Fact]
    public void AFolderWithReadOnlyFilesIsDeleted()
    {
        var folder = Path.Combine(Path.GetTempPath(), "rml-ro-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        var file = Path.Combine(folder, "sub", "Categories_FSXXCategories.xml");
        File.WriteAllText(file, "x");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        Folders.Delete(folder);
        Assert.False(Directory.Exists(folder));
        Folders.Delete(folder);   // not there: nothing
    }
}
