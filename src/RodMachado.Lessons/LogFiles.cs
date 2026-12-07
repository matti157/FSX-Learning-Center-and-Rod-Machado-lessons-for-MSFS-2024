using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace RodMachado.Lessons;

/// <summary>
/// The logs of the mod, for the reports of the users (decision of 8/12): one folder, %LOCALAPPDATA%\FsxLearningCenter\logs,
/// with the instructor (instructor-*.log), every lesson (lesson-*.log), the setup (setup-*.log) and the errors of the panel;
/// kept 30 days. The user zips the folder (Commands → "Report a problem": a button makes the zip) and sends it: the logs
/// must tell what happened without the user's PC.
/// The user's private data stays out: the user's own folder becomes %USERPROFILE% and the pilot's name &lt;pilot&gt;.
/// </summary>
public static class LogFiles
{
    public const int KeepDays = 30;

    /// <summary>%LOCALAPPDATA%\FsxLearningCenter\logs (another folder for the tests).</summary>
    public static string Folder { get => _folder ?? Path.Combine(ModInfo.DataFolder, "logs"); set => _folder = value; }
    private static string? _folder;

    /// <summary>The version of the mod (Directory.Build.props).</summary>
    public static string Version =>
        typeof(LogFiles).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(LogFiles).Assembly.GetName().Version?.ToString() ?? "?";

    /// <summary>Words that must not reach a log (the pilot's name, set by whoever knows it).</summary>
    private static readonly HashSet<string> Private = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

    public static void AddPrivate(string? word)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Trim().Length < 3) return;
        lock (Gate) Private.Add(word.Trim());
    }

    /// <summary>The line without the user's folder and the private words.</summary>
    public static string Redact(string line)
    {
        if (string.IsNullOrEmpty(line)) return line;
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 3)
        {
            line = line.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
            // the same folder written with forward slashes (URLs, JSON)
            line = line.Replace(profile.Replace('\\', '/'), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }
        var user = Environment.UserName;
        if (user.Length >= 3) line = line.Replace(@"\Users\" + user, @"\Users\%USERNAME%", StringComparison.OrdinalIgnoreCase);
        string[] words;
        lock (Gate) words = [.. Private];
        // whole words only: a short name must not eat the words that contain it
        foreach (var word in words)
            line = System.Text.RegularExpressions.Regex.Replace(line, $@"\b{System.Text.RegularExpressions.Regex.Escape(word)}\b", "<pilot>",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return line;
    }

    /// <summary>A new log file: logs\{kind}-yyyyMMdd-HHmmss.log, with the header (version, Windows, .NET, language).</summary>
    public static StreamWriter Create(string kind)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, $"{kind}-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        foreach (var line in Header(kind)) writer.WriteLine(line);
        return writer;
    }

    public static IEnumerable<string> Header(string kind)
    {
        yield return $"{ModInfo.LongName} {Version} - {kind} - {DateTime.Now:yyyy-MM-dd HH:mm:ss} (UTC{DateTimeOffset.Now:zzz})";
        yield return $"Windows {Environment.OSVersion.Version} {RuntimeInformation.OSArchitecture}, .NET {Environment.Version}, "
                     + $"language {System.Globalization.CultureInfo.CurrentUICulture.Name}, process {Environment.ProcessId}";
    }

    /// <summary>Removes the logs older than 30 days (also the ones of the old app\logs folder). Returns how many.</summary>
    public static int Cleanup(DateTime now)
    {
        var removed = 0;
        foreach (var folder in _folder is not null ? [Folder] : new[] { Folder, Path.Combine(ModInfo.DataFolder, "app", "logs") })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*.log"))
            {
                if (now - file.LastWriteTime <= TimeSpan.FromDays(KeepDays)) continue;
                try { file.Delete(); removed++; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        return removed;
    }

    /// <summary>
    /// The zip for a report: every log of the folder (also those still being written) and settings.json without the
    /// private data, in Documents\FSX Learning Center\Logs. Returns its path.
    /// </summary>
    public static string Zip(DateTime now, string? outputFolder = null, string? settingsFile = null)
    {
        var folder = outputFolder ?? Path.Combine(ModInfo.DocumentsFolder, "Logs");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"FSX Learning Center logs {now:yyyy-MM-dd HHmm}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        if (Directory.Exists(Folder))
            foreach (var file in new DirectoryInfo(Folder).EnumerateFiles("*.log").OrderBy(f => f.Name))
                Add(zip, file.FullName, "logs/" + file.Name, redact: false);
        var settings = settingsFile ?? Path.Combine(ModInfo.DataFolder, "settings.json");
        if (File.Exists(settings)) Add(zip, settings, "settings.json", redact: true);
        var info = zip.CreateEntry("about.txt");
        using (var writer = new StreamWriter(info.Open(), new UTF8Encoding(false)))
            foreach (var line in Header("logs zip")) writer.WriteLine(line);
        return path;
    }

    private static void Add(ZipArchive zip, string file, string name, bool redact)
    {
        try
        {
            // read while the instructor may still be writing it
            using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
            entry.LastWriteTime = File.GetLastWriteTime(file);
            using var target = entry.Open();
            if (!redact) { source.CopyTo(target); return; }
            using var reader = new StreamReader(source);
            var bytes = new UTF8Encoding(false).GetBytes(RedactSettings(reader.ReadToEnd()));
            target.Write(bytes);
        }
        catch (IOException) { }
    }

    // settings.json: the folders lose the user's name (Redact), the pilot's name goes
    private static string RedactSettings(string json) =>
        System.Text.RegularExpressions.Regex.Replace(Redact(json), "(\"[Pp]ilotName\"\\s*:\\s*)\"[^\"]*\"", "$1\"<pilot>\"");

    /// <summary>A console that also writes, timestamped and redacted, to a log file (the instructor, the setup).</summary>
    public sealed class Tee(TextWriter console, TextWriter file) : TextWriter
    {
        private readonly StringBuilder _line = new();
        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value)
        {
            console.Write(value);
            lock (_line)
            {
                if (value == '\n') FlushLine();
                else if (value != '\r') _line.Append(value);
            }
        }

        public override void Write(string? value)
        {
            if (value is null) return;
            console.Write(value);
            lock (_line)
                foreach (var c in value)
                {
                    if (c == '\n') FlushLine();
                    else if (c != '\r') _line.Append(c);
                }
        }

        public override void WriteLine(string? value) { Write(value); Write('\n'); }

        private void FlushLine()
        {
            try { file.WriteLine($"{DateTime.Now:HH:mm:ss.f} {Redact(_line.ToString())}"); } catch (Exception) { }
            _line.Clear();
        }

        public override void Flush()
        {
            console.Flush();
            lock (_line) { if (_line.Length > 0) FlushLine(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { Flush(); file.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
