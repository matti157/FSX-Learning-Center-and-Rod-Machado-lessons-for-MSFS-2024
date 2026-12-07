using System.Text.Json;

namespace RodMachado.FsxAssets;

/// <summary>
/// The FSX files the lessons need at run time, copied by the installer into %LOCALAPPDATA%\FsxLearningCenter\fsx
/// (20/11: after the installation the mod must work without FSX). The folder keeps the FSX layout, so the
/// instructor uses it as its "FSX root":
/// <list type="bullet">
/// <item>lessons (scripts, flights), script\lib, messages: the lesson scripts and their texts;</item>
/// <item>FSWeb: the Learning Center and the lesson briefings (command center documentation tab);</item>
/// <item>scenery\BASE\Scenery\magdec.bgl: FSX's magnetic variation;</item>
/// <item>sound\lessons\durations.json: the length of every voice clip, FS2002 ones included (the WAVs themselves are in the Community package);</item>
/// <item>charts: the lesson charts, when FSX has them (Steam, Acceleration), for the Charts tab of the Center (<see cref="LessonCharts"/>);</item>
/// </list>
/// </summary>
public static class FsxLocalCopy
{
    public const string DurationsFile = "durations.json";
    public const string MarkerFile = "rml-local-copy.txt";

    public static string DefaultFolder => Path.Combine(UserSettings.DefaultFolder, "fsx");

    /// <summary>True when <paramref name="folder"/> holds a complete local copy.</summary>
    public static bool IsComplete(string folder) =>
        File.Exists(Path.Combine(folder, MarkerFile)) && Directory.Exists(Path.Combine(folder, "lessons"));

    /// <summary>Copies the FSX files into <paramref name="target"/> (the previous copy is replaced). Returns the number of files.</summary>
    public static int Create(FsxInstallation fsx, string target, Action<string>? log = null)
    {
        log ??= _ => { };
        var temp = target + ".new";
        Folders.Delete(temp);
        Directory.CreateDirectory(temp);
        var files = 0;
        foreach (var folder in new[] { "lessons", Path.Combine("script", "lib"), "messages", "FSWeb" })
        {
            var source = FsxInstallation.ResolveFolderCaseInsensitive(fsx.Root, folder);
            if (source is null || !Directory.Exists(source)) { log($"  {folder}: not found in FSX"); continue; }
            var count = CopyFolder(source, Path.Combine(temp, folder));
            files += count;
            log($"  {folder}: {count} files");
        }
        var magdec = FsxInstallation.ResolveCaseInsensitive(fsx.Root, Path.Combine("scenery", "BASE", "Scenery", "magdec.bgl"));
        if (magdec is not null)
        {
            var to = Path.Combine(temp, "scenery", "BASE", "Scenery", "magdec.bgl");
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(magdec, to);
            files++;
        }
        else log("  magdec.bgl: not found in FSX (headings in the MSFS magnetic frame)");

        // the lesson charts (§6): only FSX Steam and the Acceleration disc have them
        var charts = LessonCharts.Copy(fsx.Root, temp, log);
        files += charts;
        log(charts > 0 ? $"  lesson charts: {charts}" : "  lesson charts: not in this FSX (they come with Steam or Acceleration): no Charts tab");

        // the FSX certificates (step 7): First Solo, Private, Instrument, Commercial, Air Transport
        var certificates = Certificates.Copy(fsx.Root, temp, log);
        files += certificates;
        log($"  certificates: {certificates}");

        // voice clip lengths: the scripts wait for Rod to finish (the WAVs stay only in the Community package)
        var durations = new SortedDictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var wav in fsx.VoiceClips())
            if (WavLength.Seconds(wav) is { } seconds) durations[Path.GetFileNameWithoutExtension(wav)] = Math.Round(seconds, 3);
        var sound = Path.Combine(temp, "sound", "lessons");
        Directory.CreateDirectory(sound);
        File.WriteAllText(Path.Combine(sound, DurationsFile), JsonSerializer.Serialize(durations));
        log($"  voice clip lengths: {durations.Count}");


        File.WriteAllText(Path.Combine(temp, MarkerFile), $"Copied from {fsx.Root} on {DateTime.Now:yyyy-MM-dd HH:mm}\n");
        Folders.Delete(target);   // a copy made from a disc can have read-only files
        Directory.Move(temp, target);
        return files;
    }

    private static int CopyFolder(string source, string target)
    {
        var count = 0;
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to, overwrite: true);
            File.SetAttributes(to, FileAttributes.Normal);
            count++;
        }
        return count;
    }
}

/// <summary>Length of a PCM/ADPCM WAV from its header (fmt byte rate and data size).</summary>
public static class WavLength
{
    public static double? Seconds(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var header = new byte[Math.Min(4096, (int)stream.Length)];
            stream.ReadExactly(header);
            return Seconds(header, stream.Length);
        }
        catch (IOException) { return null; }
    }

    /// <summary>Reads the chunks of the header; the data chunk may be cut by the buffer.</summary>
    public static double? Seconds(byte[] wav, long fileLength)
    {
        if (wav.Length < 12 || wav[0] != 'R' || wav[8] != 'W') return null;
        int avgBytes = 0;
        long dataSize = -1;
        for (var p = 12; p + 8 <= wav.Length;)
        {
            var id = System.Text.Encoding.ASCII.GetString(wav, p, 4);
            var size = BitConverter.ToUInt32(wav, p + 4);
            if (id == "fmt " && p + 16 <= wav.Length) avgBytes = BitConverter.ToInt32(wav, p + 16);
            if (id == "data") { dataSize = Math.Min(size, fileLength - p - 8); break; }
            p += 8 + (int)size + (int)(size & 1);
        }
        return avgBytes > 0 && dataSize >= 0 ? dataSize / (double)avgBytes : null;
    }
}
