namespace RodMachado.Msfs;

/// <summary>
/// A detected MSFS 2024 installation: where its user configuration lives
/// (UserCfg.opt, exe.xml) and where its packages are.
/// </summary>
/// <remarks>
/// The mod is for MSFS 2024 only, so it goes in <c>Packages\Community2024</c>: MSFS 2024 reads it (with a higher priority than
/// Community) and MSFS 2020 never does. <c>Packages\Community</c> is read by both simulators (SDK, Virtual File System).
/// </remarks>
public sealed record MsfsInstallation(string Edition, string ConfigFolder, string PackagesFolder)
{
    public const string CommunityFolderName = "Community2024";
    public const string SharedCommunityFolderName = "Community";

    /// <summary>The MSFS 2024-only Community folder, where the mod is installed.</summary>
    public string CommunityFolder => Path.Combine(PackagesFolder, CommunityFolderName);
    /// <summary>The Community folder that MSFS 2020 reads too: the mod never goes there.</summary>
    public string SharedCommunityFolder => Path.Combine(PackagesFolder, SharedCommunityFolderName);
    public string ExeXmlPath => Path.Combine(ConfigFolder, "exe.xml");

    /// <summary>Finds the Microsoft Store and Steam editions of MSFS 2024 installed for the current user.</summary>
    public static IReadOnlyList<MsfsInstallation> Detect() => Detect(
    [
        ("Microsoft Store", Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages", "Microsoft.Limitless_8wekyb3d8bbwe", "LocalCache")),
        ("Steam", Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft Flight Simulator 2024")),
    ]);

    /// <summary>
    /// Finds the MSFS 2020 installations of the current user (Microsoft Store, Steam, boxed): only to tell the user
    /// when MSFS 2020 shares the packages folder of MSFS 2024. Nothing is ever written for MSFS 2020.
    /// </summary>
    public static IReadOnlyList<MsfsInstallation> DetectMsfs2020()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Detect(
        [
            ("MSFS 2020 Microsoft Store", Path.Combine(local, "Packages", "Microsoft.FlightSimulator_8wekyb3d8bbwe", "LocalCache")),
            ("MSFS 2020 Steam", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft Flight Simulator")),
            ("MSFS 2020 boxed", Path.Combine(local, "MSFSPackages")),
        ]);
    }

    /// <summary>
    /// Why the mod cannot go in <paramref name="communityFolder"/>, or null when it can. MSFS 2024 only (4/12: "in
    /// MSFS 2020 questa mod non deve installarsi"): only a folder named Community2024, which MSFS 2020 never reads, and never
    /// inside the packages folder of an MSFS 2020 that MSFS 2024 does not share.
    /// </summary>
    public static string? FolderProblem(string communityFolder, IEnumerable<string>? msfs2020Packages = null,
        IEnumerable<string>? msfs2024Packages = null)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(communityFolder);
        var name = Path.GetFileName(trimmed);
        if (!string.Equals(name, CommunityFolderName, StringComparison.OrdinalIgnoreCase))
            return string.Equals(name, SharedCommunityFolderName, StringComparison.OrdinalIgnoreCase)
                ? $"'{communityFolder}' is a Community folder that MSFS 2020 reads too. The lessons are for MSFS 2024 only: use the {CommunityFolderName} folder next to it."
                : $"'{communityFolder}' is not a {CommunityFolderName} folder. The lessons are for MSFS 2024 only: use the {CommunityFolderName} folder of MSFS 2024.";
        var parent = Path.GetDirectoryName(trimmed);
        if (parent is not null && (msfs2020Packages ?? []).Any(p => SameFolder(p, parent))
            && !(msfs2024Packages ?? []).Any(p => SameFolder(p, parent)))
            return $"'{communityFolder}' is in the packages folder of MSFS 2020. The lessons are for MSFS 2024 only.";
        return null;
    }

    /// <summary>Which simulator is running: the instructor connects only to MSFS 2024, never to MSFS 2020.</summary>
    public static RunningSimulator Running()
    {
        static bool Is(string process)
        {
            var found = System.Diagnostics.Process.GetProcessesByName(process);
            foreach (var p in found) p.Dispose();
            return found.Length > 0;
        }
        return Is("FlightSimulator2024") ? RunningSimulator.Msfs2024 : Is("FlightSimulator") ? RunningSimulator.Msfs2020Only : RunningSimulator.None;
    }

    /// <summary>True when two packages folders are the same folder (MSFS 2020 and 2024 sharing one).</summary>
    public static bool SameFolder(string a, string b) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
        StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<MsfsInstallation> Detect(IEnumerable<(string Edition, string ConfigFolder)> candidates)
    {
        var found = new List<MsfsInstallation>();
        foreach (var (edition, configFolder) in candidates)
        {
            var userCfg = Path.Combine(configFolder, "UserCfg.opt");
            if (!File.Exists(userCfg)) continue;
            var packages = ParseInstalledPackagesPath(File.ReadAllText(userCfg));
            if (packages is not null)
                found.Add(new MsfsInstallation(edition, configFolder, packages));
        }
        return found;
    }

    /// <summary>
    /// The MSFS 2024 packages of the lesson aircraft, by AircraftProfile.Id. Names seen on the author's PC (Deluxe, 6/12), in
    /// StreamedPackages: every aircraft the user owns has its folder there from the installation of the simulator (all
    /// created on 15/11, flown or not), and the Standard edition's AI traffic has "passiveaircraft" packages with similar
    /// names (fs24-asobo-passiveaircraft-b737family): only the exact names count.
    /// </summary>
    public static IReadOnlyDictionary<string, string> AircraftPackages { get; } = new Dictionary<string, string>
    {
        ["C172"] = "fs24-asobo-aircraft-c172sp-classic",
        ["C172G1000"] = "fs24-asobo-aircraft-c172sp-as1000",
        ["BaronG58"] = "fs24-asobo-aircraft-baron-g58",
        ["B737Max8"] = "fs24-asobo-aircraft-b737max",
    };

    /// <summary>
    /// Which lesson aircraft the user's MSFS 2024 has, by AircraftProfile.Id: true (its package folder is there), false
    /// (the folders could be read and it is not there), null (nothing to read: no conclusion). Only folder names are read,
    /// in StreamedPackages and in Official*\&lt;store&gt; (bought on the Marketplace, or an older layout); never a file.
    /// With several packages folders (Store and Steam) an aircraft found in any of them counts.
    /// </summary>
    public static IReadOnlyDictionary<string, bool?> OwnedAircraft(IEnumerable<string> packagesFolders)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var readable = false;
        foreach (var packages in packagesFolders)
        {
            try
            {
                if (!Directory.Exists(packages)) continue;
                var roots = Directory.EnumerateDirectories(packages)
                    .Where(d => Path.GetFileName(d) is { } n && (n.Equals("StreamedPackages", StringComparison.OrdinalIgnoreCase)
                                                               || n.StartsWith("Official", StringComparison.OrdinalIgnoreCase)))
                    .ToList();
                foreach (var root in roots)
                {
                    readable = true;
                    foreach (var dir in Directory.EnumerateDirectories(root))
                    {
                        names.Add(Path.GetFileName(dir));
                        // Official\OneStore\<package>, Official2024\Steam\<package>
                        if (!Path.GetFileName(root).Equals("StreamedPackages", StringComparison.OrdinalIgnoreCase))
                            foreach (var inner in Directory.EnumerateDirectories(dir)) names.Add(Path.GetFileName(inner));
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return AircraftPackages.ToDictionary(p => p.Key, p => readable ? names.Contains(p.Value) : (bool?)null);
    }

    /// <summary>Extracts InstalledPackagesPath from the content of UserCfg.opt.</summary>
    public static string? ParseInstalledPackagesPath(string userCfgContent)
    {
        foreach (var rawLine in userCfgContent.Split('\n'))
        {
            var line = rawLine.Trim();
            if (!line.StartsWith("InstalledPackagesPath", StringComparison.OrdinalIgnoreCase)) continue;
            var value = line["InstalledPackagesPath".Length..].Trim().Trim('"');
            return value.Length > 0 ? value : null;
        }
        return null;
    }
}

/// <summary>The simulator found running (process FlightSimulator2024.exe or FlightSimulator.exe).</summary>
public enum RunningSimulator { None, Msfs2024, Msfs2020Only }
