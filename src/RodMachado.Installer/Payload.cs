using System.IO.Compression;
using System.Reflection;

namespace RodMachado.Installer;

/// <summary>
/// Where the setup's files are (8/12, the single exe users download, tools/publish.ps1).
/// <list type="bullet">
/// <item>In a normal build: next to the program (<see cref="AppContext.BaseDirectory"/>), as before.</item>
/// <item>In the published exe: two zips embedded in the setup. <c>payload.files.zip</c> (wwwroot, bridge, navaids,
/// hoops, panel, charts: a few MB) is unpacked once into %TEMP%\FsxLearningCenter.Setup\&lt;version&gt;;
/// <c>payload.instructor.zip</c> (the self-contained instructor) is unpacked straight into the app folder by
/// <see cref="InstructorInstall"/>. Embedded resources, not files of the single-file bundle: the bundler leaves out
/// hostfxr.dll and hostpolicy.dll wherever they are, and the instructor needs them.</item>
/// </list>
/// </summary>
public static class Payload
{
    public const string FilesResource = "payload.files.zip";
    public const string InstructorResource = "payload.instructor.zip";

    private static readonly Lazy<string> RootFolder = new(Resolve, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The folder holding wwwroot, bridge, navaids, hoops, panel and charts (ends with a separator).</summary>
    public static string Root => RootFolder.Value;

    /// <summary>True in the published exe: the instructor comes from the embedded zip.</summary>
    public static bool HasInstructor => Open(InstructorResource) is { } s && Dispose(s);

    /// <summary>The embedded instructor zip, or null in a normal build. The caller disposes it.</summary>
    public static Stream? OpenInstructor() => Open(InstructorResource);

    private static bool Dispose(Stream s) { s.Dispose(); return true; }

    private static Stream? Open(string name) => Assembly.GetEntryAssembly()?.GetManifestResourceStream(name);

    private static string Resolve()
    {
        using var files = Open(FilesResource);
        if (files is null) return AppContext.BaseDirectory;
        var parent = Path.Combine(Path.GetTempPath(), "FsxLearningCenter.Setup");
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "0";
        // the size tells two builds of the same version apart (a test build, then the release)
        var folder = Path.Combine(parent, $"{version}-{files.Length}");
        var complete = Path.Combine(folder, ".complete");
        if (!File.Exists(complete))
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            ZipFile.ExtractToDirectory(files, folder, overwriteFiles: true);
            File.WriteAllText(complete, DateTime.UtcNow.ToString("O"));
        }
        // the files of other versions are of no use any more
        foreach (var old in new DirectoryInfo(parent).EnumerateDirectories())
        {
            if (string.Equals(old.FullName, folder, StringComparison.OrdinalIgnoreCase)) continue;
            try { old.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return folder + Path.DirectorySeparatorChar;
    }
}
