using RodMachado.Abl;

namespace RodMachado.Abl.Tests;

/// <summary>
/// Parses the real FSX lessons when an FSX folder is available (environment variable FSX_ROOT, or the
/// Steam default path). The lessons are Microsoft content and are never copied into the repository.
/// </summary>
public class FsxLessonsTests
{
    public static string? FsxRoot =>
        new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(Path.Combine(p, "lessons")));

    public static IEnumerable<string> LessonFiles(string root) =>
        new[] { "student", "priv", "instr" }
            .SelectMany(level => Directory.EnumerateFiles(Path.Combine(root, "lessons", level))
                .Where(f => f.EndsWith(".abl", StringComparison.OrdinalIgnoreCase)))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void AllC172LessonsParse()
    {
        if (FsxRoot is not { } root) return;
        var errors = new List<string>();
        var count = 0;
        foreach (var file in LessonFiles(root))
        {
            try
            {
                var module = Parser.ParseModule(AblSource.ReadFile(file), Path.GetFileName(file), new FolderIncludeResolver(root));
                Assert.NotEmpty(module.Body);
                count++;
            }
            catch (AblException e) { errors.Add($"{Path.GetFileName(file)}: {e.Message}"); }
        }
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        Assert.True(count >= 15, $"only {count} lessons");
    }
}
