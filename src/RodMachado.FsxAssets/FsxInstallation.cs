namespace RodMachado.FsxAssets;

/// <summary>
/// An FSX installation folder (Steam Edition or boxed retail) and the
/// sub-folders that hold the Rod Machado lesson assets.
/// Nothing is copied from FSX into this project: assets are always read
/// from the user's own installation.
/// </summary>
public sealed class FsxInstallation
{
    /// <summary>Sub-folders (relative to the FSX root) required to build the lesson package.</summary>
    public static IReadOnlyList<string> RequiredFolders { get; } =
    [
        "lessons",              // .abl lesson scripts, .flt start situations, .wx weather
        Path.Combine("script", "lib"),        // shared ABL library (tolerances, sound queue...)
        "messages",             // .msg on-screen texts
        Path.Combine("sound", "lessons"),     // instructor voice clips (.wav)
        Path.Combine("FSWeb", "Lessons"),     // HTML briefings and Rod's articles
    ];

    private FsxInstallation(string root) => Root = root;

    public string Root { get; }

    public string LessonsFolder => Path.Combine(Root, "lessons");
    public string ScriptLibraryFolder => Path.Combine(Root, "script", "lib");
    public string MessagesFolder => Path.Combine(Root, "messages");
    public string LessonSoundsFolder => Path.Combine(Root, "sound", "lessons");
    public string LessonPagesFolder => Path.Combine(Root, "FSWeb", "Lessons");
    public string LearningCenterFolder => Path.Combine(Root, "FSWeb", "LearningCenter");

    /// <summary>
    /// Rod's clips that the FSX scripts play but that FSX and FS2004 do not have (Italian editions; FS2002 has them):
    /// the last descent of Student 3 (S3-61…66) and "at 500 ft AGL, lower the nose" of Student 5 (S5-15). Same
    /// recordings as FSX (S3-60 has the same length in both); listened to on 1/12: S3-63 says 4,000 ft as the
    /// FSX lesson, S5-15 says 90 kt where the FSX text says 85 (the script waits for 85 or more).
    /// </summary>
    public static IReadOnlyList<string> Fs2002OnlyClips { get; } = ["S3-61", "S3-62", "S3-63", "S3-64", "S3-65", "S3-66", "S5-15"];

    private readonly List<string> _extraVoiceClips = [];

    /// <summary>Clips taken from another simulator (<see cref="AddFs2002Clips"/>).</summary>
    public IReadOnlyList<string> ExtraVoiceClips => _extraVoiceClips;

    /// <summary>Every voice clip of the lessons: FSX's sound\lessons, then the ones taken from FS2002.</summary>
    public IEnumerable<string> VoiceClips() =>
        Directory.EnumerateFiles(LessonSoundsFolder, "*.wav").Concat(_extraVoiceClips);

    /// <summary>
    /// Adds the clips of <see cref="Fs2002OnlyClips"/> that this FSX lacks, from an FS2002 folder (installation, or any
    /// folder with sound\lessons). Returns the clips added; the FSX ones are never replaced.
    /// </summary>
    public IReadOnlyList<string> AddFs2002Clips(string fs2002Root)
    {
        var sounds = ResolveFolderCaseInsensitive(fs2002Root, Path.Combine("sound", "lessons"));
        if (sounds is null) return [];
        var added = new List<string>();
        foreach (var clip in Fs2002OnlyClips)
        {
            if (ResolveCaseInsensitive(LessonSoundsFolder, clip + ".wav") is not null) continue;
            if (_extraVoiceClips.Any(c => Path.GetFileNameWithoutExtension(c).Equals(clip, StringComparison.OrdinalIgnoreCase))) continue;
            if (ResolveCaseInsensitive(sounds, clip + ".wav") is not { } file || WavLength.Seconds(file) is null) continue;
            _extraVoiceClips.Add(file);
            added.Add(file);
        }
        return added;
    }

    /// <summary>
    /// Resolves a relative path ('/' separated) under <paramref name="baseFolder"/> ignoring case,
    /// as FSX file names are inconsistently cased ("lesson 1.flt", "Lesson 2.FLT").
    /// Returns null when the file does not exist.
    /// </summary>
    public static string? ResolveCaseInsensitive(string baseFolder, string relativePath)
    {
        var current = baseFolder;
        var parts = relativePath.Split('/', '\\');
        for (var i = 0; i < parts.Length; i++)
        {
            var last = i == parts.Length - 1;
            var candidates = last ? Directory.EnumerateFiles(current) : Directory.EnumerateDirectories(current);
            var match = candidates.FirstOrDefault(p => Path.GetFileName(p).Equals(parts[i], StringComparison.OrdinalIgnoreCase));
            if (match is null) return null;
            current = match;
        }
        return current;
    }

    /// <summary>Like <see cref="ResolveCaseInsensitive"/>, for a folder (every part a directory).</summary>
    public static string? ResolveFolderCaseInsensitive(string baseFolder, string relativePath)
    {
        var current = baseFolder;
        foreach (var part in relativePath.Split('/', '\\'))
        {
            if (!Directory.Exists(current)) return null;
            var match = Directory.EnumerateDirectories(current).FirstOrDefault(p => Path.GetFileName(p).Equals(part, StringComparison.OrdinalIgnoreCase));
            if (match is null) return null;
            current = match;
        }
        return current;
    }

    /// <summary>
    /// Validates <paramref name="root"/> as an FSX installation.
    /// Returns the installation, or null with the list of missing folders.
    /// </summary>
    public static FsxInstallation? TryOpen(string root, out IReadOnlyList<string> missingFolders)
    {
        string fullRoot;
        try { fullRoot = Path.GetFullPath(root); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            missingFolders = RequiredFolders;   // not a folder at all
            return null;
        }
        missingFolders = RequiredFolders
            .Where(folder => !Directory.Exists(Path.Combine(fullRoot, folder)))
            .ToList();

        return missingFolders.Count == 0 ? new FsxInstallation(fullRoot) : null;
    }
}
