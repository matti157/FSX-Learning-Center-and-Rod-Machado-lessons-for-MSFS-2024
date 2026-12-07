using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using RodMachado.Abl;
using RodMachado.FsxAssets.Activities;
using RodMachado.FsxAssets.Flights;
using RodMachado.FsxAssets;
using RodMachado.FsxAssets.Navigation;
using RodMachado.FsxAssets.Patches;
using RodMachado.Lessons;
using RodMachado.LessonBench;

// Usage: LessonBench <FSX root or local copy> <repo root> [--coverage fsx|msfs] [--lesson Id[,Id]] [--out dir] [--hours h]
var argList = args.ToList();
string Opt(string name, string fallback)
{
    var i = argList.IndexOf(name);
    return i >= 0 && i + 1 < argList.Count ? argList[i + 1] : fallback;
}
if (argList.Count < 2) { Console.Error.WriteLine("LessonBench <fsxRoot> <repoRoot> [--coverage fsx|msfs] [--lesson Id,...] [--out dir] [--hours 3]"); return 2; }
var fsxRoot = argList[0];
var repo = argList[1];
var coverage = Opt("--coverage", "fsx").Equals("msfs", StringComparison.OrdinalIgnoreCase) ? Coverage.Msfs : Coverage.Fsx;
var outDir = Opt("--out", Path.Combine(Environment.CurrentDirectory, "bench-" + coverage.ToString().ToLowerInvariant()));
var maxHours = double.Parse(Opt("--hours", "3"), CultureInfo.InvariantCulture);
TryAutopilotSection = argList.Contains("--old-autopilot-section");
var jumpNumber = int.Parse(Opt("--jump", "0"));   // 1: Ctrl+Shift+J, 2: Ctrl+Shift+K (LessonTestJump), 10 s after the start
var only = Opt("--lesson", "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
Directory.CreateDirectory(outDir);

var world = new BenchWorld(Path.Combine(repo, "msfs", "compat", "fsx-navaids.json"),
    new[] { Opt("--mapdata", ""), Path.Combine(fsxRoot, "..", "mapdata.json") }.FirstOrDefault(File.Exists))
{ Coverage = coverage };
var magdec = FsxMagneticVariation.Load(fsxRoot);
Func<double, double, double> magVar = magdec is null ? (_, _) => 17 : magdec.At;
var clips = WavDurations.FromFolder(Path.Combine(fsxRoot, "sound", "lessons"));
var summary = new StringBuilder();
summary.AppendLine($"# Lesson bench, coverage {coverage}, {DateTime.Now:yyyy-MM-dd HH:mm}");
summary.AppendLine($"(MSFS runways: {world.Runways.Count}, FSX navaids: {world.Navaids.Count}, airports: {world.Airports.Count})");
summary.AppendLine();

foreach (var lesson in LessonCatalog.All.Where(l => only.Count == 0 || only.Contains(l.Id)))
{
    var result = RunLesson(lesson);
    summary.AppendLine(result);
    Console.WriteLine(result.Split('\n')[0]);
}
File.WriteAllText(Path.Combine(outDir, "summary.md"), summary.ToString());
Console.WriteLine($"report: {Path.Combine(outDir, "summary.md")}");
return 0;

string RunLesson(LessonDefinition lesson)
{
    var lessons = Path.Combine(fsxRoot, "lessons");
    var relative = LessonCatalog.ScriptPath(lesson);
    var path = FsxInstallation.ResolveCaseInsensitive(lessons, relative) ?? throw new FileNotFoundException(relative);
    var (source, patches) = AblPatcher.Apply(relative, AblSource.ReadFile(path));
    var logLines = new List<string>();
    BenchSim? simRef = null;
    void Log(string line) => logLines.Add($"{simRef?.Time ?? 0,8:0.0} {line}");
    foreach (var p in patches.Where(p => !p.Applied)) Log($"patch {p.Patch.Id}: NOT applied");
    if (SceneryCorrections.IsKpwtLesson(relative)) source = SceneryCorrections.ShiftKpwtScript(source).Text;
    if (RunwayPolygons.Applies(relative)) source = RunwayPolygons.Correct(source).Text;

    var sim = new BenchSim(world, lesson.Profile, magVar);
    simRef = sim;
    var flt = FltDocument.Load(FsxInstallation.ResolveCaseInsensitive(lessons, lesson.FsxFlight)!);
    var apStart = StartFromFlight(sim, flt, lesson);
    var runner = new LessonRunner(source, Path.GetFileName(path), new Difficulty.Resolver(new FolderIncludeResolver(fsxRoot), LessonDifficulty.Normal), sim, clips, Log);
    runner.Context.FsxMagneticVariation = magdec is null ? null : magdec.At;
    if (apStart is not null) runner.Context.Autopilot.LoadFromFlight(apStart);

    // state names and their source
    var stateNames = runner.Script.Constants.Where(c => c.Name.StartsWith("Case", StringComparison.OrdinalIgnoreCase))
        .GroupBy(c => c.Value.AsString).ToDictionary(g => g.Key, g => g.First().Name);
    var bodies = CaseBodies(source);
    var pilot = new Pilot(sim, runner, world, Log) { StateSource = n => bodies.GetValueOrDefault(n, ""), PlanAltitude = Copioni.Altitudes(lesson.Id), PlanTrack = Copioni.Track(lesson.Id), AnticipatePower = lesson.Id.EndsWith("Checkride"),
        TakeoffConfig = Copioni.TakeoffConfig(lesson.Id), TakeoffN1 = Copioni.TakeoffN1(lesson.Id) };

    const double dt = 0.1;
    var maxTime = maxHours * 3600;
    string state = "", stateSince = "";
    double stateAt = 0, finishedAt = double.NaN;
    var timeline = new List<string>();
    var stuck = "";
    var lastWarn = new Dictionary<string, int>();
    var textCount = 0;
    var jumped = false;
    var startedAt = 0.0;
    while (sim.Time < maxTime)
    {
        var name = stateNames.GetValueOrDefault(runner.State, runner.State);
        if (name != state)
        {
            timeline.Add($"{sim.Time,7:0} {name}");
            Log($"=== state {name}  (alt {sim.AltFt:0} ias {sim.Ias:0} hdgT {sim.HeadingTrue:000} {(sim.OnGround ? "ground" : "air")})");
            state = name;
            stateAt = sim.Time;
        }
        if (jumpNumber > 0 && !jumped && runner.Started && sim.Time > startedAt + 10)
        {
            jumped = true;
            if ((jumpNumber == 2 ? LessonTestJump.Second(lesson.Id) : LessonTestJump.For(lesson.Id)) is { } jump)
            {
                (sim.Lat, sim.Lon) = LessonTestJump.Destination(sim.StartLat, sim.StartLon, jump.BearingTrue, jump.DistanceNm);
                (sim.AltFt, sim.HeadingTrue, sim.OnGround, sim.Vs, sim.Bank) = (jump.AltFeet, jump.HeadingTrue, false, 0, 0);
                sim.Ias = jump.Knots / (1 + 0.02 * jump.AltFeet / 1000);
                sim.Gear = jump.GearDown || !sim.Perf.Retractable ? 1 : 0;
                sim.Flaps = jump.FlapsIndex;
                sim.ParkingBrake = 0;
                for (var e = 0; e < 2; e++) sim.Throttle[e] = jump.Throttle;
                if (jump.Obs1 is { } obs) sim.Nav1Obs = obs;
                runner.Context.Sound.StopAll();
                runner.JumpTo(jump);
                Log($"=== bench: test jump {jumpNumber} to {jump.State}");
            }
            else Log($"=== bench: no test jump {jumpNumber} for this lesson");
        }
        if (!runner.Started) startedAt = sim.Time;
        pilot.StateName = name;
        pilot.Update(dt);
        sim.Step(dt, pilot.Input);
        runner.Tick(sim.Time);
        for (; textCount < sim.Texts.Count; textCount++)
        {
            var (_, text, level) = sim.Texts[textCount];

            if (level is 1 or 2) lastWarn[$"[{level}] {text}"] = lastWarn.GetValueOrDefault($"[{level}] {text}") + 1;
        }
        if (runner.Finished && double.IsNaN(finishedAt)) finishedAt = sim.Time;
        if (!double.IsNaN(finishedAt) && sim.Time - finishedAt > 15) break;
        // a state that never changes (CaseWait while Rod talks is fine: the queue moves it on)
        var limit = 25 * 60;
        if (sim.Time - stateAt > limit && double.IsNaN(finishedAt))
        {
            stuck = $"{state} for {limit / 60} min";
            break;
        }
        if (sim.Time % 30 < dt)
            Log($"sim: {(sim.OnGround ? "GND" : "AIR")} lat {sim.Lat:0.00000} lon {sim.Lon:0.00000} alt {sim.AltFt:0} agl {sim.AltFt - sim.Ground:0} ias {sim.Ias:0} vs {sim.Vs:0} hdgT {sim.HeadingTrue:000} bank {sim.Bank:0} thr {sim.Throttle[0]:0.00} flaps {sim.Flaps} gear {sim.Gear} " +
                $"NAV1 {sim.Nav1Freq:0.00}/{sim.Nav1Obs:000} dme {sim.Read(LessonVar.Nav1Dme):0.0} dev {sim.Read(LessonVar.Nav1RadialError):0} NAV2 {sim.Nav2Freq:0.00} AP {runner.Context.Autopilot.Mode} doing {pilot.Doing}");
    }
    File.WriteAllLines(Path.Combine(outDir, $"{lesson.Id}.log"), logLines);

    // ------------------------------------------------------------------ result
    var texts = sim.Texts.Where(t => t.Level == 0).Select(t => t.Text).ToList();
    var finalTexts = string.Join(" | ", texts.TakeLast(2));
    var crashed = logLines.Any(l => l.Contains("EVENT crash")) || sim.Crashed;
    var verdict = runner.Finished
        ? texts.Concat(sim.Texts.Select(t => t.Text)).Any(t => Regex.IsMatch(t, "crashed", RegexOptions.IgnoreCase)) || crashed ? "ENDED: crash"
        : sim.Texts.Any(t => Regex.IsMatch(t.Text, "took too long|time out|timed out|ending the (flight|lesson)|end the lesson", RegexOptions.IgnoreCase)) ? "ENDED: failed (time out / tolerances)"
        : texts.Any(t => Regex.IsMatch(t, @"^\s*You (did not|didn't|failed|forgot)", RegexOptions.IgnoreCase)) ? "ENDED: checkride failed (" + string.Join("; ", texts.Where(t => Regex.IsMatch(t, @"^\s*You (did not|didn't|failed|forgot)", RegexOptions.IgnoreCase)).Distinct().Take(4)) + ")"
        : "COMPLETED"
        : texts.Count > 0 && Regex.IsMatch(texts[^1], @"Press ESC to end the lesson", RegexOptions.IgnoreCase) ? "COMPLETED (Rod's last text: press Esc to end)"
        : (timeline.Any(t => t.EndsWith(" CasePostFlight")) || logLines.Any(l => l.EndsWith("abl: CasePostFlight"))) && stuck != "" ? "COMPLETED (stays after CasePostFlight: no CaseEnd in the script)"
        : stuck != "" ? $"STUCK in {stuck}" : $"NOT FINISHED after {maxHours} h (state {state})";
    var errors = logLines.Where(l => l.Contains("ERROR")).Distinct().Take(5).ToList();
    var sb = new StringBuilder();
    sb.AppendLine($"## {lesson.Id}: {verdict}  ({sim.Time / 60:0} min, done flag {sim.DoneFlag})");
    sb.AppendLine($"- last texts: {finalTexts}");
    if (crashed) sb.AppendLine($"- crash: {sim.CrashReason} {string.Join("; ", sim.Events.Where(e => e.Contains("touchdown")).TakeLast(2))}");
    if (stuck != "" || !runner.Finished)
        sb.AppendLine($"- waiting in {state} since {stateAt / 60:0.0} min: alt {sim.AltFt:0} ias {sim.Ias:0} hdgT {sim.HeadingTrue:000} {(sim.OnGround ? "on the ground" : "airborne")}, NAV1 {sim.Nav1Freq:0.00} dme {sim.Read(LessonVar.Nav1Dme):0.0}");
    foreach (var e in errors) sb.AppendLine($"- {e.Trim()}");
    foreach (var (key, (first, min, range)) in sim.OutOfRange)
        sb.AppendLine($"- radio out of range: {key} from {first / 60:0} min, nearest {min:0} nm (range here {range:0} nm)");
    foreach (var w in lastWarn.OrderByDescending(w => w.Value).Take(6)) sb.AppendLine($"- warning x{w.Value}: {w.Key}");
    sb.AppendLine($"- states: {string.Join(" > ", timeline.Select(t => t.Trim().Split(' ', 2)[1]).Where(n => n != "CaseWait").Distinct())}");
    return sb.ToString();
}

// ---------------------------------------------------------------------- helpers

static Dictionary<string, string>? StartFromFlight(BenchSim sim, FltDocument flt, LessonDefinition lesson)
{
    double Num(string? s, double fallback = 0) =>
        double.TryParse(s?.Trim().TrimStart('+'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
    var sv = flt.Section("SimVars.0")!;
    var lat = ActivityFlightBuilder.ParseCoordinate(sv.Get("Latitude")!)!.Value;
    var lon = ActivityFlightBuilder.ParseCoordinate(sv.Get("Longitude")!)!.Value;
    var heading = Num(sv.Get("Heading"));
    if (SceneryCorrections.IsKpwtLesson(lesson.FsxFlight) && SceneryCorrections.NearKpwt(lat, lon))
    { lat += SceneryCorrections.KpwtShiftLat; lon += SceneryCorrections.KpwtShiftLon; }
    if (StartCorrections.Place(lesson.FsxFlight) is { } place) (lat, lon) = place;
    if (StartCorrections.MoveBack(lesson.FsxFlight) is var back and > 0) (lat, lon) = StartCorrections.Back(lat, lon, heading, back);
    sim.Lat = lat; sim.Lon = lon; sim.HeadingTrue = heading;
    sim.AltFt = Num(sv.Get("Altitude"));
    sim.OnGround = (sv.Get("SimOnGround") ?? "").Equals("True", StringComparison.OrdinalIgnoreCase);
    var fps = Num(sv.Get("ZVelBodyAxis"));
    sim.Ias = sim.OnGround ? 0 : fps * 0.5925 / (1 + 0.02 * sim.AltFt / 1000);
    sim.Vs = 0;
    if (sim.OnGround) sim.AltFt = sim.Ground;
    (sim.StartLat, sim.StartLon) = (lat, lon);
    sim.Bank = Num(sv.Get("Bank"));
    sim.Trim = 0.30 * lesson.Profile.FsxTrimToMsfs;
    var a = flt.Section("Avionics.0");
    if (a is not null)
    {
        sim.Nav1Freq = Num(a.Get("Nav1Active")); sim.Nav1Obs = Num(a.Get("OBS1")); sim.Nav2Freq = Num(a.Get("Nav2Active"));
        sim.Nav2Obs = Num(a.Get("OBS2")); sim.AdfFreq = Num(a.Get("ADFActive")); sim.Com1 = Num(a.Get("Comm1Active"));
        sim.Nav1Standby = Num(a.Get("Nav1Standby")); sim.Xpdr = Num(a.Get("Transponder"), 1200);
    }
    for (var e = 0; e < 2; e++)
        if (flt.Section($"Engine Parameters.{e + 1}.0") is { } eng)
        {
            // FSX writes the levers as fractions (0.899 = 90 %), despite the "Pct"
            sim.Throttle[e] = Math.Clamp(Num(eng.Get("ThrottleLeverPct"), sim.OnGround ? 0 : 0.75), 0, 1);
            sim.Prop[e] = Math.Clamp(Num(eng.Get("PropellerLeverPct"), 1), 0, 1);
            sim.Mixture[e] = Math.Max(0.5, Math.Clamp(Num(eng.Get("MixtureLeverPct"), 1), 0, 1));
        }
        else { sim.Throttle[e] = sim.OnGround ? 0 : 0.75; }
    if (flt.Section("Controls.0") is { } c)
    {
        sim.ParkingBrake = Num(c.Get("ParkingBrake")) > 0 && sim.OnGround ? 1 : 0;
        var flaps = Num(c.Get("FlapsHandlePercent"), double.NaN);
        if (!double.IsNaN(flaps)) sim.Flaps = Math.Round(flaps / 100 * (lesson.Profile.FlapNotches - 1));
        sim.Gear = (c.Get("GearHandle") ?? c.Get("LandingGearHandlePosition")) is { } g ? (Num(g) > 0 ? 1 : 0) : 1;
    }
    if (flt.Section("Gear") is { } gear && gear.Get("GearHandle") is { } gh) sim.Gear = Num(gh) > 0 ? 1 : 0;
    if (!sim.OnGround && sim.Perf.Retractable && flt.Get("Controls.0", "GearHandle") is null && sim.Ias > sim.Perf.Vr + 40) sim.Gear = 0;
    // as the instructor (ActivityFlightBuilder.FsxAutopilot); --old-autopilot-section: only [AutoPilot.0], as before 30/11
    var apSection = TryAutopilotSection ? flt.Section("AutoPilot.0") : ActivityFlightBuilder.FsxAutopilot(flt);
    return apSection is { } ap
        ? ap.Lines.Select(l => l.Split('=', 2)).Where(p => p.Length == 2).GroupBy(p => p[0].Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First()[1].Trim(), StringComparer.OrdinalIgnoreCase)
        : null;
}

static Dictionary<string, string> CaseBodies(string source)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    var matches = Regex.Matches(source, @"^\s*case\s+(\w+)\s*:", RegexOptions.Multiline | RegexOptions.IgnoreCase);
    for (var i = 0; i < matches.Count; i++)
    {
        var start = matches[i].Index;
        var end = i + 1 < matches.Count ? matches[i + 1].Index : source.Length;
        result.TryAdd(matches[i].Groups[1].Value, source[start..end]);
    }
    return result;
}

partial class Program
{
    internal static bool TryAutopilotSection;
}
