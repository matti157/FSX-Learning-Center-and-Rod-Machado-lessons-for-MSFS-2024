using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace RodMachado.FsxAssets;

/// <summary>
/// Finds the user's FSX by itself (4/12: "il setup si trova da solo i percorsi"): the folder of the last installation,
/// FSX Steam Edition (its registry key, then every Steam library), boxed FSX (its registry keys), then the default folders.
/// Every candidate is checked with <see cref="FsxInstallation.TryOpen"/>; the first valid one wins.
/// </summary>
public static partial class FsxLocator
{
    /// <summary>Where the FSX files come from (5/12: in the setup the user chooses the source).</summary>
    public enum SourceKind { Steam, Boxed, Dvd, Iso }

    /// <summary>An FSX that is really installed: Steam Edition, or boxed (installed from its DVD).</summary>
    public sealed record Installed(SourceKind Kind, FsxInstallation Fsx);

    /// <summary>
    /// The FSX installations really on this PC, by kind: the setup offers "FSX Steam" and "FSX installed from disc" only
    /// when they are there (5/12). A folder under a Steam library is Steam; the others are boxed.
    /// </summary>
    public static IReadOnlyList<Installed> FindInstalled()
    {
        var steam = new List<string?>();
        var boxed = new List<string?>();
        if (OperatingSystem.IsWindows())
        {
            steam.Add(Registry(@"SOFTWARE\Microsoft\Microsoft Games\Flight Simulator - Steam Edition\10.0", "AppPath"));
            foreach (var folder in SteamFolders())
                foreach (var library in SteamLibraries(folder))
                    steam.Add(Path.Combine(library, "steamapps", "common", "FSX"));
            boxed.Add(Registry(@"SOFTWARE\Microsoft\Microsoft Games\Flight Simulator\10.0", "SetupPath"));
            boxed.Add(Registry(@"SOFTWARE\Microsoft\Microsoft Games\Flight Simulator\10.0", "AppPath"));
        }
        var x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (x86.Length > 0)
        {
            steam.Add(Path.Combine(x86, "Steam", "steamapps", "common", "FSX"));
            boxed.Add(Path.Combine(x86, "Microsoft Games", "Microsoft Flight Simulator X"));
        }
        var found = new List<Installed>();
        foreach (var (kind, list) in new[] { (SourceKind.Steam, steam), (SourceKind.Boxed, boxed) })
            foreach (var folder in Clean(list))
                if (FsxInstallation.TryOpen(folder, out _) is { } fsx && !found.Any(f => SameFolder(f.Fsx.Root, fsx.Root)))
                    found.Add(new Installed(IsSteamFolder(fsx.Root) ? SourceKind.Steam : kind == SourceKind.Steam ? SourceKind.Steam : SourceKind.Boxed, fsx));
        return found;
    }

    /// <summary>A folder inside a Steam library (…\steamapps\common\…).</summary>
    public static bool IsSteamFolder(string folder) =>
        folder.Replace('/', '\\').Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);

    private static bool SameFolder(string a, string b) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
        StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A registry text up to its first null character: FSX's keys can hold one (5/12: "Null character in path" from
    /// the boxed FSX key).
    /// </summary>
    public static string? Text(object? value)
    {
        if (value is not string text) return null;
        var nul = text.IndexOf('\0');
        if (nul >= 0) text = text[..nul];
        text = text.Trim().Trim('"');
        return text.Length > 0 && text.IndexOfAny(Path.GetInvalidPathChars()) < 0 ? text : null;
    }

    private static IEnumerable<string> Clean(IEnumerable<string?> list) => list.Where(p => !string.IsNullOrWhiteSpace(p))
        .Select(p => Path.TrimEndingDirectorySeparator(p!.Trim().Trim('"'))).DistinctBy(p => p.ToUpperInvariant());

    public static FsxInstallation? Find(string? remembered = null) =>
        Candidates(remembered).Select(c => FsxInstallation.TryOpen(c, out _)).FirstOrDefault(f => f is not null);

    /// <summary>The folders to try, in order, without duplicates (not checked yet).</summary>
    public static IReadOnlyList<string> Candidates(string? remembered = null)
    {
        var list = new List<string?> { remembered };
        if (OperatingSystem.IsWindows())
        {
            list.Add(Registry(@"SOFTWARE\Microsoft\Microsoft Games\Flight Simulator - Steam Edition\10.0", "AppPath"));
            foreach (var steam in SteamFolders())
                foreach (var library in SteamLibraries(steam))
                    list.Add(Path.Combine(library, "steamapps", "common", "FSX"));
            list.Add(Registry(@"SOFTWARE\Microsoft\Microsoft Games\Flight Simulator\10.0", "SetupPath"));
            list.Add(Registry(@"SOFTWARE\Microsoft\Microsoft Games\Flight Simulator\10.0", "AppPath"));
        }
        var x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (x86.Length > 0)
        {
            list.Add(Path.Combine(x86, "Steam", "steamapps", "common", "FSX"));
            list.Add(Path.Combine(x86, "Microsoft Games", "Microsoft Flight Simulator X"));
        }
        return list.Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => Path.TrimEndingDirectorySeparator(p!.Trim().Trim('"')))
            .DistinctBy(p => p.ToUpperInvariant()).ToList();
    }

    /// <summary>The library folders listed in Steam's steamapps\libraryfolders.vdf (the Steam folder first).</summary>
    public static IEnumerable<string> SteamLibraries(string steamFolder)
    {
        yield return steamFolder;
        var vdf = Path.Combine(steamFolder, "steamapps", "libraryfolders.vdf");
        string text;
        try { text = File.Exists(vdf) ? File.ReadAllText(vdf) : ""; }
        catch (IOException) { yield break; }
        foreach (var path in ParseLibraryFolders(text)) yield return path;
    }

    /// <summary>The "path" values of a libraryfolders.vdf (backslashes are escaped in the file).</summary>
    public static IEnumerable<string> ParseLibraryFolders(string vdf) =>
        VdfPath().Matches(vdf).Select(m => m.Groups[1].Value.Replace(@"\\", @"\"));

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex VdfPath();

    private static IEnumerable<string> SteamFolders()
    {
        if (!OperatingSystem.IsWindows()) yield break;
        if (UserRegistry(@"Software\Valve\Steam", "SteamPath") is { } user) yield return user.Replace('/', '\\');
        if (Registry(@"SOFTWARE\Valve\Steam", "InstallPath") is { } machine) yield return machine;
    }

    /// <summary>A value under HKLM (64-bit and 32-bit views), then HKCU.</summary>
    private static string? Registry(string key, string name)
    {
        if (!OperatingSystem.IsWindows()) return null;
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var sub = root.OpenSubKey(key);
                if (Text(sub?.GetValue(name)) is { } value) return value;
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        return UserRegistry(key, name);
    }

    private static string? UserRegistry(string key, string name)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var sub = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key);
            return Text(sub?.GetValue(name));
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }
}
