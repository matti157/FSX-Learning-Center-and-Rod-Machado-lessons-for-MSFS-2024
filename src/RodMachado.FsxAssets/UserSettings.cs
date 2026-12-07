using System.Security.Cryptography;
using System.Text.Json;

namespace RodMachado.FsxAssets;

/// <summary>
/// Settings shared by the installer, the instructor and its command center, in
/// %LOCALAPPDATA%\FsxLearningCenter\settings.json. The token protects the instructor's local web server: the
/// toolbar panel gets it from the config.js the installer writes next to it.
/// </summary>
public sealed class UserSettings
{
    public const int DefaultPort = 47317;

    public int Port { get; set; } = DefaultPort;
    public string Token { get; set; } = "";
    /// <summary>Normal or Easy (tolerances +25 %).</summary>
    public string Difficulty { get; set; } = "Normal";
    /// <summary>FSX, FS2004 or FS2002 (phase 5: only FSX for now).</summary>
    public string Theme { get; set; } = "FSX";
    public string? FsxFolder { get; set; }
    /// <summary>Where the FSX files came from the last time: steam, boxed, dvd or iso (the setup proposes it again).</summary>
    public string? FsxSource { get; set; }
    /// <summary>Optional FS2002 folder: Rod's clips that FSX lacks (FsxInstallation.Fs2002OnlyClips).</summary>
    public string? Fs2002Folder { get; set; }
    public string? CommunityFolder { get; set; }
    /// <summary>The edition of MSFS 2024 chosen in the setup: standard, deluxe, premium or aviator (LessonPlan.Key).</summary>
    public string? MsfsEdition { get; set; }
    /// <summary>The C172 of the lessons, decided by the installer: "C172" (Classic) or "C172G1000" (no Classic in the user's MSFS).</summary>
    public string? C172Aircraft { get; set; }
    /// <summary>MSFS 2024 starts the instructor (exe.xml): on unless the user turns it off in the setup or in Commands.</summary>
    public bool AutoStart { get; set; } = true;
    /// <summary>The pilot's name on the certificates (asked in the setup, changeable in the panel).</summary>
    public string? PilotName { get; set; }

    public static string DefaultFolder => RodMachado.Lessons.ModInfo.DataFolder;

    public static string DefaultPath => Path.Combine(DefaultFolder, "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>Reads the settings (defaults when missing or unreadable) and creates the token the first time.</summary>
    public static UserSettings Load(string? path = null)
    {
        // before the setup has moved the old data folder (7/12), the settings are still in %LOCALAPPDATA%\RodMachadoLessons
        var legacy = Path.Combine(RodMachado.Lessons.ModInfo.LegacyDataFolder, "settings.json");
        var read = path ?? (!File.Exists(DefaultPath) && File.Exists(legacy) ? legacy : DefaultPath);
        path ??= DefaultPath;
        UserSettings settings;
        try { settings = File.Exists(read) ? JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(read), Json) ?? new() : new(); }
        catch (Exception e) when (e is JsonException or IOException) { settings = new(); }
        if (settings.Port is < 1024 or > 65535) settings.Port = DefaultPort;
        // folders saved before the new name (7/12), once the setup has moved them to %LOCALAPPDATA%\FsxLearningCenter
        if (read != legacy) settings.FsxFolder = RodMachado.Lessons.ModInfo.Relocated(settings.FsxFolder);
        if (read != legacy) settings.Fs2002Folder = RodMachado.Lessons.ModInfo.Relocated(settings.Fs2002Folder);
        if (string.IsNullOrWhiteSpace(settings.Token))
        {
            settings.Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            try { settings.Save(path); } catch (IOException) { }
        }
        return settings;
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    }

    /// <summary>The panel's config.js: where the instructor listens and the token.</summary>
    public string PanelConfigScript() =>
        $"// written by the FSX Learning Center installer\nwindow.RML_CONFIG = {{ port: {Port}, token: \"{Token}\" }};\n";
}
