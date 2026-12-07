namespace RodMachado.Lessons;

/// <summary>
/// The name of the mod (8/12): "FSX Learning Center and Rod Machado lessons for MSFS 2024" outside the simulator (setup, Start menu, exe.xml,
/// presentation page), "Learning Center" inside it (toolbar, panel; the Activities group is "FSX Rod Machado"); <see cref="Id"/> names the folders and the
/// executables. Until 7/12 everything was called "Rod Machado Lessons" (<see cref="LegacyId"/>): the setup moves what it finds.
/// </summary>
public static class ModInfo
{
    public const string LongName = "FSX Learning Center and Rod Machado lessons for MSFS 2024";
    public const string ShortName = "Learning Center";
    public const string Id = "FsxLearningCenter";
    public const string LegacyId = "RodMachadoLessons";
    /// <summary>The long names used before (Start menu shortcuts of an earlier setup, removed when it runs again).</summary>
    public static readonly string[] PreviousLongNames = ["Rod Machado Lessons", "FSX Learning Center for MSFS 2024"];

    private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>%LOCALAPPDATA%\FsxLearningCenter: settings, FSX copy, saved flights, the instructor (app), logs.</summary>
    public static string DataFolder => Path.Combine(LocalAppData, Id);

    /// <summary>Documents\FSX Learning Center: what the pilot saves (certificates, exports; 7/12).</summary>
    public static string DocumentsFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "FSX Learning Center");

    /// <summary>%LOCALAPPDATA%\RodMachadoLessons, the folder before the new name.</summary>
    public static string LegacyDataFolder => Path.Combine(LocalAppData, LegacyId);

    /// <summary>
    /// Moves what is in the old data folder into the new one (the setup does it, with the old instructor closed). What
    /// exists in only one of them is moved; a folder in both is merged the same way; a file in both keeps the newer copy
    /// (the new folder only holds what was written after the rename, starting from the old settings). The old folder goes
    /// when it is empty. Returns what happened, null when there was no old folder.
    /// </summary>
    public static string? MoveLegacyData() => MoveLegacyData(LegacyDataFolder, DataFolder);

    public static string? MoveLegacyData(string legacy, string current)
    {
        if (!Directory.Exists(legacy)) return null;
        var problems = new List<string>();
        Merge(legacy, current, problems);
        try { Directory.Delete(legacy); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return problems.Count == 0
            ? $"{legacy} moved to {current}"
            : $"{legacy} moved to {current}, except: {string.Join("; ", problems)}";
    }

    private static void Merge(string from, string to, List<string> problems)
    {
        Directory.CreateDirectory(to);
        foreach (var entry in Directory.EnumerateFileSystemEntries(from).ToList())
        {
            var target = Path.Combine(to, Path.GetFileName(entry));
            try
            {
                if (Directory.Exists(entry))
                {
                    if (Directory.Exists(target)) { Merge(entry, target, problems); TryDelete(entry); }
                    else Directory.Move(entry, target);
                }
                else if (!File.Exists(target)) File.Move(entry, target);
                else if (File.GetLastWriteTimeUtc(entry) > File.GetLastWriteTimeUtc(target)) File.Move(entry, target, overwrite: true);
                else File.Delete(entry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"{entry} ({ex.Message})");
            }
        }
    }

    private static void TryDelete(string folder)
    {
        try { Directory.Delete(folder); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>A path saved under the old data folder, moved under the new one (other paths unchanged).</summary>
    public static string? Relocated(string? path) => Relocated(path, LegacyDataFolder, DataFolder);

    public static string? Relocated(string? path, string legacy, string current)
    {
        if (string.IsNullOrEmpty(path)) return path;
        var prefix = legacy.TrimEnd('\\', '/');
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return path;
        var rest = path[prefix.Length..];
        if (rest.Length > 0 && rest[0] is not ('\\' or '/')) return path;
        return current.TrimEnd('\\', '/') + rest;
    }
}
