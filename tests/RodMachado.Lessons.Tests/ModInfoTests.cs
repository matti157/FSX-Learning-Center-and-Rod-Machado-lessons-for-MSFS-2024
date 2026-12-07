using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>The new name (7/12): the data of "Rod Machado Lessons" moves to the new folder, nothing is lost.</summary>
public class ModInfoTests
{
    [Fact]
    public void TheOldDataFolderIsMovedAndMergedIntoTheNewOne()
    {
        var root = Path.Combine(Path.GetTempPath(), "rml-modinfo-" + Guid.NewGuid().ToString("N"));
        var legacy = Path.Combine(root, "RodMachadoLessons");
        var current = Path.Combine(root, "FsxLearningCenter");
        try
        {
            Directory.CreateDirectory(Path.Combine(legacy, "flights"));
            File.WriteAllText(Path.Combine(legacy, "flights", "old.json"), "old flight");
            File.WriteAllText(Path.Combine(legacy, "settings.json"), "old settings");
            File.SetLastWriteTimeUtc(Path.Combine(legacy, "settings.json"), DateTime.UtcNow.AddDays(-1));
            File.WriteAllText(Path.Combine(legacy, "mapdata.json"), "map");
            // written after the rename, before the setup moved the old folder
            Directory.CreateDirectory(Path.Combine(current, "flights"));
            File.WriteAllText(Path.Combine(current, "flights", "new.json"), "new flight");
            File.WriteAllText(Path.Combine(current, "settings.json"), "new settings");

            Assert.StartsWith(legacy + " moved", ModInfo.MoveLegacyData(legacy, current));
            Assert.False(Directory.Exists(legacy));
            Assert.Equal("old flight", File.ReadAllText(Path.Combine(current, "flights", "old.json")));
            Assert.Equal("new flight", File.ReadAllText(Path.Combine(current, "flights", "new.json")));
            Assert.Equal("new settings", File.ReadAllText(Path.Combine(current, "settings.json")));
            Assert.Equal("map", File.ReadAllText(Path.Combine(current, "mapdata.json")));
            Assert.Null(ModInfo.MoveLegacyData(legacy, current));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(@"C:\L\RodMachadoLessons\fsx", @"C:\L\FsxLearningCenter\fsx")]
    [InlineData(@"C:\L\RodMachadoLessons", @"C:\L\FsxLearningCenter")]
    [InlineData(@"C:\L\RodMachadoLessonsOther\fsx", @"C:\L\RodMachadoLessonsOther\fsx")]
    [InlineData(@"D:\FSX", @"D:\FSX")]
    public void SavedPathsFollowTheFolder(string saved, string expected) =>
        Assert.Equal(expected, ModInfo.Relocated(saved, @"C:\L\RodMachadoLessons", @"C:\L\FsxLearningCenter"));
}
