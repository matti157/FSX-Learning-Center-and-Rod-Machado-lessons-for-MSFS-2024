using System.Diagnostics;
using System.Text;
using RodMachado.Abl;
using RodMachado.FsxAssets;
using RodMachado.FsxAssets.Activities;
using RodMachado.FsxAssets.Flights;
using RodMachado.FsxAssets.Patches;
using RodMachado.Lessons;
using RodMachado.Msfs;

namespace RodMachado.Instructor;

/// <summary>
/// One lesson flown in MSFS: the original FSX script (with the known fixes) run by <see cref="LessonRunner"/>
/// against <see cref="MsfsLessonSim"/>. Everything goes to logs\lesson-&lt;id&gt;-&lt;time&gt;.log, the only debug output.
/// </summary>
public sealed class LessonSession : IDisposable
{
    private RodMachado.FsxAssets.Navigation.FsxMagneticVariation? _fsxMagVar;
    private bool _efisHoops, _hoopsPlaced;
    private readonly StreamWriter _log;
    private LessonRunner _runner;
    private readonly Func<LessonRunner> _createRunner;
    private Dictionary<string, string>? _autopilotStart;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private string _lastState = "";
    private bool _finishedLogged;

    private readonly LessonConsole _console;
    /// <summary>The difficulty of the run in progress: read again at every (re)start, so a change applies at the Restart.</summary>
    private LessonDifficulty _difficulty;
    private readonly FlightLog? _flights;
    private MsfsMapData? _mapData;
    private DateTime _started = DateTime.Now;

    private LessonSession(LessonDefinition lesson, string fsxRoot, MsfsLessonSim sim, string logPath, LessonConsole console,
                          LessonDifficulty difficulty, FlightLog? flights)
    {
        Lesson = lesson;
        _console = console;
        _difficulty = difficulty;
        _flights = flights;
        LogPath = logPath;
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        _log = new StreamWriter(new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false)) { AutoFlush = true };
        foreach (var line in LogFiles.Header("lesson " + lesson.Id)) _log.WriteLine(line);

        var lessons = Path.Combine(fsxRoot, "lessons");
        var relative = LessonCatalog.ScriptPath(lesson);
        string path, source;
        IReadOnlyList<AblPatchResult> patches = [];
        if (lesson.Scripted)
        {
            path = FsxInstallation.ResolveCaseInsensitive(lessons, relative)
                   ?? throw new FileNotFoundException($"FSX lesson script not found: lessons/{relative}");
            (source, patches) = AblPatcher.Apply(relative, AblSource.ReadFile(path));
            Log($"Lesson {lesson.Id}: {path}");
        }
        else
        {
            // FSX solo flight: no script, the empty SoloFlight one (no voice, no checks, the autopilot is the pilot's)
            path = SoloFlight.FileName;
            source = SoloFlight.Script;
            Log($"Solo flight {lesson.Id}: lessons/{lesson.FsxFlight}, no script");
        }
        sim.Profile = lesson.Profile;
        Log($"aircraft: {lesson.Profile.Id} ({lesson.Profile.Engines} engine(s), autopilot {lesson.Profile.Autopilot}), FSX {lesson.Profile.FsxAircraft}");
        LogDifficulty(difficulty);
        console.LessonStarted(lesson.Id, Title(lesson), lesson.FsxBriefing);
        foreach (var p in patches) Log($"patch {p.Patch.Id}: {(p.Applied ? "applied" : "NOT applied")}");
        if (lesson.Scripted && SceneryCorrections.IsKpwtLesson(relative))
        {
            // Bremerton: runway polygons, thresholds and pattern limits follow the MSFS runway (330 m SW)
            var (shifted, count) = SceneryCorrections.ShiftKpwtScript(source);
            source = shifted;
            Log($"Bremerton: {count} coordinates of the script moved to the MSFS runway");
        }
        if (lesson.Scripted && RunwayPolygons.Applies(relative))
        {
            // KPAE, S43, KBFI, KSEA: the runway polygons of the script on the MSFS runways (compat 21/11)
            var (corrected, changes) = RunwayPolygons.Correct(source);
            source = corrected;
            foreach (var c in changes) Log($"runway polygon on the MSFS runway: {c}");
        }
        var clips = WavDurations.FromFolder(Path.Combine(fsxRoot, "sound", "lessons"));
        // FSX magnetic variation (magdec.bgl): the scripts keep FSX's magnetic headings, the autopilot converts them
        // (Private 3, 19/11: heading 360 is 17.4 deg true in FSX, 15 in MSFS, and Rod's leg crossed the VOR radial)
        try { _fsxMagVar = RodMachado.FsxAssets.Navigation.FsxMagneticVariation.Load(fsxRoot); }
        catch (Exception e) { Log($"FSX magdec.bgl not readable ({e.Message}): headings in the MSFS magnetic frame"); }
        if (_fsxMagVar is null) Log("FSX magdec.bgl not found: headings in the MSFS magnetic frame");
        var normalSource = source;
        var checkride = lesson.Id.Contains("Checkride", StringComparison.OrdinalIgnoreCase);
        var first = true;
        _createRunner = () =>
        {
            // the difficulty chosen now (4/12: a change during the lesson applies at the Restart, as the panel says)
            var current = first ? difficulty : console.Difficulty;
            if (!first && current != _difficulty) LogDifficulty(current);
            first = false;
            _difficulty = current;
            LessonHints.Difficulty = current;
            var script = normalSource;
            if (current == LessonDifficulty.Easy && lesson.Scripted)
            {
                // the script's own time limits and, in a checkride, the examiner's own numbers (Difficulty.EasyLesson)
                var (easy, changes) = Difficulty.EasyLesson(normalSource, checkride);
                script = easy;
                Log($"Easy: {changes} time limits{(checkride ? " and checkride checks" : "")} of the script widened");
            }
            var runner = new LessonRunner(script, Path.GetFileName(path), new Difficulty.Resolver(new FolderIncludeResolver(fsxRoot), current), sim, clips, Log,
                scriptFlies: lesson.Scripted);
            if (_autopilotStart is not null) runner.Context.Autopilot.LoadFromFlight(_autopilotStart);
            if (_fsxMagVar is { } magdec) runner.Context.FsxMagneticVariation = magdec.At;
            return runner;
        };

        // What FSX did when it loaded the lesson .flt, not left to MSFS (its KAP140 and radios do not
        // always take the activity .FLT values): the autopilot (e.g. Private 1: AP on, HDG 180, ALT 4500),
        // the radios the scripts read, and the C172 CDI on NAV1 (no GPS in the FSX C172).
        _sim = sim;
        if (FsxInstallation.ResolveCaseInsensitive(lessons, lesson.FsxFlight) is { } fltPath)
        {
            var flt = FltDocument.Load(fltPath);
            // a solo flight leaves the autopilot as MSFS loads it from the activity: nobody but the pilot flies it
            if (lesson.Scripted && ActivityFlightBuilder.FsxAutopilot(flt) is { } ap) _autopilotStart = Values(ap);
            if (!lesson.Scripted && ArmedFailures.Engines(flt) is { Count: > 0 } failures)
                _engineFailures = new SoloEngineFailures(failures.Select(f => (f.Engine, f.FromSeconds, f.ToSeconds)), Log);
            // FSX EFIS hoops along the ILS (Student 6a: [EFIS] Active=True, Type=Hoops, Mode=ILS)
            if (flt.Section("EFIS") is { } efis && Values(efis) is var e &&
                e.GetValueOrDefault("Active", "").Equals("True", StringComparison.OrdinalIgnoreCase) &&
                e.GetValueOrDefault("Type", "").Equals("Hoops", StringComparison.OrdinalIgnoreCase))
                _efisHoops = true;
            if (flt.Section("Avionics.0") is { } avionics)
            {
                _avionics = Values(avionics);
                // radios changed for MSFS (McChord VOR, three solo flights): as the activity has them
                foreach (var (key, value) in StartCorrections.Radios(lesson.FsxFlight)) _avionics[key] = value;
            }
            // FSX ground starts have the parking brake set ([Controls.0] ParkingBrake=100.00); MSFS starts the activity
            // with it released and Student 5 said "Set the parking brake" four times before Rod's talk (18/11)
            if (flt.Section("Controls.0") is { } controls && Values(controls).TryGetValue("ParkingBrake", out var brake) &&
                double.TryParse(brake, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var b) && b > 0 &&
                flt.Section("SimVars.0") is { } simVars && Values(simVars).TryGetValue("SimOnGround", out var ground) &&
                ground.Equals("True", StringComparison.OrdinalIgnoreCase))
                _parkingBrakeAtStart = true;
        }
        _runner = _createRunner();
        console.SetPhases(_runner.Phases);
        if (!lesson.Scripted)
        {
            console.Add(SoloFlight.Notice, LessonConsole.InfoLevel);
            foreach (var item in LessonDifferences.For(lesson.Id)) console.Add(item.Notice, LessonHints.HintLevel);
        }
    }

    private void LogDifficulty(LessonDifficulty difficulty) =>
        Log($"difficulty {difficulty}{(difficulty == LessonDifficulty.Easy ? $" (tolerances x{Difficulty.ToleranceFactor}, time before moving on, check delays and the script's time limits x{Difficulty.TimeFactor})" : "")}");

    /// <summary>The armed engine failures of a solo flight (Solo Commercial Engine Failure), or null.</summary>
    private SoloEngineFailures? _engineFailures;

    private readonly MsfsLessonSim _sim;
    private double _lastStatus;
    private Dictionary<string, string>? _avionics;
    private bool _parkingBrakeAtStart;
    private double _lastBrakeReassert = double.NegativeInfinity;
    private bool _radiosApplied;

    private static Dictionary<string, string> Values(FltSection section) => section.Lines
        .Select(l => l.Split('=', 2)).Where(p => p.Length == 2)
        .GroupBy(p => p[0].Trim(), StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First()[1].Trim(), StringComparer.OrdinalIgnoreCase);

    private void ApplyRadios(Dictionary<string, string> avionics)
    {
        var applied = new List<string>();
        void Apply(string key, LessonCommand command)
        {
            if (avionics.TryGetValue(key, out var text) &&
                double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0)
            {
                _sim.Command(command, v);
                applied.Add($"{key} {text}");
            }
        }
        Apply("Comm1Active", LessonCommand.Com1Frequency);
        Apply("Nav1Active", LessonCommand.Nav1Frequency);
        Apply("OBS1", LessonCommand.Nav1Obs);
        Apply("Nav2Active", LessonCommand.Nav2Frequency);
        Apply("OBS2", LessonCommand.Nav2Obs);
        Apply("ADFActive", LessonCommand.AdfFrequency);
        Apply("Transponder", LessonCommand.TransponderCode);
        Log($"radios from the FSX flight: {string.Join(", ", applied)}");
    }

    public LessonDefinition Lesson { get; }
    public string LogPath { get; }
    public bool Finished => _runner.Finished;
    public LessonRunner Runner => _runner;

    public static LessonSession Start(string lessonId, string fsxRoot, MsfsLessonSim sim, string logFolder, LessonConsole console,
                                      LessonDifficulty difficulty, FlightLog? flights = null, MsfsMapData? mapData = null,
                                      bool loadedNow = false)
    {
        var lesson = LessonCatalog.Find(lessonId) ?? throw new ArgumentException($"unknown lesson '{lessonId}'");
        var log = Path.Combine(logFolder, $"lesson-{lesson.Id}-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        var session = new LessonSession(lesson, fsxRoot, sim, log, console, difficulty, flights) { _mapData = mapData, _loadedNow = loadedNow };
        Current = session;
        return session;
    }

    /// <summary>"Student Pilot Lesson 6a", "Private Pilot Checkride", "Solo Flight: Instrument Holding Direct".</summary>
    public static string Title(LessonDefinition lesson)
    {
        if (!lesson.Scripted) return LessonCatalog.SoloTitle(lesson);
        var i = lesson.Id.IndexOf("_Lesson", StringComparison.OrdinalIgnoreCase);
        return i < 0 ? $"{lesson.Level} Checkride" : $"{lesson.Level} Lesson {lesson.Id[(i + 7)..].TrimStart('0')}";
    }

    // ------------------------------------------------------------------ end of the lesson (outcome, summary)

    private readonly List<TrackPoint> _track = [];
    private DateTime? _simUtcStart;
    private double _lastTrack = double.NegativeInfinity;
    private bool _timedOut, _crashed, _stoppedByPilot, _outcomeDone;
    private double _finishedAt = double.NaN;

    private bool _awaitingFly;
    private bool _awaitingClick = true;
    /// <summary>MSFS reported the flight load while the instructor was running (not a flight joined under way).</summary>
    private bool _loadedNow;

    /// <summary>
    /// The lesson waits behind the ready-to-fly screen and starts at the click, held by <see cref="HoldForBriefing"/>.
    /// The click: the bridge counts END_BRIEFING in L:RML_READY (flowwatch 23/11 02:45: END_BRIEFING and UNPAUSE_SIM
    /// fire at the click, the camera goes from 16 to 2); the camera entering a view of the flight is the fallback.
    /// 23/11 02:35 (Private 1): MSFS does not always reset the clock at the click, so the FlightReset path alone missed
    /// it and Rod spoke behind the screen. If the instructor joins a flight already under way (first camera read is
    /// a flight view) the lesson starts at once, as before.
    /// </summary>
    private bool WaitForReadyToFly()
    {
        var camera = (int)_sim.Read(LessonVar.CameraState);
        var clicks = _sim.Read(LessonVar.ReadyToFlyClicks);
        if (camera == 0) return false;                       // not read yet
        var flying = camera is >= 2 and <= 10;
        if (!_cameraSeen)
        {
            _cameraSeen = true;
            _clicksAtStart = clicks;
            if (flying && _loadedNow)
            {
                // "Restart" from the MSFS pause menu (26/11 01:10): the flight loads again straight into the cockpit,
                // with no ready-to-fly screen. Held on Rod's briefing as after the click (it used to start at once and
                // pause only when MSFS reset the clock a moment later, and MSFS's own restart pause undid ours).
                _awaitingClick = false;
                _stopsAtStart = _sim.Read(LessonVar.SimStops);
                Log($"camera {camera}: the flight loaded straight into the cockpit (restart from the MSFS menu)");
                HoldForBriefing();
                return false;
            }
            if (flying)
            {
                _awaitingClick = false;
                _stopsAtStart = _sim.Read(LessonVar.SimStops);
                Log($"camera {camera}: flight already under way, the lesson starts without the briefing pause");
                return true;
            }
            Log($"camera {camera}: waiting for the ready-to-fly click");
        }
        var clicked = clicks > _clicksAtStart;
        if (!clicked && !flying) return false;
        _awaitingClick = false;
        _stopsAtStart = _sim.Read(LessonVar.SimStops);
        Log(clicked ? $"=== ready-to-fly click (bridge END_BRIEFING, camera {camera})" : $"=== ready-to-fly click (camera {camera}, no END_BRIEFING from the bridge)");
        HoldForBriefing();
        return false;
    }

    private double _clicksAtStart;
    private bool _cameraSeen;
    private bool _aircraftChecked;

    /// <summary>
    /// Once the flight is live: the aircraft loaded in MSFS should be the one of the lesson (the activity sets it, but the
    /// pilot can change it in the menu). Another aircraft gets a blue note: Rod's instructions, the autopilot driver,
    /// the flap notches and the checks are those of the lesson's aircraft.
    /// </summary>
    private void CheckAircraft()
    {
        if (_aircraftChecked || !_runner.Started || _sim.AircraftTitle is not { Length: > 0 } title) return;
        _aircraftChecked = true;
        var profile = _sim.Profile;
        if (profile.MatchesTitle(title))
        {
            Log($"aircraft loaded: {title} (the lesson's {profile.MsfsName})");
            // no C172 Classic in this MSFS: the lesson flies the G1000 (fasi finali §7)
            if (profile == AircraftProfile.C172G1000) _console.Add("In MSFS: " + LessonDifferences.G1000Notice, LessonHints.HintLevel);
            return;
        }
        Log($"aircraft loaded: {title} -- NOT the lesson's {profile.MsfsName}");
        _console.Add($"This lesson is made for the {profile.MsfsName}, but the aircraft loaded in MSFS is \"{title}\": " +
            "Rod's instructions, the autopilot and the checks of the lesson may not match it.", LessonHints.HintLevel);
    }
    private double _stopsAtStart;

    /// <summary>
    /// The pilot left the flight (MSFS "SimStop" after the ready-to-fly click: back to the main menu, flowwatch 23/11
    /// 19:51). Until the next flight loads the instructor would read the aircraft of the menu (clock jumping by millions
    /// of seconds, IAS 583, RPM 20185, 23/11 19:30) and fly it: the lesson ends as stopped, and nothing more is
    /// sent but the release of the throttle. The pause menu does not stop the simulation and changes nothing here.
    /// </summary>
    private bool LeftFlight()
    {
        if (_awaitingClick || _outcomeDone || _sim.Read(LessonVar.SimStops) <= _stopsAtStart) return false;
        if (_awaitingFly)
        {
            _awaitingFly = false;              // no PAUSE_OFF: the flight is gone
            _console.SetAwaitingFly(false);
        }
        _stoppedByPilot = true;
        _runner.Context.ForgetEngineFailures();   // the flight is gone: no failure to repair on the menu aircraft
        _runner.ReleasePilotThrottle();
        Log("=== the pilot left the flight (MSFS stopped the simulation): lesson closed, nothing more is sent");
        Conclude(pause: false);
        return true;
    }

    /// <summary>
    /// The ready-to-fly click (22/11 22:45): the simulator stops at once, the panel opens on Rod's briefing
    /// (Documentation) and the lesson waits for "Fly this lesson" (<see cref="Fly"/>). The pause is PAUSE_ON, the one of
    /// the end of the lesson: the bridge's PAUSE_SIM is the "dynamic" pause with no sign on screen (tested 22/11 23:51).
    /// </summary>
    private void HoldForBriefing()
    {
        _awaitingFly = true;
        _holdSince = _clock.Elapsed.TotalSeconds;
        _holdClock = double.NaN;
        _pauseResends = 0;
        _sim.Command(LessonCommand.SimPause, 1);
        _sim.Command(LessonCommand.ShowPanel, 1);
        _console.SetAwaitingFly(true);
        _console.RequestTab("docs");
        _console.Add("Simulator paused: read Rod's briefing in the Lesson Briefing tab, then click \"Fly this lesson\"", LessonConsole.InfoLevel);
        Log("=== ready to fly: simulator paused, panel open on the documentation, waiting for Fly this lesson");
    }

    private double _holdSince, _holdClock, _lastPauseResend;
    private int _pauseResends;

    /// <summary>
    /// While the lesson waits for "Fly this lesson": the simulator clock must stand still. MSFS pauses and resumes the
    /// flight by itself while it starts or restarts it (26/11 01:10: paused, running again, clock -105 s), and that can
    /// undo our PAUSE_ON: for the first 15 s of the hold a running clock gets the pause again (at most 8 times, once a
    /// second; after that the pilot's own unpause is left alone).
    /// </summary>
    private void KeepPaused(double now)
    {
        var clock = _sim.Read(LessonVar.SimTimeSeconds);
        if (double.IsNaN(_holdClock)) { _holdClock = clock; return; }
        var running = Math.Abs(clock - _holdClock) > 0.3;
        _holdClock = clock;
        if (!running || now - _holdSince > 15 || _pauseResends >= 8 || now - _lastPauseResend < 1) return;
        _pauseResends++;
        _lastPauseResend = now;
        _sim.Command(LessonCommand.SimPause, 1);
        Log("the simulator is running during the briefing: paused again");
    }

    /// <summary>"Fly this lesson" in the panel: the simulator runs, the panel goes back to the messages, the lesson starts.</summary>
    public void Fly()
    {
        if (!_awaitingFly) return;
        _awaitingFly = false;
        _console.SetAwaitingFly(false);
        _console.RequestTab("messages");
        _sim.Command(LessonCommand.SimPause, 0);
        Log("=== Fly this lesson: simulator running, the lesson starts");
    }

    /// <summary>The pilot ended the lesson from the command center.</summary>
    public void Stop()
    {
        if (_awaitingFly) Fly();   // do not leave the simulator paused
        if (_outcomeDone) return;
        _stoppedByPilot = true;
        _runner.Context.Sound.StopAll();   // Rod falls silent with the lesson
        _runner.ReleasePilotThrottle();
        _runner.RepairEngines();
        Log("=== lesson stopped by the pilot");
        Conclude(pause: false);
    }

    /// <summary>The outcome is final (lesson over, crashed or stopped): the script no longer runs.</summary>
    public bool Concluded => _outcomeDone;

    private void Conclude(bool pause)
    {
        if (_outcomeDone) return;
        _outcomeDone = true;
        _runner.RepairEngines();   // the lesson's engine failure ends with the lesson (FSX left the mixture cut off)
        var outcome = LessonOutcomes.Build(Lesson.Id, _console.LessonMessages(), _timedOut, _crashed, _stoppedByPilot,
            _runner.Context.DoneFlag, _runner.Context.SimElapsed, _difficulty, _track.ToList());
        Log($"outcome: {outcome.Result} ({outcome.Title}), {outcome.Warnings.Sum(w => w.Count)} warnings, {_track.Count} track points");
        _console.SetOutcome(outcome);
        SaveFlight(outcome);
        _console.Add($"{outcome.Title}: open the summary in the Rod Machado panel", LessonConsole.InfoLevel);
        if (pause)
        {
            // the flight stops at the end of the lesson, as FSX did with its end-of-lesson window (20/11)
            _sim.Command(LessonCommand.SimPause, 1);
            Log("simulator paused at the end of the lesson");
        }
    }

    /// <summary>Call ten times a second.</summary>
    public void Tick()
    {
        var now = _clock.Elapsed.TotalSeconds;
        if (LeftFlight()) return;
        if (_awaitingFly && !_outcomeDone) KeepPaused(now);
        if (!double.IsNaN(_crashRestartAt) && now >= _crashRestartAt)
        {
            _crashRestartAt = double.NaN;
            Log("=== after the crash: the lesson starts again from its start, paused (MSFS 'back on track' is not left to respawn it)");
            if (RestartFromStart())
                _console.Add("The aircraft crashed: the lesson starts again from the beginning (the crashed flight is in the flight analysis)",
                    LessonConsole.InfoLevel);
            else Log("start pose unknown: the lesson cannot start again by itself");
            return;
        }
        if (_outcomeDone || _awaitingFly) return;
        if (_awaitingClick && !WaitForReadyToFly()) return;
        if (_testJumpAsked) TestJump();
        _runner.Tick(now);
        if (_runner.Crashed && !_crashed && !_runner.Finished)
        {
            _crashed = true;
            Log("=== the aircraft crashed: lesson over");
            Conclude(pause: false);
            // MSFS 2024 "getting back on track" respawns the aircraft by itself. In Commercial 3 (27/11 01:07, gear-up
            // landing at Paine Field) it put the Baron at the start of the lesson, an air start over Puget Sound, on the
            // water: crash again at once, and again, an endless loop. The instructor takes the aircraft back to the start
            // pose of the lesson itself (in the air for an air start) and holds it paused on the briefing.
            _crashRestartAt = now + CrashRestartDelay;
            return;
        }
        // flight analysis (FSX "Flight Analysis" window): position, altitude, ground, heading and speed every 2 s
        if (_runner.Started && !_runner.Paused && _runner.Context.SimElapsed - _lastTrack >= 2
            && !TrackPoint.IsNowhere(_sim.Read(LessonVar.Latitude), _sim.Read(LessonVar.Longitude)))
        {
            _lastTrack = _runner.Context.SimElapsed;
            _track.Add(TrackPoint.Read(_sim, _lastTrack));
            // the simulator's UTC time when the lesson's clock was 0: night time of the logbook (step 6)
            if (_simUtcStart is null && SimClock.Utc(_sim) is { } utc) _simUtcStart = utc.AddSeconds(-_lastTrack);
            _console.AddTrack(_track[^1]);
            _mapData?.EnsureAround(_track[^1].Lat, _track[^1].Lon);
        }
        if (_runner.Started && _runner.FlightReset && _runner.Context.SimElapsed < 120)
        {
            // MSFS shows the aircraft live behind the "ready to fly" screen, then resets clock and aircraft when the
            // pilot clicks to start: the lesson starts again from the beginning at that moment.
            Log("=== MSFS restarted the flight (ready-to-fly click): the lesson starts again");
            ResetLesson();
            HoldForBriefing();
            return;
        }
        if (_runner.Started && !_radiosApplied)
        {
            // once the flight is live (set earlier, MSFS would overwrite them when the flight starts)
            _radiosApplied = true;
            // where the lesson starts, for the command center "Restart"
            _ = CaptureStartPoseAsync();
            if (_avionics is not null) ApplyRadios(_avionics);
            if (_parkingBrakeAtStart)
            {
                _sim.Command(LessonCommand.ParkingBrake, 1);
                Log("parking brake set (FSX ground start)");
            }
        }
        CheckAircraft();
        if (_runner.Started && !_runner.Paused) _engineFailures?.Tick(_runner.Context);
        // The 737 MAX releases the parking brake while its systems start, some 15-20 s after the flight is live
        // (ATP 1, 22/11 16:08: pbrk 1 -> 0 together with a weight/CG change, nobody touched it; the aircraft crept
        // forward): during the first minute of a ground start, a brake released while standing still is set again.
        if (_parkingBrakeAtStart && _radiosApplied && _runner.Context.SimElapsed < 60 &&
            _runner.Context.SimElapsed - _lastBrakeReassert >= 2 && _sim.Read(LessonVar.ParkingBrake) == 0 &&
            _sim.Read(LessonVar.OnGround) != 0 && _sim.Read(LessonVar.IndicatedAirspeedKnots) < 3)
        {
            _lastBrakeReassert = _runner.Context.SimElapsed;
            _sim.Command(LessonCommand.ParkingBrake, 1);
            Log("parking brake released at the start (aircraft systems starting): set again");
        }
        // EFIS hoops: once NAV1 has the ILS of the flight (radios applied a few seconds ago)
        if (_efisHoops && !_hoopsPlaced && _radiosApplied && _runner.Context.SimElapsed > 5)
        {
            _hoopsPlaced = true;
            _sim.Hoops.LogTo = Log;
            _ = Task.Run(async () =>
            {
                try { if (await _sim.Hoops.PlaceAlongNav1IlsAsync() == 0) Log("hoops: none placed (see above)"); }
                catch (Exception ex) { Log($"hoops: {ex.Message}"); }
            });
        }
        // GNS 530 on VLOC like the FSX radio stack: repeated for the first 30 s (the CDI key waits 3 s between
        // presses and stops as soon as the 530 shows VLOC; the input events may arrive after the start)
        if (_runner.Started && _runner.Context.SimElapsed < 30) _sim.Command(LessonCommand.GpsDrivesNav1, 0);
        // every second during the takeoff and the first climb of a jet (liftoff speed, rotation), every 5 s otherwise
        var takeoff = _sim.Profile.Jet && _sim.Read(LessonVar.IndicatedAirspeedKnots) > 30 && _sim.Read(LessonVar.AltitudeAglFeet) < 1500;
        if (now - _lastStatus >= (takeoff ? 1 : 5) && !_runner.Finished)
        {
            _lastStatus = now;
            double R(LessonVar v) => _sim.Read(v);
            Log(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"sim: IAS {R(LessonVar.IndicatedAirspeedKnots):0} ALT {R(LessonVar.IndicatedAltitudeFeet):0} AGL {R(LessonVar.AltitudeAglFeet):0} gnd {R(LessonVar.OnGround):0} VS {R(LessonVar.VerticalSpeedFpm):0} " +
                $"pitch {R(LessonVar.PitchDegrees):0.0} bank {R(LessonVar.BankDegrees):0.0} hdgT {R(LessonVar.HeadingTrueDegrees):0} wind {R(LessonVar.WindDirectionTrue):000}/{R(LessonVar.WindKnots):0} magvar {R(LessonVar.MagneticVariationDegrees):0.0}{(_fsxMagVar is { } mv ? $"/FSX {mv.At(R(LessonVar.Latitude), R(LessonVar.Longitude)):0.0}" : "")} RPM {R(LessonVar.EngineRpm):0} thr {R(LessonVar.Throttle):0.00} pbrk {R(LessonVar.ParkingBrake):0} " +
                // piston twins (Baron G58): manifold pressure, engine 2, gear and cowl flaps (the Commercial checks)
                $"{(!_sim.Profile.Jet ? $"MP {R(LessonVar.ManifoldPressureInHg):0.0} " : "")}" +
                $"{(!_sim.Profile.Jet && _sim.Profile.Engines > 1 ? $"eng2 RPM {R(LessonVar.Engine2Rpm):0} MP {R(LessonVar.Engine2ManifoldPressureInHg):0.0} thr {R(LessonVar.Throttle2):0.00} gear {R(LessonVar.GearHandle):0} cowl {R(LessonVar.CowlFlaps):0.00}/{R(LessonVar.CowlFlaps2):0.00} " : "")}" +
                // jets: N1 of both engines, throttle levers and the autothrottle (arm, speed mode, MCP speed)
                $"{(_sim.Profile.Jet ? $"N1 {R(LessonVar.N1Percent):0.0}/{R(LessonVar.Engine2N1Percent):0.0} thr2 {R(LessonVar.Throttle2):0.00} " +
                    $"A/T {R(LessonVar.ApAutothrottleArmed):0} spd {R(LessonVar.ApAirspeedHold):0}/{R(LessonVar.ApAirspeedTarget):0} " : "")}" +
                $"{(_sim.Profile.Jet ? $"elev {R(LessonVar.ElevatorPosition):0.00} wt {R(LessonVar.TotalWeightLb):0} trimdeg {R(LessonVar.ElevatorTrimDegrees):0.0} cg {R(LessonVar.CgPercent):0.000} aoa {R(LessonVar.AngleOfAttackDegrees):0.0} spoil {R(LessonVar.SpoilersHandle):0.00} flapspos {R(LessonVar.FlapsLeftPercent):0} " : "")}" +
                $"trim {R(LessonVar.ElevatorTrim):0.00} flaps {R(LessonVar.FlapsHandleIndex):0} NAV1 {R(LessonVar.Nav1Frequency):0.00}/{R(LessonVar.Nav1Obs):0} " +
                $"id {(_sim.Nav1Ident.Length > 0 ? _sim.Nav1Ident : "-")} sig {R(LessonVar.Nav1HasNav):0} loc {R(LessonVar.Nav1HasLocalizer):0} gs {R(LessonVar.Nav1HasGlideSlope):0} " +
                $"src {(R(LessonVar.GpsDrivesNav1) != 0 ? "GPS" : "VLOC")}/{(R(LessonVar.Gns430CdiGps) != 0 ? "GPS" : "VLOC")} dme {(R(LessonVar.Nav1HasDme) != 0 ? R(LessonVar.Nav1Dme).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "none")} mkr {R(LessonVar.MarkerBeacon):0} tofrom {R(LessonVar.Nav1ToFrom):0} radErr {R(LessonVar.Nav1RadialError):0.0} cdi {R(LessonVar.Nav1Cdi):0} gsErr {R(LessonVar.Nav1GlideSlopeError):0.00} " +
                $"NAV2 {R(LessonVar.Nav2Frequency):0.00}/{R(LessonVar.Nav2Obs):0} sig {R(LessonVar.Nav2HasNav):0} dme {(R(LessonVar.Nav2HasDme) != 0 ? R(LessonVar.Nav2Dme).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "none")} " +
                $"ADF {R(LessonVar.AdfFrequency):0}/{R(LessonVar.AdfBearing):0} COM1 {R(LessonVar.Com1Frequency):0.000} XPDR {R(LessonVar.TransponderCode):0} " +
                $"KAP140 ap {R(LessonVar.ApMaster):0} hdg {R(LessonVar.ApHeadingLock):0} nav {R(LessonVar.ApNav1Lock):0} apr {R(LessonVar.ApApproachHold):0} alt {R(LessonVar.ApAltitudeLock):0} vs {R(LessonVar.ApVerticalSpeedHold):0} | {_runner.Context.Autopilot.Mode}"));
        }
        var state = _runner.State;
        if (state != _lastState)
        {
            Log($"--- state {StateName(state)} | {Snapshot()}");
            _lastState = state;
            if (ShortStateName(state).Equals("CaseTimeOut", StringComparison.OrdinalIgnoreCase)) _timedOut = true;
        }
        _console.SetStatus(ShortStateName(state), _runner.Context.Autopilot.Mode, (int)_sim.Read(LessonVar.MarkerBeacon),
            _runner.Paused, _runner.Context.Sound.Current);
        _console.SetProgress(_runner.Phase);
        if (_runner.Finished && !_finishedLogged)
        {
            _finishedLogged = true;
            _finishedAt = now;
            Log($"=== lesson finished (state {StateName(state)}, done flag {_runner.Context.DoneFlag})");
        }
        // a few seconds for Rod's last words, then the outcome and the pause
        if (_finishedLogged && now - _finishedAt >= 3) Conclude(pause: true);
    }

    private string ShortStateName(string value)
    {
        var name = StateName(value);
        var p = name.IndexOf(" (", StringComparison.Ordinal);
        return p > 0 ? name[..p] : name;
    }

    public void UserKey(int key) => _runner.UserEvent(key);

    // ------------------------------------------------------------------ test jump (Ctrl+Shift+J in the desktop window)

    private bool _testJumpAsked;

    /// <summary>Test aid: asks for the <see cref="LessonTestJump"/> of this lesson, done by the next Tick (script thread).</summary>
    /// <param name="number">1 (Ctrl+Shift+J), 2 (Ctrl+Shift+K) or 3 (Ctrl+Shift+L).</param>
    public void AskTestJump(int number = 1) { _testJumpNumber = number; _testJumpAsked = true; }

    private int _testJumpNumber = 1;

    private void TestJump()
    {
        _testJumpAsked = false;
        if (LessonTestJump.Number(_testJumpNumber, Lesson.Id) is not { } jump)
        {
            var lessons = LessonTestJump.LessonsWith(_testJumpNumber);
            _console.Add($"Test jump{(_testJumpNumber > 1 ? $" {_testJumpNumber}" : "")}: none for this lesson (only {string.Join(", ", lessons)})", LessonConsole.InfoLevel);
            return;
        }
        if (!_runner.Started)
        {
            _console.Add("Test jump: start the flight first", LessonConsole.InfoLevel);
            return;
        }
        var (lat, lon) = _startPose is { } start ? (start.Lat, start.Lon) : (_sim.Read(LessonVar.Latitude), _sim.Read(LessonVar.Longitude));
        (lat, lon) = LessonTestJump.Destination(lat, lon, jump.BearingTrue, jump.DistanceNm);
        Log($"=== test jump to {jump.State}: {lat:0.000000}, {lon:0.000000}, {jump.AltFeet:0} ft, heading {jump.HeadingTrue:0} true, {jump.Knots:0} kt");
        _sim.Command(LessonCommand.ScreenFade, 1);
        Thread.Sleep(600);
        _sim.RestorePose(new MsfsLessonSim.Pose(lat, lon, jump.AltFeet, jump.HeadingTrue, 0, 0, 0, 0, jump.Knots * 1.68781, 0, false,
            // the 737 keeps its cruise trim (0 at FL280: -4,000 fpm, ATP 2 28/11); so does a piston already flying (the C172 of
            // Instrument 1 dived at -2,200 fpm with the trim reset, 1/12); on the ground (Commercial 1) the takeoff trim is reset
            TrimPct: _sim.Profile.Jet || _sim.Read(LessonVar.OnGround) < 0.5 ? double.NaN : 0));
        _sim.JumpConfiguration(jump.GearDown, jump.FlapsIndex, jump.Throttle);
        if (jump.Nav1Mhz is { } nav1) _sim.Command(LessonCommand.Nav1Frequency, nav1);
        if (jump.Nav2Mhz is { } nav2) _sim.Command(LessonCommand.Nav2Frequency, nav2);
        if (jump.Obs1 is { } obs) _sim.Command(LessonCommand.Nav1Obs, obs);
        _parkingBrakeAtStart = false;                    // a ground start set it: released, and not set again
        _sim.Command(LessonCommand.ParkingBrake, 0);
        _runner.Context.Sound.StopAll();
        _runner.JumpTo(jump);
        _ = Task.Delay(1200).ContinueWith(_ => _sim.Command(LessonCommand.ScreenFade, 0));
        _console.Add($"Test jump: {jump.Description}", LessonConsole.InfoLevel);
    }

    /// <summary>"Skip sentence" (Progression and Messages tabs): Rod stops the sentence he is saying, the script goes on.</summary>
    public void SkipSentence()
    {
        if (_outcomeDone || _runner.Context.Sound.Current is not { } clip) return;
        Log($"=== Rod's sentence skipped ({clip})");
        _runner.Context.Sound.Advance();
    }

    /// <summary>Name of a state constant (CaseTalk1...) for the log.</summary>
    private string StateName(string value)
    {
        _stateNames ??= _runner.Script.Constants
            .Where(c => c.Name.StartsWith("Case", StringComparison.OrdinalIgnoreCase))
            .GroupBy(c => c.Value.AsString).ToDictionary(g => g.Key, g => g.First().Name);
        return _stateNames.TryGetValue(value, out var name) ? $"{name} ({value})" : value;
    }

    private Dictionary<string, string>? _stateNames;

    /// <summary>The running lesson, for the messages of the simulator layer (MsfsLessonSim: 737 A/T, inputs) in its log.</summary>
    public static LessonSession? Current { get; private set; }

    public void Log(string line)
    {
        var text = $"{DateTime.Now:HH:mm:ss.f} {line}";
        // instructor events worth showing to the pilot in the command center
        if (line.StartsWith("simulator paused:", StringComparison.Ordinal)) _console.Add("Pause: lesson on hold", LessonConsole.InfoLevel);
        else if (line.StartsWith("simulator running again", StringComparison.Ordinal)) _console.Add("Lesson resumes", LessonConsole.InfoLevel);
        else if (line.StartsWith("=== ", StringComparison.Ordinal)) _console.Add(line[4..], LessonConsole.InfoLevel);
        else if (line.StartsWith("flight live", StringComparison.Ordinal)) _console.Add("Lesson started", LessonConsole.InfoLevel);
        lock (_log) _log.WriteLine(LogFiles.Redact(text));
        Console.WriteLine(text);
    }

    // ------------------------------------------------------------------ restart from the command center

    private MsfsLessonSim.Pose? _startPose;
    private double _crashRestartAt = double.NaN;
    private const double CrashRestartDelay = 2;   // s: MSFS's own respawn comes first

    private async Task CaptureStartPoseAsync()
    {
        try
        {
            var pose = await _sim.CapturePoseAsync();
            if (pose is null) { Log("start pose not read: Restart will not be available"); return; }
            _startPose = pose;
            Log($"start pose: {pose.Lat:0.000000}, {pose.Lon:0.000000}, {pose.AltFeet:0} ft, heading {pose.HeadingTrue:0} true, " +
                $"{pose.VelZ / 1.68781:0} kt, flaps {pose.FlapsIndex:0}{(pose.OnGround ? ", on the ground" : "")}");
        }
        catch (InvalidOperationException e) { Log($"start pose not read: {e.Message}"); }
    }

    /// <summary>True when the aircraft starts in the air (the instructor freezes it for a few seconds after a restart).</summary>
    public bool StartsInTheAir => _startPose is { OnGround: false };

    /// <summary>
    /// Starts the lesson again from the beginning without reloading the flight: SimConnect_FlightLoad of the activity
    /// flight does nothing in MSFS 2024 (20/11 22:13). The aircraft goes back to the pose of the start, the script,
    /// autopilot, radios and path start from scratch; the flight so far is saved as interrupted.
    /// </summary>
    public bool RestartFromStart()
    {
        if (_startPose is not { } pose) return false;
        if (!_outcomeDone && _track.Count >= 10)
        {
            var o = LessonOutcomes.Build(Lesson.Id, _console.LessonMessages(), false, false, true, 0, _runner.Context.SimElapsed, _difficulty, _track.ToList());
            SaveFlight(o with { Result = "interrupted", Title = "Lesson interrupted", Detail = "The lesson was restarted." });
        }
        Log("=== restart from the command center: the aircraft goes back to the start of the lesson");
        _sim.Command(LessonCommand.ScreenFade, 1);   // black while the aircraft jumps back (bridge, tested 22/11)
        Thread.Sleep(600);
        _sim.Command(LessonCommand.SimPause, 0);
        _sim.RestorePose(pose);
        ResetLesson();
        _ = Task.Delay(1200).ContinueWith(_ => _sim.Command(LessonCommand.ScreenFade, 0));
        _console.LessonStarted(Lesson.Id, Title(Lesson), Lesson.FsxBriefing);
        _console.ClearOutcome();
        _console.Add("Lesson restarted", LessonConsole.InfoLevel);
        // as at the start from the MSFS menu (26/11): paused on Rod's briefing until "Fly this lesson"
        HoldForBriefing();
        return true;
    }

    /// <summary>A new run of the lesson script (ready-to-fly click, restart).</summary>
    private void ResetLesson()
    {
        _runner.Context.Sound.StopAll();   // the old run's clip would go on over the new one
        _runner.ReleasePilotThrottle();
        _runner.RepairEngines();
        _engineFailures?.Reset();
        if (_hoopsPlaced) { _sim.Hoops.Clear(); _hoopsPlaced = false; }
        _runner = _createRunner();
        _track.Clear();
        _simUtcStart = null;
        _console.ClearTrack();
        _started = DateTime.Now;
        _lastTrack = double.NegativeInfinity;
        _timedOut = false;
        _radiosApplied = false;
        _lastBrakeReassert = double.NegativeInfinity;
        _lastState = "";
        _crashed = false;
        _stoppedByPilot = false;
        _outcomeDone = false;
        _finishedLogged = false;
        _finishedAt = double.NaN;
    }

    /// <summary>Speed, altitude and power at a state change (the "sim:" line comes only every 5 s).</summary>
    private string Snapshot()
    {
        double R(LessonVar v) => _sim.Read(v);
        var power = _sim.Profile.Jet
            ? $"N1 {R(LessonVar.N1Percent):0.0}/{R(LessonVar.Engine2N1Percent):0.0} thr {R(LessonVar.Throttle):0.00}/{R(LessonVar.Throttle2):0.00} A/T {R(LessonVar.ApAutothrottleArmed):0}"
            : $"MP {R(LessonVar.ManifoldPressureInHg):0.0} RPM {R(LessonVar.EngineRpm):0} thr {R(LessonVar.Throttle):0.00}";
        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"IAS {R(LessonVar.IndicatedAirspeedKnots):0} ALT {R(LessonVar.IndicatedAltitudeFeet):0} VS {R(LessonVar.VerticalSpeedFpm):0} {power}");
    }

    /// <summary>Saves the flight for the flight analysis and the progress log (FlightLog).</summary>
    private void SaveFlight(LessonOutcome outcome)
    {
        if (_flights is null || _track.Count < 3) return;
        try
        {
            var aircraft = (_sim as RodMachado.Msfs.MsfsLessonSim)?.AircraftTitle;
            var id = _flights.Save(FlightLog.Create(Lesson.Id, Title(Lesson), _started, outcome, _console.LessonMessages(), _simUtcStart,
                string.IsNullOrWhiteSpace(aircraft) ? null : aircraft.Trim()));
            Log($"flight saved: {id}");
            _console.FlightSaved();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log($"flight not saved: {e.Message}"); }
    }

    public void Dispose()
    {
        if (Current == this) Current = null;
        // closed before the end (another flight, back to the menu, instructor closed): saved as interrupted
        if (!_outcomeDone && _track.Count >= 10)
        {
            var o = LessonOutcomes.Build(Lesson.Id, _console.LessonMessages(), false, false, true, 0, _runner.Context.SimElapsed, _difficulty, _track.ToList());
            SaveFlight(o with { Result = "interrupted", Title = "Lesson interrupted", Detail = "The lesson was closed before its end." });
        }
        _runner.ReleasePilotThrottle();
        _runner.RepairEngines();
        if (_awaitingFly)
        {
            _awaitingFly = false;
            _console.SetAwaitingFly(false);
            _sim.Command(LessonCommand.SimPause, 0);
        }
        _console.LessonClosed();
        if (_hoopsPlaced) _sim.Hoops.Clear();
        _sim.Hoops.LogTo = null;
        _log.Dispose();
    }
}
