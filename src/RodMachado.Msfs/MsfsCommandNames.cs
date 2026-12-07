using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace RodMachado.Msfs;

/// <summary>
/// Names of the MSFS controls (Options > Controls) in the language of the simulator, read from the simulator's own texts:
/// &lt;folder of FlightSimulator2024.exe&gt;\Packages\fs-base\&lt;language&gt;.locPak, keys "INPUT.KEY_*" (e.g.
/// INPUT.KEY_FLAPS_INCR = "INCREASE FLAPS" in en-US). The folder is found from the running simulator (the instructor
/// runs with it); the language is the one of Windows, which MSFS follows, with the same language of another region and
/// then en-US as fallbacks. Nothing found: null, and the lesson tips keep the English names.
/// </summary>
public sealed class MsfsCommandNames(Action<string> log)
{
    private const string ExeName = "FlightSimulator2024";
    private Dictionary<string, string>? _names;
    private DateTime _nextTry = DateTime.MinValue;
    private readonly object _gate = new();

    /// <summary>The name of a control by its key, or null (simulator not found yet, or unknown key).</summary>
    public string? Get(string key)
    {
        lock (_gate)
        {
            if (_names is null && DateTime.UtcNow >= _nextTry)
            {
                _nextTry = DateTime.UtcNow.AddMinutes(1);   // not running yet: try again later
                _names = Load();
            }
            return _names?.GetValueOrDefault(key);
        }
    }

    private Dictionary<string, string>? Load()
    {
        try
        {
            if (SimulatorFolder() is not { } folder) return null;
            var texts = Path.Combine(folder, "Packages", "fs-base");
            if (PickFile(texts, CultureInfo.CurrentUICulture) is not { } file) return null;
            var names = Read(File.ReadAllText(file, Encoding.UTF8));
            log($"MSFS control names: {names.Count} from {file}");
            return names;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            log($"MSFS control names not read: {e.Message}");
            return null;
        }
    }

    /// <summary>The locPak of the language: exact culture, same language of another region, en-US.</summary>
    public static string? PickFile(string folder, CultureInfo culture)
    {
        if (!Directory.Exists(folder)) return null;
        var files = Directory.GetFiles(folder, "*.locPak");
        string? Find(Func<string, bool> match) => files.FirstOrDefault(f => match(Path.GetFileNameWithoutExtension(f)));
        return Find(n => n.Equals(culture.Name, StringComparison.OrdinalIgnoreCase))
            ?? Find(n => n.StartsWith(culture.TwoLetterISOLanguageName + "-", StringComparison.OrdinalIgnoreCase))
            ?? Find(n => n.Equals("en-US", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The "INPUT.KEY_*" names of a locPak (descriptions "_DESC" left out).</summary>
    public static Dictionary<string, string> Read(string locPak)
    {
        using var doc = JsonDocument.Parse(locPak, new JsonDocumentOptions { AllowTrailingCommas = true });
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in doc.RootElement.GetProperty("LocalisationPackage").GetProperty("Strings").EnumerateObject())
            if (p.Name.StartsWith("INPUT.KEY_", StringComparison.Ordinal) && !p.Name.EndsWith("_DESC", StringComparison.Ordinal)
                && p.Value.ValueKind == JsonValueKind.String)
                names[p.Name] = p.Value.GetString()!;
        return names;
    }

    /// <summary>Folder of the running FlightSimulator2024.exe (Microsoft Store: ...\Content; Steam: the game folder).</summary>
    private static string? SimulatorFolder()
    {
        foreach (var process in Process.GetProcessesByName(ExeName))
            using (process)
            {
                var handle = OpenProcess(QueryLimitedInformation, false, (uint)process.Id);
                if (handle == 0) continue;
                try
                {
                    var buffer = new StringBuilder(1024);
                    var size = buffer.Capacity;
                    if (QueryFullProcessImageName(handle, 0, buffer, ref size)) return Path.GetDirectoryName(buffer.ToString());
                }
                finally { CloseHandle(handle); }
            }
        return null;
    }

    private const uint QueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    private static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder name, ref int size);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
