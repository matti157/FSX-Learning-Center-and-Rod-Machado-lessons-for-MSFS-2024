namespace RodMachado.FsxAssets.Disc;

/// <summary>
/// Where the files the lessons need are on an FSX disc (20/11: the setup reads the FSX DVD or its ISO too). On the
/// disc the files are not loose: they are in .cab files, named by the key of the MSI's File table, and the MSI says where each
/// one goes (File → Component → Directory) and in which cab it is (Sequence → Media.LastSequence → Cabinet).
/// See the project notes mappa-dvd-fsx-cab.md (DVD 1) and mappa-dvd-acceleration.md (Acceleration, FSXX.msi).
/// </summary>
public static class FsxDiscLayout
{
    public sealed record FileRow(string Key, string Component, string FileName, int Sequence);
    public sealed record DirectoryRow(string Directory, string? Parent, string DefaultDir);
    public sealed record MediaRow(int DiskId, int LastSequence, string? Cabinet);

    /// <summary>A file to take: its key in the cab, its path under the FSX folder and its cab.</summary>
    public sealed record DiscFile(string Key, string RelativePath, string Cabinet);

    /// <summary>
    /// What the setup takes from a disc, under the FSX folder: the lessons, their library, texts and voices, the whole
    /// Learning Center (FSWeb), the lesson charts (Acceleration only) and the magnetic variation. The disc 2 (Deluxe:
    /// scenery and textures) has none of them.
    /// </summary>
    public static readonly string[] WantedFolders =
    [
        "lessons", Path.Combine("script", "lib"), "messages", Path.Combine("sound", "lessons"), "FSWeb",
        Path.Combine("charts", "Lessons"),
    ];
    public static readonly string WantedMagdec = Path.Combine("scenery", "BASE", "Scenery", "magdec.bgl");
    /// <summary>The legend of the sectional chart, beside charts\Lessons (§6).</summary>
    public static readonly string WantedLegend = Path.Combine("charts", "legend.jpg");

    /// <summary>The files of the disc the lessons need. The FSX folder is the directory that holds FSWeb (both MSIs have it).</summary>
    public static IReadOnlyList<DiscFile> Wanted(IEnumerable<FileRow> files, IReadOnlyDictionary<string, string> componentDirectory,
        IEnumerable<DirectoryRow> directories, IEnumerable<MediaRow> media) =>
        Layout(files, componentDirectory, directories, media, IsWanted);

    /// <summary>Every file of the disc under the FSX folder (developer tool: --disc-extract).</summary>
    public static IReadOnlyList<DiscFile> All(IEnumerable<FileRow> files, IReadOnlyDictionary<string, string> componentDirectory,
        IEnumerable<DirectoryRow> directories, IEnumerable<MediaRow> media) =>
        Layout(files, componentDirectory, directories, media, _ => true);

    private static IReadOnlyList<DiscFile> Layout(IEnumerable<FileRow> files, IReadOnlyDictionary<string, string> componentDirectory,
        IEnumerable<DirectoryRow> directories, IEnumerable<MediaRow> media, Func<string, bool> keep)
    {
        var dirs = directories.ToDictionary(d => d.Directory, StringComparer.Ordinal);
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        string PathOf(string id, int depth)
        {
            if (paths.TryGetValue(id, out var known)) return known;
            if (depth > 64 || !dirs.TryGetValue(id, out var row)) return "";
            var name = TargetName(row.DefaultDir);
            var parent = row.Parent is { Length: > 0 } p && p != id ? PathOf(p, depth + 1) : "";
            var path = name is "." or "" || row.Parent is null or "" ? parent : (parent.Length == 0 ? name : Path.Combine(parent, name));
            return paths[id] = path;
        }

        // the FSX folder: the parent of a directory named FSWeb (if more than one, the one that gives the most files)
        var cabs = media.Where(m => !string.IsNullOrEmpty(m.Cabinet)).OrderBy(m => m.LastSequence).ToList();
        var fileList = files.ToList();
        return dirs.Values.Where(d => string.Equals(TargetName(d.DefaultDir), "FSWeb", StringComparison.OrdinalIgnoreCase) && d.Parent is not null)
            .Select(d => PathOf(d.Parent!, 0)).Distinct()
            .Select(root => Under(root, fileList, componentDirectory, PathOf, cabs, keep))
            .OrderByDescending(list => list.Count).FirstOrDefault() ?? [];
    }

    private static List<DiscFile> Under(string root, IEnumerable<FileRow> files, IReadOnlyDictionary<string, string> componentDirectory,
        Func<string, int, string> pathOf, IReadOnlyList<MediaRow> cabs, Func<string, bool> keep)
    {
        Func<string, string> PathOf = id => pathOf(id, 0);
        var result = new List<DiscFile>();
        foreach (var file in files)
        {
            if (!componentDirectory.TryGetValue(file.Component, out var directory)) continue;
            var folder = PathOf(directory);
            if (!IsUnder(folder, root)) continue;
            var relative = Path.Combine(Path.GetRelativePath(root.Length == 0 ? "." : root, folder.Length == 0 ? "." : folder), LongName(file.FileName));
            relative = relative.StartsWith("." + Path.DirectorySeparatorChar) ? relative[2..] : relative;
            if (!keep(relative)) continue;
            var cab = cabs.FirstOrDefault(m => file.Sequence <= m.LastSequence)?.Cabinet;
            if (cab is null) continue;
            result.Add(new DiscFile(file.Key, relative, cab));
        }
        return result;
    }

    public static bool IsWanted(string relative) =>
        string.Equals(relative, WantedMagdec, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(relative, WantedLegend, StringComparison.OrdinalIgnoreCase) ||
        Certificates.IsWanted(relative) ||
        WantedFolders.Any(f => relative.StartsWith(f + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the disc has the lessons (DVD 1), false for a disc that only adds to them (Acceleration).</summary>
    public static bool HasLessons(IEnumerable<DiscFile> files) =>
        files.Any(f => f.RelativePath.StartsWith(Path.Combine("script", "lib") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

    /// <summary>"short|long" → long; "target:source" → target (MSI DefaultDir).</summary>
    public static string TargetName(string defaultDir)
    {
        var target = defaultDir.Split(':')[0];
        return LongName(target);
    }

    public static string LongName(string name)
    {
        var bar = name.IndexOf('|');
        return bar >= 0 ? name[(bar + 1)..] : name;
    }

    private static bool IsUnder(string folder, string root) =>
        root.Length == 0 || string.Equals(folder, root, StringComparison.OrdinalIgnoreCase) ||
        folder.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
