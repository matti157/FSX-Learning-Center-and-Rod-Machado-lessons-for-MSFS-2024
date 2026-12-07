using RodMachado.FsxAssets;
using RodMachado.Installer;
using RodMachado.FsxAssets.Activities;
using RodMachado.Msfs;

// FsxLearningCenter.Installer        (no parameters: it finds FSX and MSFS 2024 by itself; without FSX installed, the FSX
//                                    DVD in the drive; --iso "<file>" for a disc image, read without mounting it, repeatable: DVD 1 and Acceleration)
// --drive X:                         with --source dvd: the drive of the disc (the graphical setup: a drop-down of the drives)
// --acceleration                     with the DVD: after DVD 1, asks for the Acceleration disc (the graphical setup: a tick box)
// --edition standard|deluxe|premium|aviator
//                                    the edition of MSFS 2024 (the graphical setup: a drop-down, filled from the aircraft found);
//                                    without it, the one of the last installation, else the one the aircraft found suggest
// --autostart yes|no                 MSFS 2024 starts the instructor (exe.xml); without it, the choice of the last installation
// --pilot "name"                     the pilot's name on the certificates (empty: none)
//                                    (yes the first time). The graphical setup: a tick box
// --source steam|boxed|dvd|iso       the source chosen by the user (the graphical setup offers steam and boxed only when
//                                    they are really installed, dvd only with an FSX disc in a drive)
// Builds Community2024\FsxLearningCenter_by_matti157 from the user's own FSX assets: MSFS 2024 only (MSFS 2020 never reads
// Community2024). Developer overrides, never needed: --fsx "<folder>", --community "<Community2024 folder>",
// --fs2002 "<folder>" | --fs2002 none. For the user: --fs2002 "<FS2002 CD 1 image>.iso" (5/12: only the image).
// Every run removes the previous installation first.

/// <summary>
/// The installer. FsxLearningCenter.Installer.exe runs it from the command line; the graphical setup
/// (FsxLearningCenter.Setup.exe) runs the same code in its process, with the console sent to its page.
/// </summary>
public static class InstallerProgram
{
public static int Main(string[] args)
{
string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

// the data of the version called "Rod Machado Lessons" (%LOCALAPPDATA%\RodMachadoLessons, until 7/12) moves to the new
// folder before anything reads it; not while MSFS 2024 is running (the installation stops below)
var installing = !args.Contains("--list-sources") && !args.Contains("--disc-extract");
if (installing && Directory.Exists(RodMachado.Lessons.ModInfo.LegacyDataFolder) && MsfsInstallation.Running() != RunningSimulator.Msfs2024)
{
    Console.WriteLine("Data of the previous version (Rod Machado Lessons):");
    InstructorInstall.CloseRunning(RodMachado.Lessons.ModInfo.LegacyDataFolder, line => Console.WriteLine(line));
    Console.WriteLine("  " + RodMachado.Lessons.ModInfo.MoveLegacyData());
}

var settings = UserSettings.Load();

// developer: files of a disc image, e.g. --disc-extract "FSX Disk 1.iso" "*uires\*.bmp" "C:\out" (the logos of the themes)
if (Option("--disc-extract") is { } discImage)
{
    var at = Array.IndexOf(args, "--disc-extract");
    if (at + 3 >= args.Length) { Console.Error.WriteLine("--disc-extract \"<image>\" \"<pattern>\" \"<folder>\""); return 1; }
    using var disc = new RodMachado.FsxAssets.Disc.IsoFiles(discImage);
    Console.WriteLine($"{FsxDisc.ExtractMatching(disc, args[at + 2], args[at + 3], line => Console.WriteLine(line))} files written to {args[at + 3]}");
    return 0;
}

// the graphical setup asks what is on this PC before showing its pages
if (args.Contains("--list-sources"))
{
    Console.WriteLine("@@SOURCES " + System.Text.Json.JsonSerializer.Serialize(ListSources(settings)));
    return 0;
}

// MSFS 2024 must be closed: its packages, its exe.xml and the instructor it started are replaced
if (MsfsInstallation.Running() == RunningSimulator.Msfs2024)
{
    Console.Error.WriteLine("Cannot install while MSFS 2024 is running: close it and run the setup again.");
    return 6;
}

// FSX: found by itself (the folder of the last installation, Steam Edition, boxed)
FsxInstallation? fsx;
if (Option("--fsx") is { } fsxPath)
{
    fsx = FsxInstallation.TryOpen(fsxPath, out var missing);
    if (fsx is null)
    {
        Console.Error.WriteLine("This does not look like an FSX installation. Missing folders:");
        foreach (var folder in missing)
            Console.Error.WriteLine($"  - {folder}");
        return 2;
    }
}
else
{
    var isos = args.Select((a, i) => (a, i)).Where(x => x.a == "--iso" && x.i + 1 < args.Length).Select(x => args[x.i + 1]).ToList();
    var installed = FsxLocator.FindInstalled();
    var discs = FsxDisc.OpticalDrives().Select(r => FsxDisc.Open(new RodMachado.FsxAssets.Disc.DriveFiles(r))).OfType<FsxDisc>().ToList();
    // the sources the setup can offer: an installed FSX only when it is really there, the DVD only when it is in a drive
    Console.WriteLine("FSX sources:");
    Console.WriteLine($"  steam: {installed.FirstOrDefault(i => i.Kind == FsxLocator.SourceKind.Steam)?.Fsx.Root ?? "not installed"}");
    Console.WriteLine($"  boxed: {installed.FirstOrDefault(i => i.Kind == FsxLocator.SourceKind.Boxed)?.Fsx.Root ?? "not installed"}");
    Console.WriteLine($"  dvd:   {(discs.Count == 0 ? "no FSX disc in the drives" : string.Join(", ", discs.Select(d => d.Source.Name + (d.HasLessons ? " (DVD 1)" : " (Acceleration)"))))}");
    var drive = Option("--drive");
    var source = Option("--source")?.ToLowerInvariant() ?? (args.Contains("--disc") || drive is not null ? "dvd" : isos.Count > 0 ? "iso" : null);
    switch (source)
    {
        case "steam" or "boxed":
            var kind = source == "steam" ? FsxLocator.SourceKind.Steam : FsxLocator.SourceKind.Boxed;
            fsx = installed.FirstOrDefault(i => i.Kind == kind)?.Fsx;
            if (fsx is null) { Console.Error.WriteLine($"FSX ({source}) is not installed on this PC."); return 2; }
            break;
        case "dvd":
            fsx = null;
            isos.Clear();
            break;
        case "iso":
            if (isos.Count == 0) { Console.Error.WriteLine("Pass the disc image with --iso \"<file>\"."); return 2; }
            fsx = null;
            break;
        case null:
            // no choice: the FSX of the last installation, else Steam, else boxed, else the disc
            fsx = settings.FsxFolder is { } f && f != FsxDiscFolder() ? FsxInstallation.TryOpen(f, out _) : null;
            fsx ??= installed.FirstOrDefault()?.Fsx;
            break;
        default:
            Console.Error.WriteLine("--source is steam, boxed, dvd or iso.");
            return 1;
    }
    if (fsx is null)
    {
        // no FSX installed (or ISOs given): the FSX discs, DVD 1 first, then Acceleration over it
        var (fromDiscs, code) = FromDiscs(isos, drive, args.Contains("--acceleration"), args.Contains("--gui"));
        if (fromDiscs is null) return code;
        fsx = fromDiscs;
    }
}
Console.WriteLine($"FSX: {fsx.Root}");

// MSFS 2024 only: the package goes in Community2024, the folder MSFS 2020 never reads (never in Community, shared by both).
// Found by itself; with both the Store and the Steam edition, it goes in both.
var msfs2020 = MsfsInstallation.DetectMsfs2020();
var msfs2024 = MsfsInstallation.Detect()
    .DistinctBy(m => Path.TrimEndingDirectorySeparator(m.PackagesFolder).ToUpperInvariant()).ToList();
List<string> communities;
if (Option("--community") is { } chosen)
{
    if (MsfsInstallation.FolderProblem(chosen, msfs2020.Select(m => m.PackagesFolder), msfs2024.Select(m => m.PackagesFolder)) is { } problem)
    {
        Console.Error.WriteLine(problem);
        return 3;
    }
    communities = [chosen];
}
else
{
    if (msfs2024.Count == 0)
    {
        Console.Error.WriteLine(msfs2020.Count > 0
            ? "Only MSFS 2020 was found: Rod Machado's lessons are for MSFS 2024 only."
            : "MSFS 2024 not found. Start MSFS 2024 once (it writes where its packages are), close it and run the installer again.");
        return 3;
    }
    foreach (var msfs in msfs2024)
    {
        Console.WriteLine($"MSFS 2024 ({msfs.Edition}): {msfs.CommunityFolder}");
        foreach (var shared in msfs2020.Where(old => MsfsInstallation.SameFolder(old.PackagesFolder, msfs.PackagesFolder)))
            Console.WriteLine($"  {shared.Edition} uses the same packages folder: the lessons go in {MsfsInstallation.CommunityFolderName}, which MSFS 2020 never reads");
    }
    communities = msfs2024.Select(m => m.CommunityFolder).ToList();
}
// MSFS 2024 creates Community2024 at startup (Sim Update 4 and later): if it is not there yet, the installer creates it
foreach (var folder in communities) Directory.CreateDirectory(folder);
var community = communities[0];

// The edition of MSFS 2024 and the lesson aircraft found in it (fasi finali §7): the C172 lessons fly the C172 G1000 when
// the Classic is missing; without the Baron G58 or the 737 MAX 8 their lessons are not installed (6/12)
var packageFolders = Option("--community") is { } chosenCommunity
    ? [Directory.GetParent(Path.TrimEndingDirectorySeparator(chosenCommunity))?.FullName ?? chosenCommunity]
    : msfs2024.Select(m => m.PackagesFolder).ToList();
var owned = MsfsInstallation.OwnedAircraft(packageFolders);
var editionChoice = Option("--edition");
var edition = LessonPlan.Parse(editionChoice) ?? LessonPlan.Parse(settings.MsfsEdition) ?? LessonPlan.Guess(owned) ?? MsfsEdition.Deluxe;
Console.WriteLine($"MSFS 2024 edition: {LessonPlan.Name(edition)}"
    + (editionChoice is not null ? "" : settings.MsfsEdition is not null ? " (as the last time)" : LessonPlan.Guess(owned) is not null ? " (from the aircraft found)" : " (assumed)"));
foreach (var (id, found) in owned)
    Console.WriteLine($"  {RodMachado.Lessons.AircraftProfile.FindById(id)!.MsfsName}: {(found is null ? "cannot tell" : found.Value ? "found" : "not found")}"
        + $"{(LessonPlan.Includes(edition, id) ? $", in the {LessonPlan.Name(edition)} edition" : "")}");
var plan = LessonPlan.For(edition, owned, ActivityPackageBuilder.HasTemplates(RodMachado.Lessons.AircraftProfile.C172G1000));
RodMachado.Lessons.AircraftProfile.C172 = LessonPlan.C172Of(plan) ?? RodMachado.Lessons.AircraftProfile.C172Classic;
foreach (var row in LessonPlan.Summary(plan))
    Console.WriteLine($"  {row.Level} ({row.Lessons}): {row.Text}");
if (RodMachado.Lessons.AircraftProfile.C172 == RodMachado.Lessons.AircraftProfile.C172G1000)
    Console.WriteLine("WARNING: no Cessna 172 Classic in your MSFS 2024: the C172 lessons fly the Cessna 172 G1000. Rod describes the classic instruments; the lessons tell you where they are on the G1000.");

var writer = new CommunityPackageWriter(Path.Combine(community, CommunityPackageWriter.PackageFolderName));
try
{
    writer.RemovePrevious();
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
{
    Console.Error.WriteLine($"Cannot remove the previous installation: {ex.Message}");
    Console.Error.WriteLine("If MSFS 2024 is running, close it and run the installer again.");
    return 4;
}
Directory.CreateDirectory(writer.PackageFolder);
// the package of the old name (Community2024\RodMachadoLessons_by_matti157, until 7/12) in every MSFS 2024 installation
foreach (var folder in communities)
{
    var old = new CommunityPackageWriter(Path.Combine(folder, CommunityPackageWriter.LegacyPackageFolderName));
    if (!Directory.Exists(old.PackageFolder)) continue;
    try { old.RemovePrevious(); Console.WriteLine($"Package of the previous version removed: {old.PackageFolder}"); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
    { Console.WriteLine($"WARNING: package of the previous version not removed ({ex.Message}): delete {old.PackageFolder}"); }
}

// Rod's clips that FSX lacks (Student 3 and 5), from the image of FS2002 CD 1 (SOUND.CAB) if the user has one, or from
// an FS2002 folder (developer). Optional; the clips taken from the image stay in %LOCALAPPDATA%\FsxLearningCenter\fs2002,
// remembered for the next runs ("--fs2002 none" forgets them).
var fs2002 = Option("--fs2002") ?? settings.Fs2002Folder;
if (string.Equals(fs2002, "none", StringComparison.OrdinalIgnoreCase)) fs2002 = null;
if (fs2002 is not null && fs2002.EndsWith(".iso", StringComparison.OrdinalIgnoreCase))
    fs2002 = Fs2002FromImage(fs2002);
if (fs2002 is not null && Directory.Exists(fs2002))
{
    var added = fsx.AddFs2002Clips(fs2002);
    var lacking = FsxInstallation.Fs2002OnlyClips.Count(c => FsxInstallation.ResolveCaseInsensitive(fsx.LessonSoundsFolder, c + ".wav") is null);
    Console.WriteLine($"FS2002: {fs2002} ({added.Count} clips added: {string.Join(", ", added.Select(Path.GetFileNameWithoutExtension))}; FSX lacked {lacking})");
    // the bridge plays only the clips of its clips.txt (compiled into RML_Bridge.spb)
    foreach (var clip in added.Where(c => RodMachado.Msfs.BridgeClips.Find(Path.GetFileName(c)) is null))
        Console.WriteLine($"  WARNING: {Path.GetFileName(clip)} is not in the bridge (msfs/bridge/clips.txt): it will not be heard");
}
else if (fs2002 is not null) { Console.WriteLine($"FS2002: {fs2002} not found, skipped"); fs2002 = null; }
else Console.WriteLine("FS2002: none (Student 3 and 5 keep the text where FSX has no clip)");

// Voice clips: installed next to the mission bridge (see ActivityPackageBuilder)
Console.WriteLine($"Voice clips: {fsx.VoiceClips().Count()}");

// Activities (Activities > Custom content > Learning Center)
// Navaids missing from the MSFS 2024 navdata: NDBs and marker beacons of the FSX lessons (msfs/navaids)
var navaids = Path.Combine(AppContext.BaseDirectory, "navaids", "RML_Navaids.bgl");
if (File.Exists(navaids))
{
    writer.AddFile(navaids, "scenery/matti157/RML_Navaids.bgl");
    Console.WriteLine($"Navaids: {navaids}");
}
else Console.WriteLine("Navaids: not found (NDBs and marker beacons of the lessons missing in MSFS 2024)");

// EFIS hoops of Student 6a (msfs/hoops): the SimObject "RML Hoop", compiled by the developer if available
var hoopsCompiled = Path.Combine(AppContext.BaseDirectory, "hoops", "compiled");
var hoopsSource = Path.Combine(AppContext.BaseDirectory, "hoops", "source");
var hoops = Directory.Exists(hoopsCompiled) && Directory.EnumerateFiles(hoopsCompiled, "*", SearchOption.AllDirectories).Any() ? hoopsCompiled
          : Directory.Exists(hoopsSource) ? hoopsSource : null;
if (hoops is not null)
{
    foreach (var file in Directory.EnumerateFiles(hoops, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != ".keep"))
        writer.AddFile(file, "SimObjects/Misc/RML_Hoop/" + Path.GetRelativePath(hoops, file).Replace('\\', '/'));
    Console.WriteLine($"EFIS hoops: {(hoops == hoopsCompiled ? "compiled" : "uncompiled sources")} ({hoops})");
}
else Console.WriteLine("EFIS hoops: not found (Student 6a without hoops)");

// Local copy of the FSX files the instructor needs (20/11: the mod works without FSX after the installation)
Console.WriteLine($"Local copy of the FSX files: {FsxLocalCopy.DefaultFolder}");
try { Console.WriteLine($"  {FsxLocalCopy.Create(fsx, FsxLocalCopy.DefaultFolder, line => Console.WriteLine(line))} files copied"); }
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Cannot copy the FSX files: {ex.Message}");
    Console.Error.WriteLine("If the instructor is running, close it and run the installer again.");
    return 5;
}

// Toolbar panel of the command center (msfs/panel): a frame around the instructor's local web page.
// settings.json (port, token) is shared with the instructor; config.js tells the panel where to look.
settings.FsxFolder = fsx.Root == FsxDiscFolder() ? null : fsx.Root;
settings.FsxSource = fsx.Root == FsxDiscFolder() ? (args.Contains("--iso") ? "iso" : "dvd")
    : FsxLocator.IsSteamFolder(fsx.Root) ? "steam" : "boxed";
settings.Fs2002Folder = fs2002 is null ? null : Path.GetFullPath(fs2002);
settings.CommunityFolder = community;
settings.MsfsEdition = LessonPlan.Key(edition);
// The instructor (step 2, 7/12): installed next to the user's data, started by MSFS 2024 through exe.xml unless the
// user turned it off; a Start menu shortcut in any case
var autoStart = Option("--autostart") is { } autoStartChoice ? !autoStartChoice.Equals("no", StringComparison.OrdinalIgnoreCase) : settings.AutoStart;
settings.AutoStart = autoStart;
// the pilot's name on the certificates (step 7): from the setup; without the option, the one of the last installation
if (Option("--pilot") is { } pilot) settings.PilotName = string.IsNullOrWhiteSpace(pilot) ? null : pilot.Trim();
Console.WriteLine($"Instructor: {InstructorInstall.AppFolder}");
if (InstructorInstall.Source() is { } instructorSource)
{
    try
    {
        Console.WriteLine($"  {InstructorInstall.Copy(instructorSource, line => Console.WriteLine(line))} files from {instructorSource}");
        InstructorInstall.Register(msfs2024, autoStart, line => Console.WriteLine(line));
        Console.WriteLine(autoStart ? "  MSFS 2024 starts it and closes it" : $"  automatic start off: start \"{RodMachado.Lessons.ModInfo.LongName}\" from the Start menu before a lesson");
        InstructorInstall.StartMenuShortcut(line => Console.WriteLine(line));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"Cannot install the instructor: {ex.Message}");
        return 7;
    }
}
else
{
    // without the instructor the lessons have no Rod, no panel and no logbook, and the Start menu shortcut and the
    // automatic start would point to nothing: the installation stops here (7/12)
    Console.Error.WriteLine("Cannot install the instructor: it was not found next to the setup (developers: build RodMachado.Instructor)");
    return 7;
}
settings.C172Aircraft = RodMachado.Lessons.AircraftProfile.C172.Id;
try { settings.Save(); } catch (IOException ex) { Console.WriteLine($"Settings not saved: {ex.Message}"); }
var panelSpb = Path.Combine(AppContext.BaseDirectory, "panel", "RodMachadoLessons.spb");
var panelUi = Path.Combine(AppContext.BaseDirectory, "panel", "html_ui");
if (File.Exists(panelSpb) && Directory.Exists(panelUi))
{
    writer.AddFile(panelSpb, "InGamePanels/RodMachadoLessons.spb");
    foreach (var file in Directory.EnumerateFiles(panelUi, "*", SearchOption.AllDirectories))
        writer.AddFile(file, "html_ui/" + Path.GetRelativePath(panelUi, file).Replace('\\', '/'));
    writer.AddText("html_ui/InGamePanels/RodMachadoLessons/config.js", settings.PanelConfigScript());
    Console.WriteLine($"Toolbar panel: installed (instructor page on port {settings.Port})");
    if (Directory.Exists(Path.Combine(panelUi, "efb_ui")))
        Console.WriteLine("EFB app: installed (\"FSX Learning Center\" in the tablet)");
}
else Console.WriteLine("Toolbar panel: not compiled yet (msfs/panel), the command center is in the desktop window and in the browser");

// Mission bridge (developer-compiled RML_Bridge.spb shipped next to the installer, optional)
var bridgeSpb = Path.Combine(AppContext.BaseDirectory, "bridge", "RML_Bridge.spb");
Console.WriteLine(File.Exists(bridgeSpb) ? $"Mission bridge: {bridgeSpb}" : "Mission bridge: not found (activities without native audio/highlight)");

// Airports and navaids of MSFS 2024 for the charts in the pictures of the activities (msfs/charts, from the instructor's "chartdata")
var chartFile = Path.Combine(AppContext.BaseDirectory, "charts", "chartdata.json");
var chart = File.Exists(chartFile) ? RodMachado.Lessons.MapData.FromJson(File.ReadAllText(chartFile)) : null;
Console.WriteLine(chart is null ? "Charts: no data (the pictures show the start only)"
    : $"Charts: {chart.Airports.Count} airports, {chart.Navaids.Count} navaids");
foreach (var title in new ActivityPackageBuilder(fsx, writer, bridgeSpb, chart).Build(plan.Where(p => p.Flown is not null).Select(p => p.Lesson).ToList()))
    Console.WriteLine($"Activity: {title}");

// the name of the mod (7/12)
writer.WriteMetadata(RodMachado.Lessons.ModInfo.LongName, "0.1.0");
Console.WriteLine($"Package written: {writer.PackageFolder}");
// the same package in the other MSFS 2024 installations (Store and Steam both installed)
foreach (var other in communities.Skip(1))
{
    var copy = new CommunityPackageWriter(Path.Combine(other, CommunityPackageWriter.PackageFolderName));
    try
    {
        copy.RemovePrevious();
        foreach (var file in Directory.EnumerateFiles(writer.PackageFolder, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(copy.PackageFolder, Path.GetRelativePath(writer.PackageFolder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
        Console.WriteLine($"Package written: {copy.PackageFolder}");
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
    {
        Console.Error.WriteLine($"Cannot write {copy.PackageFolder}: {ex.Message}");
    }
}
Console.WriteLine("Restart MSFS 2024, then look in Activities > Custom content.");
// the files taken from the disc are now in the package and in the local copy: the folder is not needed any more
if (fsx.Root == FsxDiscFolder())
    Folders.TryDelete(FsxDiscFolder());

return 0;

// ---------------------------------------------------------------- FSX from its discs (DVD in the drive or ISO)

static string FsxDiscFolder() => Path.Combine(UserSettings.DefaultFolder, "fsx-disc");

static (FsxInstallation? Fsx, int Code) FromDiscs(IReadOnlyList<string> isos, string? drive, bool acceleration, bool gui)
{
    var sources = new List<RodMachado.FsxAssets.Disc.IDiscFiles>();
    try
    {
        // disc images are read directly (DiscUtils), without mounting them in Windows (5/12)
        foreach (var iso in isos)
        {
            if (!File.Exists(iso)) { Console.Error.WriteLine($"{iso} does not exist."); return (null, 2); }
            try { sources.Add(new RodMachado.FsxAssets.Disc.IsoFiles(iso)); }
            catch (Exception e) when (e is IOException or InvalidDataException)
            {
                Console.Error.WriteLine($"Cannot read the disc image {iso}: {e.Message}");
                return (null, 2);
            }
        }
        if (isos.Count == 0)
        {
            var roots = drive is null ? FsxDisc.OpticalDrives().ToList() : [DriveRoot(drive)];
            sources.AddRange(roots.Select(r => new RodMachado.FsxAssets.Disc.DriveFiles(r)));
        }
        var discs = new List<FsxDisc>();
        foreach (var source in sources)
        {
            if (FsxDisc.Open(source) is { } disc) discs.Add(disc);
            else Console.WriteLine($"{source.Name}: no files for the lessons on this disc (FSX disc 2, or not an FSX disc): ignored");
        }
        var first = discs.FirstOrDefault(d => d.HasLessons);
        if (first is null)
        {
            Console.Error.WriteLine(discs.Count > 0 || sources.Count > 0
                ? "FSX DVD 1 not found: insert FSX DVD 1 (or pass its image with --iso) and run the installer again."
                : "FSX not found: it is not installed and there is no FSX DVD in the drive. Insert FSX DVD 1, or pass its image with --iso \"<file>\".");
            return (null, 2);
        }
        var folder = FsxDiscFolder();
        Folders.Delete(folder);
        void Take(FsxDisc disc)
        {
            Console.WriteLine($"FSX disc {disc.Source.Name} ({disc.Msi}): {disc.Files.Count} files for the lessons");
            Console.WriteLine($"  {disc.Extract(folder, line => Console.WriteLine(line))} files taken");
        }
        Take(first);
        var more = discs.Where(d => !d.HasLessons).ToList();
        foreach (var disc in more) Take(disc);

        // "I have the Acceleration disc too" (the graphical setup: a tick box): one drive, so the disc is changed now
        if (acceleration && more.Count == 0 && isos.Count == 0)
        {
            var root = first.Source.Name;
            while (true)
            {
                // the graphical setup shows a dialog for this line and answers on the standard input
                if (gui) Console.WriteLine($"@@ASK acceleration {root}");
                else Console.Write($"Insert the Acceleration disc in {root} and press Enter (S + Enter to skip): ");
                var answer = Console.ReadLine();
                if (answer is null || answer.Trim().Equals("s", StringComparison.OrdinalIgnoreCase)) break;
                using var source = new RodMachado.FsxAssets.Disc.DriveFiles(root);
                if (FsxDisc.Open(source) is { HasLessons: false } second) { Take(second); break; }
                Console.WriteLine("  this is not the Acceleration disc (or the drive is not ready yet)");
            }
        }

        var fsx = FsxInstallation.TryOpen(folder, out var missing);
        if (fsx is null)
        {
            Console.Error.WriteLine("The files taken from the disc are incomplete. Missing folders:");
            foreach (var m in missing) Console.Error.WriteLine($"  - {m}");
            return (null, 2);
        }
        return (fsx, 0);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
    {
        Console.Error.WriteLine($"Cannot read the FSX disc: {e.Message}");
        return (null, 2);
    }
    finally
    {
        foreach (var source in sources) source.Dispose();
    }
}

// The 7 clips from the image of FS2002 CD 1: SOUND.CAB (LZX, not indexed by an MSI), sound\lessons\s3-61.wav … s5-15.wav
// (setup-clip-fs2002.md). Returns the folder with sound\lessons, or null.
static string? Fs2002FromImage(string iso)
{
    var folder = Path.Combine(UserSettings.DefaultFolder, "fs2002");
    var temp = Path.Combine(Path.GetTempPath(), "rml-fs2002-" + Guid.NewGuid().ToString("N"));
    try
    {
        using var disc = new RodMachado.FsxAssets.Disc.IsoFiles(iso);
        var cab = disc.RootFiles().FirstOrDefault(n => n.Equals("SOUND.CAB", StringComparison.OrdinalIgnoreCase));
        if (cab is null) { Console.WriteLine($"FS2002: {Path.GetFileName(iso)} is not FS2002 CD 1 (no SOUND.CAB), skipped"); return null; }
        Console.WriteLine($"FS2002: {Path.GetFileName(iso)}, taking Rod's clips from {cab}...");
        var local = disc.LocalPath(cab);
        Directory.CreateDirectory(temp);
        try { FsxDisc.Expand(local, "*", temp); }
        finally { disc.Release(local); }
        var wanted = new HashSet<string>(FsxInstallation.Fs2002OnlyClips.Select(c => c + ".wav"), StringComparer.OrdinalIgnoreCase);
        var sounds = Path.Combine(folder, "sound", "lessons");
        Folders.Delete(folder);
        Directory.CreateDirectory(sounds);
        var taken = 0;
        foreach (var file in Directory.EnumerateFiles(temp, "*.wav", SearchOption.AllDirectories).Where(f => wanted.Contains(Path.GetFileName(f))))
        {
            var to = Path.Combine(sounds, Path.GetFileName(file).ToLowerInvariant());
            File.Copy(file, to, overwrite: true);
            File.SetAttributes(to, FileAttributes.Normal);
            taken++;
        }
        if (taken == 0) { Console.WriteLine("FS2002: Rod's clips not found in SOUND.CAB, skipped"); return null; }
        return folder;
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
    {
        Console.WriteLine($"FS2002: cannot read {Path.GetFileName(iso)} ({e.Message}), skipped");
        return null;
    }
    finally { Folders.TryDelete(temp); }
}

// What the graphical setup can offer: installed FSX by kind, the DVD drives and their disc, FS2002, MSFS 2024
static object ListSources(UserSettings settings)
{
    var installed = FsxLocator.FindInstalled();
    var drives = FsxDisc.AllOpticalDrives().Select(root =>
    {
        string? disc = null;
        try
        {
            if (new DriveInfo(root).IsReady && FsxDisc.Open(new RodMachado.FsxAssets.Disc.DriveFiles(root)) is { } d)
                disc = d.HasLessons ? "FSX DVD 1" : "Acceleration";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return new { root, disc };
    }).ToList();
    var msfs2020 = MsfsInstallation.DetectMsfs2020();
    var msfs = MsfsInstallation.Detect().DistinctBy(m => Path.TrimEndingDirectorySeparator(m.PackagesFolder).ToUpperInvariant()).ToList();
    var owned = MsfsInstallation.OwnedAircraft(msfs.Select(m => m.PackagesFolder));
    var g1000Ready = ActivityPackageBuilder.HasTemplates(RodMachado.Lessons.AircraftProfile.C172G1000);
    return new
    {
        steam = installed.FirstOrDefault(i => i.Kind == FsxLocator.SourceKind.Steam)?.Fsx.Root,
        boxed = installed.FirstOrDefault(i => i.Kind == FsxLocator.SourceKind.Boxed)?.Fsx.Root,
        last = settings.FsxSource,
        drives,
        // the clips already taken from an FS2002 image (or a developer's folder): the image is not needed again
        fs2002 = settings.Fs2002Folder is { } f2 && Directory.Exists(f2) ? f2 : null,
        theme = settings.Theme,
        msfs = msfs.Select(m => new { edition = m.Edition, community = m.CommunityFolder }),
        // §7: the aircraft found, the edition (the last one chosen, else the one they suggest) and, for each edition, what
        // gets installed (the setup page shows it and follows its drop-down)
        aircraft = owned.ToDictionary(o => o.Key, o => o.Value),
        edition = (LessonPlan.Parse(settings.MsfsEdition) is { } last ? LessonPlan.Key(last) : null)
            ?? (LessonPlan.Guess(owned) is { } guess ? LessonPlan.Key(guess) : null),
        editionGuessed = settings.MsfsEdition is null && LessonPlan.Guess(owned) is not null,
        // 7/12: with the aircraft found deciding everything, the page shows them instead of the drop-down
        editionMatters = LessonPlan.EditionMatters(owned, g1000Ready),
        found = LessonPlan.FoundNames(owned),
        editions = LessonPlan.Editions.Select(e => new
        {
            key = LessonPlan.Key(e),
            name = LessonPlan.Name(e),
            rows = LessonPlan.Summary(LessonPlan.For(e, owned, g1000Ready))
                .Select(r => new { level = r.Level, lessons = r.Lessons, status = r.Status, text = r.Text }),
        }),
        msfs2020Shared = msfs.Any(m => msfs2020.Any(o => MsfsInstallation.SameFolder(o.PackagesFolder, m.PackagesFolder))),
        autoStart = settings.AutoStart,
        pilotName = settings.PilotName,
    };
}

// "E", "E:", "E:\" all mean the root of drive E
static string DriveRoot(string drive)
{
    var letter = drive.Trim().TrimEnd('\\', ':');
    return letter.Length == 1 ? letter.ToUpperInvariant() + @":\" : drive;
}
}
}
