using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using RodMachado.FsxAssets;
using RodMachado.FsxAssets.Disc;

namespace RodMachado.Installer;

/// <summary>
/// An FSX disc (DVD in the drive, or an ISO read directly, without mounting it): its MSI says where the files are, Windows' expand.exe takes them out of
/// the cabs (LZX). DVD 1 has the lessons; the Acceleration disc only adds the lesson charts and newer Learning Center pages
/// (applied after DVD 1). Disc 2 (Deluxe) has none of the files and is ignored. No language check: the files are taken as
/// they are (Italian DVD: Italian voices and texts).
/// </summary>
internal sealed record FsxDisc(IDiscFiles Source, string Msi, IReadOnlyList<FsxDiscLayout.DiscFile> Files)
{
    public bool HasLessons => FsxDiscLayout.HasLessons(Files);

    /// <summary>The FSX disc with files for the lessons (DVD 1 or Acceleration), or null (disc 2, other discs).</summary>
    public static FsxDisc? Open(IDiscFiles source)
    {
        IReadOnlyList<string> names;
        try { names = source.RootFiles(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        foreach (var msi in names.Where(n => n.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)))
        {
            string? local = null;
            try
            {
                local = source.LocalPath(msi);
                var files = Read(local);
                if (files.Count > 0) return new FsxDisc(source, msi, files);
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or InvalidDataException) { }
            finally { if (local is not null) source.Release(local); }
        }
        return null;
    }

    /// <summary>The ready DVD drives.</summary>
    public static IEnumerable<string> OpticalDrives() => DriveInfo.GetDrives()
        .Where(d => d.DriveType == DriveType.CDRom && d.IsReady).Select(d => d.RootDirectory.FullName);

    /// <summary>All the DVD drives, ready or not (the drop-down of the graphical setup).</summary>
    public static IEnumerable<string> AllOpticalDrives() => DriveInfo.GetDrives()
        .Where(d => d.DriveType == DriveType.CDRom).Select(d => d.RootDirectory.FullName);

    /// <summary>Takes the files out of the cabs into <paramref name="target"/> (FSX layout). Returns how many.</summary>
    public int Extract(string target, Action<string> log)
    {
        var done = 0;
        var names = Source.RootFiles();
        foreach (var group in Files.GroupBy(f => f.Cabinet, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Key.StartsWith('#') || !names.Contains(group.Key, StringComparer.OrdinalIgnoreCase))
            {
                log($"  {group.Key}: not on this disc");
                continue;
            }
            var temp = Path.Combine(Path.GetTempPath(), "rml-cab-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            string? cab = null;
            try
            {
                var files = group.ToList();
                log($"  {group.Key}: {files.Count} files...");
                cab = Source.LocalPath(group.Key);   // from an image: a temporary copy of the cab
                // many files: the whole cab at once; a few (magdec.bgl in a 259 MB cab): one by one
                if (files.Count > 40) Expand(cab, "*", temp);
                else foreach (var f in files) Expand(cab, f.Key, temp);
                foreach (var f in files)
                {
                    var from = Path.Combine(temp, f.Key);
                    // a cab with folders inside (FS2002): expand.exe may or may not keep them
                    if (!File.Exists(from))
                        from = Directory.EnumerateFiles(temp, Path.GetFileName(f.Key), SearchOption.AllDirectories).FirstOrDefault() ?? from;
                    if (!File.Exists(from)) { log($"    missing in the cab: {f.RelativePath}"); continue; }
                    var to = Path.Combine(target, f.RelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    // the files of the cabs can be read-only (product.cab of Acceleration): the copies must not be
                    File.SetAttributes(from, FileAttributes.Normal);
                    if (File.Exists(to)) File.SetAttributes(to, FileAttributes.Normal);
                    File.Move(from, to, overwrite: true);
                    done++;
                }
            }
            finally
            {
                if (cab is not null) Source.Release(cab);
                Folders.TryDelete(temp);
            }
        }
        return done;
    }

    /// <summary>expand.exe: <paramref name="name"/> ("*" for all) from a cab into a folder.</summary>
    public static void Expand(string cab, string name, string target)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "expand.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var a in new[] { cab, "-F:" + name, target }) info.ArgumentList.Add(a);
        using var process = Process.Start(info) ?? throw new IOException("expand.exe did not start");
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new IOException($"expand.exe {Path.GetFileName(cab)} {name}: exit {process.ExitCode}");
    }

    // ------------------------------------------------------------------ the MSI tables (msi.dll, read only)

    /// <summary>
    /// Developer tool (--disc-extract): the files of any disc whose relative path matches <paramref name="pattern"/>
    /// (wildcards, e.g. "*uires\*.bmp"), from the MSI (FSX) or, for discs without one (FS2002), from the list of every cab
    /// at the root (expand -D). Writes them under <paramref name="target"/> with their paths. Returns how many.
    /// </summary>
    public static int ExtractMatching(IDiscFiles source, string pattern, string target, Action<string> log)
    {
        var names = source.RootFiles();
        var files = new List<FsxDiscLayout.DiscFile>();
        foreach (var msi in names.Where(n => n.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)))
        {
            var local = source.LocalPath(msi);
            try { files.AddRange(Read(local, all: true)); }
            catch (Exception e) when (e is IOException or InvalidOperationException) { }
            finally { source.Release(local); }
        }
        if (files.Count == 0)
            foreach (var cab in names.Where(n => n.EndsWith(".cab", StringComparison.OrdinalIgnoreCase)))
            {
                var local = source.LocalPath(cab);
                try { files.AddRange(CabList(local).Select(name => new FsxDiscLayout.DiscFile(name, name, cab))); }
                finally { source.Release(local); }
            }
        var matching = files.Where(f => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(pattern, f.RelativePath))
            .DistinctBy(f => f.RelativePath.ToUpperInvariant()).ToList();
        log($"{source.Name}: {files.Count} files, {matching.Count} matching {pattern}");
        if (matching.Count == 0) return 0;
        return new FsxDisc(source, "", matching).Extract(target, log);
    }

    /// <summary>The names stored in a cab (expand -D), with their folders.</summary>
    private static List<string> CabList(string cab)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "expand.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
        };
        foreach (var a in new[] { "-D", cab }) info.ArgumentList.Add(a);
        using var process = Process.Start(info) ?? throw new IOException("expand.exe did not start");
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        // lines "<cab>: <name>"
        var prefix = cab + ": ";
        return output.Split('\n').Select(l => l.TrimEnd('\r'))
            .Where(l => l.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Select(l => l[prefix.Length..].Trim()).ToList();
    }

    private static IReadOnlyList<FsxDiscLayout.DiscFile> Read(string msi, bool all = false)
    {
        if (MsiOpenDatabaseW(msi, IntPtr.Zero, out var db) != 0) throw new IOException($"cannot open {msi}");
        try
        {
            var files = Query(db, "SELECT `File`, `Component_`, `FileName`, `Sequence` FROM `File`",
                r => new FsxDiscLayout.FileRow(Text(r, 1), Text(r, 2), Text(r, 3), MsiRecordGetInteger(r, 4)));
            var components = Query(db, "SELECT `Component`, `Directory_` FROM `Component`", r => (Text(r, 1), Text(r, 2)))
                .GroupBy(c => c.Item1).ToDictionary(g => g.Key, g => g.First().Item2, StringComparer.Ordinal);
            var directories = Query(db, "SELECT `Directory`, `Directory_Parent`, `DefaultDir` FROM `Directory`",
                r => new FsxDiscLayout.DirectoryRow(Text(r, 1), Text(r, 2) is { Length: > 0 } p ? p : null, Text(r, 3)));
            var media = Query(db, "SELECT `DiskId`, `LastSequence`, `Cabinet` FROM `Media`",
                r => new FsxDiscLayout.MediaRow(MsiRecordGetInteger(r, 1), MsiRecordGetInteger(r, 2), Text(r, 3)));
            return all ? FsxDiscLayout.All(files, components, directories, media) : FsxDiscLayout.Wanted(files, components, directories, media);
        }
        finally { MsiCloseHandle(db); }
    }

    private static List<T> Query<T>(IntPtr db, string sql, Func<IntPtr, T> row)
    {
        if (MsiDatabaseOpenViewW(db, sql, out var view) != 0) throw new InvalidOperationException(sql);
        var rows = new List<T>();
        try
        {
            if (MsiViewExecute(view, IntPtr.Zero) != 0) throw new InvalidOperationException(sql);
            while (MsiViewFetch(view, out var record) == 0)
            {
                try { rows.Add(row(record)); }
                finally { MsiCloseHandle(record); }
            }
        }
        finally { MsiCloseHandle(view); }
        return rows;
    }

    private static string Text(IntPtr record, uint field)
    {
        uint size = 0;
        var empty = new StringBuilder(1);
        if (MsiRecordGetStringW(record, field, empty, ref size) is not (0 or 234)) return "";
        var buffer = new StringBuilder((int)size + 1);
        size++;
        return MsiRecordGetStringW(record, field, buffer, ref size) == 0 ? buffer.ToString() : "";
    }

    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiOpenDatabaseW(string path, IntPtr persist, out IntPtr handle);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiDatabaseOpenViewW(IntPtr db, string query, out IntPtr view);
    [DllImport("msi.dll")] private static extern uint MsiViewExecute(IntPtr view, IntPtr record);
    [DllImport("msi.dll")] private static extern uint MsiViewFetch(IntPtr view, out IntPtr record);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiRecordGetStringW(IntPtr record, uint field, StringBuilder value, ref uint size);
    [DllImport("msi.dll")] private static extern int MsiRecordGetInteger(IntPtr record, uint field);
    [DllImport("msi.dll")] private static extern uint MsiCloseHandle(IntPtr handle);
}
