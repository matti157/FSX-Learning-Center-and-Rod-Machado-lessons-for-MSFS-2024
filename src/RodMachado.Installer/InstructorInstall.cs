using System.Diagnostics;
using System.IO.Compression;
using RodMachado.FsxAssets;
using RodMachado.Msfs;

namespace RodMachado.Installer;

/// <summary>
/// The instructor on the user's PC (fasi finali, step 2, 7/12): copied into %LOCALAPPDATA%\FsxLearningCenter\app,
/// started by MSFS 2024 through exe.xml (unless the user turns it off) and from a Start menu shortcut.
/// </summary>
public static class InstructorInstall
{
    public static string AppFolder => Path.Combine(UserSettings.DefaultFolder, "app");
    public static string AppExe => Path.Combine(AppFolder, ExeXml.ExeName);
    // the instructor's own assembly: there on every build (the .exe launcher only on Windows)
    private const string MainDll = RodMachado.Lessons.ModInfo.Id + ".Instructor.dll";

    /// <summary>The instructor of the published setup: a zip inside the exe (<see cref="Payload"/>).</summary>
    public const string EmbeddedSource = "the setup (embedded)";

    /// <summary>
    /// The instructor's files: the zip embedded in the published setup, "instructor" next to the installer (the published setup), else the instructor built in the
    /// same repository and configuration (development: src\RodMachado.Instructor\bin\&lt;config&gt;\net10.0-windows).
    /// </summary>
    public static string? Source()
    {
        if (Payload.HasInstructor) return EmbeddedSource;
        var here = AppContext.BaseDirectory;
        var packaged = Path.Combine(here, "instructor");
        if (File.Exists(Path.Combine(packaged, MainDll))) return packaged;
        // ...\src\<project>\bin\<config>\<tfm>\
        var tfm = new DirectoryInfo(here);
        var config = tfm.Parent;
        var src = config?.Parent?.Parent?.Parent;
        if (config is null || src is null) return null;
        var built = Path.Combine(src.FullName, "RodMachado.Instructor", "bin", config.Name, tfm.Name);
        return File.Exists(Path.Combine(built, MainDll)) ? built : null;
    }

    /// <summary>
    /// Copies the instructor into the app folder (the previous copy is replaced, its logs stay). An instructor still
    /// running from there is closed first: it is ours, and MSFS 2024 is closed during the installation.
    /// </summary>
    public static int Copy(string source, Action<string> log)
    {
        CloseRunning(AppFolder, log);
        Directory.CreateDirectory(AppFolder);
        foreach (var entry in Directory.EnumerateFileSystemEntries(AppFolder))
        {
            if (string.Equals(Path.GetFileName(entry), "logs", StringComparison.OrdinalIgnoreCase)) continue;
            if (Directory.Exists(entry)) Folders.Delete(entry); else File.Delete(entry);
        }
        var count = 0;
        if (source == EmbeddedSource)
        {
            using var stream = Payload.OpenInstructor() ?? throw new IOException("the instructor is not in the setup");
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var root = Path.GetFullPath(AppFolder) + Path.DirectorySeparatorChar;
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) continue;
                var target = Path.GetFullPath(Path.Combine(AppFolder, entry.FullName));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, overwrite: true);
                count++;
            }
            return count;
        }
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (relative.StartsWith("logs" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            // a development build folder can still hold the executables of the old name (until 7/12)
            if (Path.GetFileName(file).StartsWith(RodMachado.Lessons.ModInfo.LegacyId + ".", StringComparison.OrdinalIgnoreCase)) continue;
            var target = Path.Combine(AppFolder, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
            count++;
        }
        return count;
    }

    /// <summary>
    /// Closes our instructor (new or old name) running from inside <paramref name="folder"/>: the setup replaces or moves
    /// its files. Instructors started from elsewhere (Visual Studio) are left alone.
    /// </summary>
    public static void CloseRunning(string folder, Action<string> log)
    {
        foreach (var exe in new[] { ExeXml.ExeName, ExeXml.LegacyExeName })
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
        {
            try
            {
                var path = process.MainModule?.FileName;
                if (path is null || !path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) continue;
                log("  the instructor was running: closed");
                process.Kill();
                process.WaitForExit(5000);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            finally { process.Dispose(); }
        }
    }

    /// <summary>Our entry in the exe.xml of every MSFS 2024 installation: added (autoStart) or removed.</summary>
    public static void Register(IEnumerable<MsfsInstallation> msfs2024, bool autoStart, Action<string> log)
    {
        foreach (var line in ExeXml.SetAutoStart(msfs2024, autoStart, AppExe)) log("  " + line);
    }

    /// <summary>
    /// "FSX Learning Center and Rod Machado lessons for MSFS 2024" in the Start menu: starts the instructor with its window, for whoever turned the
    /// automatic start off (it waits for MSFS 2024, then closes with it). The shortcuts of the old names go.
    /// </summary>
    public static void StartMenuShortcut(Action<string> log)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            foreach (var previous in RodMachado.Lessons.ModInfo.PreviousLongNames)
            {
                var legacy = Path.Combine(folder, previous + ".lnk");
                if (File.Exists(legacy)) { File.Delete(legacy); log($"  Start menu: {legacy} removed"); }
            }
            var link = Path.Combine(folder, RodMachado.Lessons.ModInfo.LongName + ".lnk");
            ShellShortcut.Create(link, AppExe, "--auto", AppFolder,
                RodMachado.Lessons.ModInfo.LongName + ": the instructor (start it before flying a lesson if MSFS does not start it)");
            log($"  Start menu: {link}");
        }
        catch (Exception ex) { log($"  WARNING: Start menu shortcut not created ({ex.GetType().Name}: {ex.Message})"); }
    }
}
