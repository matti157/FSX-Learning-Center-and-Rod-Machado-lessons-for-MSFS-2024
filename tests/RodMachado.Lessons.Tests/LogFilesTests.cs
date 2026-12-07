using System.IO.Compression;
using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>The logs for the users' reports (8/12): kept 30 days, without private data, zipped from the panel.</summary>
[Collection("LogFiles")]
public class LogFilesTests
{
    [Fact]
    public void TheUsersFolderAndThePilotsNameStayOut()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        LogFiles.AddPrivate("John Smith");
        var line = LogFiles.Redact($"flight saved in {Path.Combine(profile, "AppData", "x.json")} for John Smith");
        Assert.DoesNotContain("John", line);
        Assert.Contains("<pilot>", line);
        if (profile.Length > 3) Assert.Contains("%USERPROFILE%", line);
        LogFiles.AddPrivate("Al");   // too short to be told from other words: ignored, the lines stay readable
        Assert.Equal("Al altitude", LogFiles.Redact("Al altitude"));
        LogFiles.AddPrivate("Max");   // whole words only
        Assert.Equal("maximum <pilot>", LogFiles.Redact("maximum Max"));
    }

    [Fact]
    public void ThirtyDaysAreKeptAndTheZipHasTheLogsAndTheSettingsWithoutTheName()
    {
        var root = Path.Combine(Path.GetTempPath(), "rml-logs-" + Guid.NewGuid().ToString("N"));
        var before = LogFiles.Folder;
        try
        {
            LogFiles.Folder = Path.Combine(root, "logs");
            using (var writer = LogFiles.Create("instructor")) writer.WriteLine("hello");
            var old = Path.Combine(LogFiles.Folder, "lesson-old.log");
            File.WriteAllText(old, "old");
            File.SetLastWriteTime(old, DateTime.Now.AddDays(-31));
            var recent = Path.Combine(LogFiles.Folder, "lesson-recent.log");
            File.WriteAllText(recent, "recent");
            File.SetLastWriteTime(recent, DateTime.Now.AddDays(-29));
            Assert.Equal(1, LogFiles.Cleanup(DateTime.Now));
            Assert.False(File.Exists(old));
            Assert.True(File.Exists(recent));

            var settings = Path.Combine(root, "settings.json");
            File.WriteAllText(settings, "{ \"PilotName\": \"John\", \"Port\": 47317 }");
            // a log still open by the instructor goes in the zip too
            using var open = LogFiles.Create("lesson-open");
            open.WriteLine("still writing");
            var zip = LogFiles.Zip(DateTime.Now, Path.Combine(root, "zips"), settings);
            using var archive = ZipFile.OpenRead(zip);
            var names = archive.Entries.Select(e => e.FullName).ToList();
            Assert.Contains("logs/lesson-recent.log", names);
            Assert.Contains(names, n => n.StartsWith("logs/lesson-open-"));
            Assert.Contains("about.txt", names);
            using var reader = new StreamReader(archive.GetEntry("settings.json")!.Open());
            var text = reader.ReadToEnd();
            Assert.DoesNotContain("John", text);
            Assert.Contains("47317", text);
        }
        finally
        {
            LogFiles.Folder = before;
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void TheTeeWritesTimestampedLines()
    {
        var screen = new StringWriter();
        var file = new StringWriter();
        using (var tee = new LogFiles.Tee(screen, file))
        {
            tee.WriteLine("first");
            tee.Write("second ");
            tee.Write("line\n");
        }
        Assert.Equal("first\nsecond line\n", screen.ToString().Replace("\r", ""));
        var lines = file.ToString().Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Matches(@"^\d\d:\d\d:\d\d\.\d first$", lines[0]);
    }
}
