using RodMachado.FsxAssets;
using RodMachado.Instructor;
using RodMachado.Msfs;

// FsxLearningCenter.Instructor - the instructor (and, with "help", the developer console).
// Run it while MSFS 2024 is in a free flight, then type commands (see "help").
// Later this app will be started by MSFS through exe.xml and driven by the toolbar panel.

const string AppName = RodMachado.Lessons.ModInfo.LongName;

// started by MSFS 2024 (exe.xml: --auto --nowindow --hidden): no console window, the lines in logs\instructor-*.log; with
// --auto only one instructor runs (the Start menu one and the MSFS one would compete for SimConnect and the panel's port)
InstructorConsole.Start(hidden: args.Contains("--hidden"));
using var singleInstance = args.Contains("--auto") ? InstructorConsole.SingleInstance() : null;
if (args.Contains("--auto") && singleInstance is null)
{
    Console.WriteLine("Another instructor is already running: this one closes.");
    return 0;
}

using var client = new SimConnectClient();
var opened = new ManualResetEventSlim();
client.Opened += (name, version) => { Console.WriteLine($"Connected to {name} {version}"); opened.Set(); };
client.Quit += () => Console.WriteLine("[SimConnect] simulator closed");
client.ExceptionReceived += info => Console.WriteLine($"[SimConnect] {info}");
client.ActionCompleted += (action, request) => Console.WriteLine($"[SimConnect] {action} request {request} completed");

Console.WriteLine("Connecting to MSFS 2024...");
// MSFS 2024 only: with MSFS 2020 running (and no MSFS 2024) the instructor does not connect
while (MsfsInstallation.Running() == RunningSimulator.Msfs2020Only || !client.TryOpen(AppName))
{
    Console.WriteLine(MsfsInstallation.Running() == RunningSimulator.Msfs2020Only
        ? "MSFS 2020 is running: Rod Machado's lessons are for MSFS 2024 only. Waiting for MSFS 2024 (Ctrl+C to quit)."
        : "MSFS not reachable, retrying in 5 s (Ctrl+C to quit).");
    Thread.Sleep(5000);
}
if (!opened.Wait(TimeSpan.FromSeconds(10)))
    Console.WriteLine("Warning: no OPEN message received from the simulator.");

using var sim = new MsfsSimulator(client) { SoundPackageName = CommunityPackageWriter.PackageFolderName };
sim.Initialize();

// Start freeze: when an air-start flight begins (airspeed jumps from 0 to flying speed), altitude and
// attitude are frozen for a few seconds so the aircraft is perfectly steady while the pilot gets settled.
// The trim in the FLT already keeps it level afterwards; without this app the flight simply starts unfrozen.
var startFreezeSeconds = 15.0; // 17/11: 15 s (Rod starts talking after 10 s, still frozen)
var wasStopped = true;
using var startFreezeWatch = new System.Threading.Timer(_ =>
{
    if (!sim.HasState || startFreezeSeconds <= 0) return;
    var s = sim.ReadState();
    if (s.OnGround || s.IndicatedAirspeedKnots < 5) { wasStopped = true; return; }
    if (!wasStopped || s.IndicatedAirspeedKnots < 30) return;
    wasStopped = false;
    // Only steady starts: all FSX lessons start wings level (|bank| <= 0.6°), but the ATP descent/ILS
    // solo flights start with -7° pitch in a planned descent, where freezing would stop the descent.
    if (Math.Abs(s.BankDegrees) > 3 || Math.Abs(s.PitchDegrees) > 3)
    {
        Console.WriteLine($"[start] air start not level (pitch {s.PitchDegrees:F1}°, bank {s.BankDegrees:F1}°): no freeze");
        return;
    }
    sim.SetFreeze(true);
    Console.WriteLine($"[start] air start detected: frozen for {startFreezeSeconds:F0} s");
    var release = startFreezeSeconds;
    Task.Delay(TimeSpan.FromSeconds(release)).ContinueWith(_task =>
    {
        sim.SetFreeze(false);
        Console.WriteLine("[start] released");
    });
}, null, 0, 50);

using var tools = new CockpitTools(client, Path.Combine(RodMachado.Lessons.LogFiles.Folder, $"tools-{DateTime.Now:yyyyMMdd-HHmmss}.log"));

// Lessons: the local copy of the FSX files made by the installer (scripts, texts, briefings, clip lengths, map data):
// FSX itself is not needed after the installation. RML_FSX / --fsx point to an FSX folder (development).
var settings = UserSettings.Load();
RodMachado.Lessons.LogFiles.AddPrivate(settings.PilotName);   // the pilot's name never reaches the logs
// the C172 of the lessons: the G1000 when the installer found no C172 Classic (fasi finali §7)
RodMachado.Lessons.AircraftProfile.C172 = RodMachado.Lessons.AircraftProfile.FindById(settings.C172Aircraft ?? "") ?? RodMachado.Lessons.AircraftProfile.C172Classic;
var fsxRoot = Environment.GetEnvironmentVariable("RML_FSX")
              ?? (args.Length > 1 && args[0] == "--fsx" ? args[1] : null)
              ?? (FsxLocalCopy.IsComplete(FsxLocalCopy.DefaultFolder) ? FsxLocalCopy.DefaultFolder : null)
              ?? settings.FsxFolder
              ?? @"C:\Program Files (x86)\Steam\steamapps\common\FSX";
Console.WriteLine($"FSX files: {fsxRoot}");
var logFolder = RodMachado.Lessons.LogFiles.Folder;
// lesson tips name the MSFS controls in the language of the simulator (read from its own texts)
var commandNames = new MsfsCommandNames(line => Console.WriteLine(line));
RodMachado.Lessons.LessonHints.CommandName = commandNames.Get;
// the hints follow the language of the user's FSX: its lesson texts are mapped to the English ones the hints are keyed on
RodMachado.Lessons.LessonHints.LoadMessages(Path.Combine(fsxRoot, "messages"));

// Command center: the lesson messages and status (LessonConsole), served to the MSFS toolbar panel and any browser
// by the local web server, and shown in the desktop window (unless --nowindow)
var console = new RodMachado.Lessons.LessonConsole
{
    Difficulty = Enum.TryParse<RodMachado.Lessons.LessonDifficulty>(settings.Difficulty, true, out var savedDifficulty)
        ? savedDifficulty : RodMachado.Lessons.LessonDifficulty.Normal,
};
RodMachado.Lessons.LessonHints.Difficulty = console.Difficulty;   // the numbers of the notices follow the difficulty
// flights saved at the end of every lesson (flight analysis, progress log)
var flights = new RodMachado.Lessons.FlightLog(Path.Combine(UserSettings.DefaultFolder, "flights"));
// airports, runways and navaids of MSFS 2024 for the flight analysis map, read around the aircraft during the lessons
using var mapData = new MsfsMapData(client, Path.Combine(UserSettings.DefaultFolder, "mapdata.json"), line => Console.WriteLine(line));
await using var panelServer = PanelServer.TryStart(console, settings.Port, settings.Token, fsxRoot, flights, () => mapData.Json,
    line => Console.WriteLine(line));
if (panelServer is not null) CommandCenter.WebUrl = $"{panelServer.Url}?t={settings.Token}";

MsfsLessonSim? lessonSimInstance = null;
MsfsLessonSim LessonSim()
{
    if (lessonSimInstance is not null) return lessonSimInstance;
    // in the lesson log too (737 A/T switch, inputs): until 1/12 they went only to the console, which nobody sees with --auto
    lessonSimInstance = new MsfsLessonSim(client, sim, line =>
    {
        try { if (LessonSession.Current is { } current) { current.Log(line); return; } } catch (ObjectDisposedException) { }   // lesson closing
        Console.WriteLine(line);
    });
    lessonSimInstance.TextShown += (text, level) => console.Add(text, level);
    if (!args.Contains("--nowindow")) CommandCenter.Start(console);
    return lessonSimInstance;
}

// The commands of the command center (desktop window, toolbar panel, browser)
void ProcessCommands(LessonSession? session, FlightWatcher? watcher)
{
    while (console.TryTake(out var command))
    {
        // every command of the panel in the log (8/12: what the user clicked, for the reports)
        Console.WriteLine($"[command center] {command.Name}{(string.IsNullOrEmpty(command.Value) ? "" : " " + command.Value)}"
            + (session is null ? "" : $" (lesson {session.Lesson.Id})"));
        switch (command.Name)
        {
            case "key1": session?.UserKey(1); break;
            case "key2": session?.UserKey(2); break;
            case "pause": lessonSimInstance?.Command(RodMachado.Lessons.LessonCommand.SimPause, 1); break;
            case "resume": lessonSimInstance?.Command(RodMachado.Lessons.LessonCommand.SimPause, 0); break;
            // step 8: a VOR, ILS or NDB clicked on the Flight analysis map tunes NAV1, NAV2 or the ADF
            case "radio":
                if (RodMachado.Lessons.RadioTuning.Parse(command.Value) is not { } tune) Console.WriteLine($"[command center] radio: '{command.Value}' not valid");
                else if (lessonSimInstance is null) Console.WriteLine("[command center] radio: no flight");
                else Console.WriteLine(RodMachado.Lessons.RadioTuning.Apply(lessonSimInstance, tune));
                break;
            case "end": session?.Stop(); break;
            // "Progression" and "Messages" tabs: Rod stops the sentence he is saying
            case "skip-sentence": session?.SkipSentence(); break;
#if DEBUG
            // test aid, Ctrl+Shift+J in the desktop window: jump to a late point of the lesson (LessonTestJump)
            case "jump-test":
                if (session is null) console.Add("Test jump: no lesson running", RodMachado.Lessons.LessonConsole.InfoLevel);
                else session.AskTestJump();
                break;
            // Ctrl+Shift+K: the second jump (Commercial 1: a few miles before the landing)
            case "jump-test-2":
                if (session is null) console.Add("Test jump: no lesson running", RodMachado.Lessons.LessonConsole.InfoLevel);
                else session.AskTestJump(2);
                break;
            // Ctrl+Shift+L: the third jump (ATP 3: just before the turn to 085 toward the localizer)
            case "jump-test-3":
                if (session is null) console.Add("Test jump: no lesson running", RodMachado.Lessons.LessonConsole.InfoLevel);
                else session.AskTestJump(3);
                break;
#endif
            // Documentation tab: "Fly this lesson" (button, or the Fly This Lesson Now link of Rod's briefing page)
            case "fly": session?.Fly(); break;
            case "restart":
                // SimConnect_FlightLoad of the activity flight does nothing in MSFS 2024 (20/11 22:13): the lesson starts
                // again in place, the aircraft back where it started, then paused on Rod's briefing until "Fly this
                // lesson", as a start from the MSFS menu (26/11; no start freeze, 20/11 22:29)
                if (session is null || !session.RestartFromStart())
                    console.Add("Restart: load the lesson again from the MSFS menu", RodMachado.Lessons.LessonConsole.InfoLevel);
                break;
            case "difficulty" when Enum.TryParse<RodMachado.Lessons.LessonDifficulty>(command.Value, true, out var d):
                if (d == console.Difficulty) break;
                console.Difficulty = d;
                if (session is null || session.Concluded) RodMachado.Lessons.LessonHints.Difficulty = d;   // the differences tab
                settings.Difficulty = d.ToString();
                try { settings.Save(); } catch (IOException) { }
                console.Add(session is null || session.Concluded
                    ? $"Difficulty {d}"
                    : $"Difficulty {d}: it applies when the lesson starts again (Restart)", RodMachado.Lessons.LessonConsole.InfoLevel);
                break;
            default: Console.WriteLine($"[command center] unknown command '{command.Name}'"); break;
        }
    }
}

#if !DEBUG
// the published instructor (Release build): it only follows MSFS 2024, the developer console below is not in it
RunAuto(waitForEnter: false);
return 0;
#pragma warning disable CS0162   // the developer console below is not reached in Release
#else
if (args.Contains("--auto"))
{
    RunAuto(waitForEnter: false);
    return 0;
}
#endif

PrintHelp();

(RodMachado.Msfs.FlowWatch Watch, StreamWriter File, string Path)? flowWatch = null;   // "flowwatch" on/off
while (true)
{
    Console.Write("> ");
    var line = Console.ReadLine();
    if (line is null) break;
    var (command, options, text) = Parse(line);
    try
    {
        switch (command)
        {
            case "": break;
            case "quit" or "exit": return 0;
            case "help": PrintHelp(); break;
            case "chartdata": ChartData(); break;
            case "state": WatchState(text == "fast" ? 100 : 500); break;
            case "say": Say(options, text); break;
            case "sound": Sound(options); break;
            case "actions": ProbeActionNames(); break;
            case "highlight": Console.WriteLine($"ExecuteAction sent, packet {sim.HighlightWith(text, TimeSpan.FromSeconds(5))}"); break;
            case "ap": sim.SetAutopilotMaster(text == "on"); Console.WriteLine("sent"); break;
            case "autotrim": AutoTrim(text); break;
            case "lvar" or "pulse":
            {
                var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var name = parts[0];
                var value = double.Parse(parts[1].Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
                sim.SetLVar(name, value);
                Console.WriteLine($"L:{name} = {value}");
                if (command == "pulse")
                    _ = Task.Delay(2000).ContinueWith(_task => { sim.SetLVar(name, 0); Console.WriteLine($"L:{name} = 0"); });
                break;
            }
            case "rod":
                Console.WriteLine(sim.TrySayClip(text) ? $"Rod: {text}" : $"clip '{text}' is not in the bridge ({RodMachado.Msfs.BridgeClips.All.Count} clips)");
                break;
            case "stoptest":
            {
                // stoptest [clip] [seconds]: Rod stopped while he speaks
                var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                StopTest(parts.Length > 0 ? parts[0] : "a1-11", parts.Length > 1 ? parts[1] : null);
                break;
            }
            // tests of 22/11 evening (bridge): pilot's input filter, fade at the Restart
            case "filtertest": FilterTest(text.Length > 0 ? int.Parse(text) : 1); break;
            // probe of 22/11 22:45: loading triggers, flow events and system events around the ready-to-fly click
            case "flowwatch":
            {
                // started and stopped by the same command: the console stays free for the other commands
                if (flowWatch is { } running)
                {
                    running.Watch.Dispose();
                    lock (running.File) running.File.Dispose();
                    flowWatch = null;
                    Console.WriteLine($"flowwatch stopped, log written to {running.Path}");
                    break;
                }
                var log = Path.Combine(RodMachado.Lessons.LogFiles.Folder, $"flowwatch-{DateTime.Now:yyyyMMdd-HHmmss}.log");
                Directory.CreateDirectory(Path.GetDirectoryName(log)!);
                var file = new StreamWriter(log) { AutoFlush = true };
                var watch = new RodMachado.Msfs.FlowWatch(client, line => { Console.WriteLine(line); lock (file) file.WriteLine(line); });
                flowWatch = (watch, file, log);
                break;
            }
            case "panel":
                sim.PulseLVar("RML_PANEL", int.Parse(text));
                Console.WriteLine(text switch
                {
                    "1" => "PANEL_RODMACHADO_LESSONS_SHOW: the Rod Machado panel opens",
                    "3" => "PANEL_RODMACHADO_LESSONS_HIDE: the panel closes",
                    _ => "unknown: 1 opens the panel, 3 closes it",
                });
                break;
            case "fadetest":
                sim.PulseLVar("RML_FADE", 1);
                Console.WriteLine("  fade to black...");
                Thread.Sleep(2500);
                sim.PulseLVar("RML_FADE", 2);
                Console.WriteLine("  ...and back: did the screen go black for about two seconds?");
                break;
            case "inputs":
                foreach (var (name, hash) in tools.InputEventsAsync(text.Length > 0 ? text : null).GetAwaiter().GetResult())
                    tools.Log($"  {name}  (0x{hash:X16})");
                break;
            case "input":
            {
                var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var value = parts.Length > 1 ? double.Parse(parts[1].Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture) : 1;
                tools.SetInputEventAsync(parts[0], value).GetAwaiter().GetResult();
                Thread.Sleep(1500);
                tools.ApStateAsync().GetAwaiter().GetResult();
                break;
            }
            case "event":
            {
                var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                tools.Transmit(parts[0], parts.Length > 1 ? uint.Parse(parts[1]) : 0);
                Thread.Sleep(1500);
                tools.ApStateAsync().GetAwaiter().GetResult();
                break;
            }
            case "apstate": tools.ApStateAsync().GetAwaiter().GetResult(); break;
            case "lesson": RunLesson(text); break;
            case "auto": RunAuto(waitForEnter: true); break;
            case "ils": tools.IlsTestAsync().GetAwaiter().GetResult(); break;
            case "adf": tools.SetAdf(double.Parse(text.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture)); break;
            case "hoop":
            {
                // hoop [metres]: one test hoop ahead; "hoop ils": the hoops along the NAV1 ILS; "hoop off": remove them
                var hoops = LessonSim().Hoops;
                var arg = text.Trim().ToLowerInvariant();
                if (arg == "off") hoops.Clear();
                else if (arg == "ils") Console.WriteLine($"{hoops.PlaceAlongNav1IlsAsync().GetAwaiter().GetResult()} hoops requested");
                else hoops.PlaceAheadAsync(arg.Length > 0 ? double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture) : 400).GetAwaiter().GetResult();
                break;
            }
            case "compat":
            {
                // Compatibility probe: run it in Private Lesson 1 (air start near Seattle)
                var log = Path.Combine(RodMachado.Lessons.LogFiles.Folder, $"compat-{DateTime.Now:yyyyMMdd-HHmmss}.log");
                var probe = new CompatibilityProbe(client, sim, log, question =>
                {
                    Console.WriteLine();
                    Console.WriteLine($">>> {question}");
                    Console.Write(">>> ");
                    return Console.ReadLine();
                });
                // "compat ground": only the ground starts vs the MSFS taxiways (load the lesson on the ground first)
                // "compat geo": only the navaid geometry FSX vs MSFS (declinations, localizer courses, glide slopes)
                // "compat aircraft": only the lesson aircraft (Baron G58 / 737 MAX 8 loaded, in flight) and its autopilot modes
                // "compat watch": reads the input events of the 737 every 2 s and logs the ones that change while the user presses MCP buttons
                // "compat jet": only the 737 MAX 8 autothrottle / lever control / NAV and APR buttons (in flight, north of KPWT)
                // "compat at": 737 MAX 8 in level flight: speed knob, CMD, SPD, A/T arm switch, SPD again, levers watched
                probe.RunAsync(groundOnly: text.Trim().Equals("ground", StringComparison.OrdinalIgnoreCase),
                               geometryOnly: text.Trim().Equals("geo", StringComparison.OrdinalIgnoreCase),
                               aircraftOnly: text.Trim().Equals("aircraft", StringComparison.OrdinalIgnoreCase),
                               jetOnly: text.Trim().Equals("jet", StringComparison.OrdinalIgnoreCase),
                               watchOnly: text.Trim().Equals("watch", StringComparison.OrdinalIgnoreCase),
                               autothrottleOnly: text.Trim().Equals("at", StringComparison.OrdinalIgnoreCase),
                               vorOnly: text.Trim().Equals("vor", StringComparison.OrdinalIgnoreCase)).GetAwaiter().GetResult();
                Console.WriteLine($"Log written to {log}");
                break;
            }
            case "focus":
            {
                // focus NAME|N [seconds]   (FSX gauge name, e.g. Airspeed, Heading_Indicator, or bridge index)
                var name = text;
                var seconds = 8.0;
                var last = text.LastIndexOf(' ');
                if (last > 0 && double.TryParse(text[(last + 1)..], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var focusSeconds))
                {
                    name = text[..last];
                    seconds = focusSeconds;
                }
                if (name.Length == 0)
                {
                    foreach (var (title, list) in new[] { ("C172 Classic", RodMachado.Msfs.BridgeInstruments.C172Classic),
                                 ("Baron G58", RodMachado.Msfs.BridgeInstruments.BaronG58), ("737 MAX 8", RodMachado.Msfs.BridgeInstruments.Boeing737Max8) })
                    {
                        Console.WriteLine($" {title} (focus N: by number on any aircraft)");
                        foreach (var i in list)
                            Console.WriteLine($"  {i.Index,2} {string.Join(" / ", i.FsxNames),-28} {string.Join(", ", i.PartIds)}");
                    }
                    break;
                }
                Console.WriteLine(sim.TryHighlight(name, TimeSpan.FromSeconds(seconds))
                    ? $"highlight {name} for {seconds:F0} s"
                    : $"unknown instrument '{name}' (type 'focus' for the list)");
                break;
            }
            case "startfreeze":
                startFreezeSeconds = text == "off" ? 0 : double.Parse(text.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
                Console.WriteLine(startFreezeSeconds > 0 ? $"air starts frozen for {startFreezeSeconds:F0} s" : "start freeze disabled");
                break;
            case "freeze":
                sim.SetFreeze(text != "off");
                Console.WriteLine(text == "off" ? "altitude and attitude released" : "altitude and attitude frozen");
                break;
            case "throttle":
                sim.HoldThrottle(text == "off" ? null : double.Parse(text) / 100);
                Console.WriteLine(text == "off" ? "throttle released" : $"holding throttle at {text}%");
                break;
            default: Console.WriteLine($"Unknown command '{command}'. Type help."); break;
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error: {ex.Message}");
    }
}
return 0;

// Flies one lesson now (the matching activity must be loaded): Enter stops, [ and ] are FSX Ctrl+[ / Ctrl+].
void RunLesson(string id)
{
    var lessonSim = LessonSim();
    while (!lessonSim.HasData) Thread.Sleep(100);
    using var session = LessonSession.Start(id, fsxRoot, lessonSim, logFolder, console, console.Difficulty, flights, mapData);
    Console.WriteLine($"Lesson {session.Lesson.Id} running. Log: {session.LogPath}. Enter stops, [ and ] = Ctrl+[ / Ctrl+].");
    while (true)
    {
        session.Tick();
        ProcessCommands(session, null);
        if (Console.KeyAvailable)
        {
            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Enter) { session.Log("stopped by the user (Enter)"); break; }
            if (key.KeyChar == '[') session.UserKey(1);
            if (key.KeyChar == ']') session.UserKey(2);
        }
        Thread.Sleep(100);
    }
}

// End-user mode: follows the flights MSFS loads and runs the lesson of our activities.
void RunAuto(bool waitForEnter)
{
    var lessonSim = LessonSim();
    using var watcher = new FlightWatcher(client);
    LessonSession? session = null;
    var sessionLoads = watcher.LoadCount;
    // free flights (step 5): recorded outside the lessons, saved when another flight is loaded or MSFS closes
    var freeFlight = new RodMachado.Lessons.FreeFlightRecorder(lessonSim, flights, console,
        (lat, lon) => mapData.NearestAirport(lat, lon), () => lessonSim.AircraftTitle, line => Console.WriteLine(line),
        (lat, lon) => mapData.EnsureAround(lat, lon));
    // the logbook lines of the lessons get their airports from the facilities MSFS gives around the aircraft
    RodMachado.Lessons.FlightLog.NearestAirport = (lat, lon) => mapData.NearestAirport(lat, lon);
    try
    {
        var removed = flights.Cleanup(DateTime.Now);
        Console.WriteLine($"Saved flights: kept 12 months (lessons) and 3 months (free flights){(removed > 0 ? $", {removed} older removed" : "")}");
    }
    catch (IOException e) { Console.WriteLine($"Saved flights not cleaned up: {e.Message}"); }
    // already in a flight that is not a lesson (the instructor started by hand): recorded from now on
    if (watcher.Current is { } already && FlightWatcher.LessonId(already) is null) freeFlight.Start(DateTime.Now);
    Console.WriteLine("Waiting for a Rod Machado lesson: start it from the Activities menu (Enter stops).");
    Console.WriteLine("If the lesson is already loaded, use: lesson ID");
    var quit = false;
    client.Quit += () => quit = true;
    while (!quit)
    {
        // every flight load starts again, also the same lesson reloaded (Restart, or from the MSFS menu)
        var loads = watcher.LoadCount;
        if (loads != sessionLoads && watcher.Current is { } flight)
        {
            sessionLoads = loads;
            freeFlight.Finish(DateTime.Now, "another flight loaded");
            session?.Log("a flight was loaded: lesson closed");
            session?.Dispose();
            session = null;
            var id = FlightWatcher.LessonId(flight);
            Console.WriteLine($"Flight loaded: {flight} -> {(id ?? "not a lesson")}");
            if (id is not null && RodMachado.FsxAssets.Activities.LessonCatalog.Find(id) is not null)
            {
                while (!lessonSim.HasData) Thread.Sleep(100);
                session = LessonSession.Start(id, fsxRoot, lessonSim, logFolder, console, console.Difficulty, flights, mapData, loadedNow: true);
                session.Log($"flight {flight}");
            }
            else freeFlight.Start(DateTime.Now);
        }
        session?.Tick();
        if (session is null) freeFlight.Tick(DateTime.Now);
        ProcessCommands(session, watcher);
        if (waitForEnter && Console.KeyAvailable)
        {
            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.KeyChar == '[') session?.UserKey(1);
            if (key.KeyChar == ']') session?.UserKey(2);
        }
        Thread.Sleep(100);
    }
    freeFlight.Finish(DateTime.Now, quit ? "MSFS closed" : "instructor closed");
    session?.Dispose();
}

// Input filter test (22/11 evening): set n of the pilot's input keys disabled for 14 s while the pilot moves the throttle
// lever (sets 1-2) or the yoke (set 3); at +7 s the instructor moves the throttle as Rod does (THROTTLE1_SET), which must
// still work; then everything enabled again.
void FilterTest(int set)
{
    var lessonSim = LessonSim();
    var start = DateTime.Now;
    void Step(string text) => Console.WriteLine($"  +{(DateTime.Now - start).TotalSeconds:0.0} s  {text}");
    sim.PulseLVar("RML_FILTER", set);
    Step($"input filter {set} on: move the {(set == 3 ? "yoke (pitch)" : "throttle lever")} now, all the way, several times");
    var sentRod = false;
    while ((DateTime.Now - start).TotalSeconds < 14)
    {
        Thread.Sleep(1000);
        if (!sentRod && (DateTime.Now - start).TotalSeconds >= 7)
        {
            sentRod = true;
            lessonSim.Command(RodMachado.Lessons.LessonCommand.Throttle, 0.3);
            Step("instructor: throttle to 30 % as Rod does (THROTTLE1_SET)");
        }
        Step($"throttle lever {lessonSim.Read(RodMachado.Lessons.LessonVar.Throttle) * 100:0} %   elevator {lessonSim.Read(RodMachado.Lessons.LessonVar.ElevatorPosition):+0.00;-0.00}");
    }
    sim.PulseLVar("RML_FILTER", 9);
    Step("input filter off: the lever and the yoke must answer again. Tell Claude whether they were blocked and whether Rod's 30 % went through");
}

// Stopping Rod (22/11): a long clip, Rod stopped after a few seconds, then a short clip that must play normally.
void StopTest(string clip, string? secondsText)
{
    var seconds = secondsText is null ? 3 : double.Parse(secondsText.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
    var start = DateTime.Now;
    void Step(string text) => Console.WriteLine($"  +{(DateTime.Now - start).TotalSeconds:0.0} s  {text}");
    if (!sim.TrySayClip(clip)) { Console.WriteLine($"clip '{clip}' is not in the bridge"); return; }
    Step($"Rod: {clip} (long clip)");
    Thread.Sleep(TimeSpan.FromSeconds(seconds));
    sim.StopRod();
    Step("stop sent: Rod must stop now");
    Thread.Sleep(TimeSpan.FromSeconds(6));
    sim.TrySayClip("a1-2");
    Step("Rod: a1-2 (\"Let's hop to it...\"): it must play at once");
    Thread.Sleep(TimeSpan.FromSeconds(8));
    Step("end of the test");
}

// Developer (5/12): the airports, runways and navaids of MSFS 2024 around the start of every activity of the installed package,
// for the lesson charts drawn by the installer (msfs/charts/chartdata.json). Read with SimConnect, never from the sim's files.
// MSFS lists only the facilities around the aircraft: the aircraft is moved to each area (10,000 ft) and the lists asked again.
void ChartData()
{
    var community = settings.CommunityFolder ?? MsfsInstallation.Detect().FirstOrDefault()?.CommunityFolder;
    var missions = community is null ? null : Path.Combine(community, CommunityPackageWriter.PackageFolderName,
        RodMachado.FsxAssets.Activities.ActivityPackageBuilder.MissionsFolder.Replace('/', Path.DirectorySeparatorChar));
    if (missions is null || !Directory.Exists(missions)) { Console.WriteLine($"chartdata: activities not found ({missions})"); return; }
    var starts = new List<(string Id, double Lat, double Lon)>();
    foreach (var file in Directory.EnumerateFiles(missions, "*.FLT", SearchOption.AllDirectories))
    {
        var simVars = RodMachado.FsxAssets.Flights.FltDocument.Load(file).Section("SimVars.0");
        if (simVars?.Get("Latitude") is { } la && simVars.Get("Longitude") is { } lo &&
            RodMachado.FsxAssets.Activities.ActivityFlightBuilder.ParseCoordinate(la) is { } lat &&
            RodMachado.FsxAssets.Activities.ActivityFlightBuilder.ParseCoordinate(lo) is { } lon)
            starts.Add((Path.GetFileNameWithoutExtension(file), lat, lon));
    }
    // one read for the starts within 40 km of each other; 150 km around each covers the whole chart
    var centres = new List<(double Lat, double Lon)>();
    foreach (var (_, lat, lon) in starts)
        if (!centres.Any(c => GreatCircleKm(c.Lat, c.Lon, lat, lon) < 40)) centres.Add((lat, lon));
    Console.WriteLine($"chartdata: {starts.Count} activities, {centres.Count} areas");
    var all = new RodMachado.Lessons.MapData();
    foreach (var (lat, lon) in centres)
    {
        tools.Teleport(lat, lon, 10_000);
        Console.WriteLine($"  moved to {lat:0.000},{lon:0.000}, waiting 20 s for MSFS to load the area...");
        Thread.Sleep(20_000);
        mapData.ForgetLists();
        var map = mapData.ReadAroundAsync(lat, lon, 150).GetAwaiter().GetResult();
        all = all.Merge(map);
        Console.WriteLine($"  {lat:0.000},{lon:0.000}: {map.Airports.Count} airports, {map.Navaids.Count} navaids");
    }
    if (all.Airports.Count == 0)
    {
        Console.WriteLine("chartdata: MSFS gave no data. Start a flight (any free flight) and run chartdata again.");
        return;
    }
    var output = Path.Combine(UserSettings.DefaultFolder, "chartdata.json");
    File.WriteAllText(output, all.ToJson());
    Console.WriteLine($"chartdata: {all.Airports.Count} airports, {all.Navaids.Count} navaids written to {output}");
}

static double GreatCircleKm(double lat1, double lon1, double lat2, double lon2)
{
    double R(double d) => d * Math.PI / 180;
    var a = Math.Pow(Math.Sin(R(lat2 - lat1) / 2), 2) + Math.Cos(R(lat1)) * Math.Cos(R(lat2)) * Math.Pow(Math.Sin(R(lon2 - lon1) / 2), 2);
    return 6371 * 2 * Math.Asin(Math.Sqrt(a));
}

void PrintHelp() => Console.WriteLine("""
    Commands:
      chartdata                           developer: MSFS 2024 airports and navaids around every activity, for the lesson charts
      state [fast]                        print the aircraft state twice per second, or every 0.1 s (Enter to stop)
      say [--layout NAME|all] [text]      show an instructor dialog, trying one or all parameter layouts
      sound [--layout NAME] [--clip p1-1] play a voice clip from the Community package, trying several path forms
      highlight PART_ID                   probe: FocusInstrumentAction via SimConnect_ExecuteAction (does not work)
      actions                             check which ExecuteAction names MSFS recognises
      ap on|off                           autopilot master
      throttle 0..100|off                 hold the throttle lever at a percentage, or release it
      freeze on|off                       freeze altitude and attitude (the aircraft keeps moving forward)
      lvar NAME VALUE / pulse NAME VALUE  write L:NAME (pulse: back to 0 after 2 s)
      rod CLIP                            Rod speaks a FSX voice clip through the sim (e.g. rod p1-1)
      stoptest [clip] [s]                 long clip (a1-11), Rod stopped after 3 s, then a1-2 (must play at once)
      filtertest 1|3                      pilot's input keys disabled 14 s (1 throttle axes and keys, 3 elevator), Rod's throttle at +7 s
      fadetest                            fade to black and back (Restart)
      flowwatch                           starts / stops the log of the bridge's counters, system events, camera, sim time and touchdowns
      panel 1|3                           opens / closes the Rod Machado toolbar panel (bridge)
      focus [NAME|N] [seconds]            highlight an instrument through the bridge (no args: list)
      inputs [FILTER]                     list the aircraft input events (cockpit buttons), e.g. inputs KAP140
      input NAME [VALUE]                  set an input event (default 1), then print the autopilot state
      lesson ID                           fly a lesson with its FSX script (e.g. lesson Private_Lesson01); log in logs\lesson-*.log
      auto                                follow the loaded activity and run its lesson (as MSFS will start the app)
      event NAME [VALUE]                  send a K: event (e.g. event AP_NAV1_HOLD), then print the autopilot state
      apstate                             autopilot locks and NAV1 signal
      ils                                 KBFI 14R ILS test: 10 nm final, ADF on 362 (NOLLA), logs needles, DME, ADF and markers
      adf KHZ                             tunes ADF1 (e.g. adf 362)
      compat                              compatibility probe (navdata, airports, radios, autopilot, keys, text, result) -> logs\compat-*.log
      compat ground                       only the ground starts vs the MSFS taxiways and parking spots (also the current position)
      compat geo                          only the navaid geometry FSX vs MSFS (VOR declination, localizer course, glide slope)
      compat aircraft                     only the lesson aircraft (load the Baron G58 or the 737 MAX 8, in flight): engines, levers, FD, A/T, autobrake, input events, AP modes
      compat watch                        737 in flight: logs which input events change while you press the MCP buttons by hand (no commands sent)
      compat jet                          only the 737 MAX 8 in flight: autothrottle state and lever control, NAV/APR with the MCP buttons (north of KPWT, heading 200)
      compat at                           737 MAX 8 in level flight, no lesson: engages the autothrottle as a pilot does (speed knob, CMD, SPD, A/T arm, SPD) and watches the levers
      compat vor                          737 MAX 8 in the air, free flight: puts it 30 nm north of the Seattle VOR (course 161, as ATP 1) and watches while you press VOR/LOC by hand
      hoop [m] | hoop ils | hoop off      test of the FSX EFIS hoops: one hoop m ahead (400), the hoops along the NAV1 ILS, remove them
      startfreeze SECONDS|off             freeze air starts automatically for SECONDS (default 10)
      autotrim [knots]                    AP off, elevator/rudder centred, wings held level: trims and sets power for level flight (default 102 kt)
      quit
    Dialog layouts:
    """ + Environment.NewLine + string.Join(Environment.NewLine, DialogLayout.All.Select(l => $"      {l.Name,-16} {l.ActionId}")));

void WatchState(int intervalMs)
{
    Console.WriteLine("Press Enter to stop.");
    var clock = System.Diagnostics.Stopwatch.StartNew();
    while (!Console.KeyAvailable || Console.ReadKey(intercept: true).Key != ConsoleKey.Enter)
    {
        if (sim.HasState)
        {
            var s = sim.ReadState();
            Console.WriteLine($"{clock.Elapsed.TotalSeconds,6:F1}s IAS {s.IndicatedAirspeedKnots,5:F0} kt  ALT {s.PressureAltitudeFeet,6:F0} ft  VS {s.VerticalSpeedFpm,5:F0}  " +
                              $"PITCH {s.PitchDegrees,5:F1}  BANK {s.BankDegrees,5:F1}  HDG {s.HeadingMagneticDegrees,3:F0}  " +
                              $"RPM {s.EngineRpm,4:F0}  THR {s.ThrottlePercent,3:F0}%  GND {s.OnGround}  STALL {s.StallWarning}" +
                              (sim.Elevator is { } e ? $"  AP {(e.AutopilotMaster ? "ON" : "off")}/{(e.AutopilotAvailable ? "avail" : "n/a")}  FRZ {e.Frozen}" : ""));
        }
        Thread.Sleep(intervalMs);
    }
}

// Flies the aircraft hands-off: autopilot off, elevator axis centred, then adjusts the elevator trim
// (on vertical speed) and the throttle (on airspeed) until it flies level at the target speed.
// The result is what a lesson must start with so that it stays level before the autopilot engages.
void AutoTrim(string text)
{
    var target = text.Length > 0 ? double.Parse(text.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture) : 102;
    if (!sim.HasState || sim.Elevator is null) { Console.WriteLine("No aircraft data yet."); return; }

    sim.SetAutopilotMaster(false);
    var state = sim.ReadState();
    var throttle = state.ThrottlePercent;
    var trim = sim.Elevator.TrimDegrees;
    var lastVs = state.VerticalSpeedFpm;
    var lastBank = state.BankDegrees;
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var stableSince = (double?)null;
    var lastPrint = -1.0;
    const double step = 0.2;

    Console.WriteLine($"Autotrim to {target} kt: autopilot off, elevator and rudder centred, wings held level. Press Enter to stop.");
    while (!Console.KeyAvailable || Console.ReadKey(intercept: true).Key != ConsoleKey.Enter)
    {
        sim.CenterElevator();
        sim.CenterRudder();
        state = sim.ReadState();

        // Wings level with the ailerons only (the C172 rolls left hands-off from torque): this is just to
        // keep the measurement going, the pitch trim is what we are looking for. Bank: left negative.
        var bankRate = (state.BankDegrees - lastBank) / step;
        lastBank = state.BankDegrees;
        // AXIS_AILERONS_SET positive rolls LEFT (measured in the sim), so a left (negative) bank needs a negative value
        var aileron = (int)Math.Clamp(state.BankDegrees * 600 + bankRate * 400, -5000, 5000);
        sim.SetAileronAxis(aileron);
        var vs = state.VerticalSpeedFpm;
        var vsRate = (vs - lastVs) / step;
        lastVs = vs;

        // climbing (VS > 0) needs nose-down trim (more negative); damp on the VS trend to avoid the phugoid
        trim += Math.Clamp(-(vs * 0.00004 + vsRate * 0.00005), -0.03, 0.03);
        trim = Math.Clamp(trim, -15, 15);
        sim.SetElevatorTrim(trim);

        throttle = Math.Clamp(throttle + Math.Clamp((target - state.IndicatedAirspeedKnots) * 0.05, -0.3, 0.3), 20, 100);
        sim.HoldThrottle(throttle / 100);

        var t = clock.Elapsed.TotalSeconds;
        var stable = Math.Abs(vs) < 60 && Math.Abs(state.IndicatedAirspeedKnots - target) < 1.5;
        stableSince = stable ? stableSince ?? t : null;

        if (t - lastPrint >= 1)
        {
            lastPrint = t;
            var elevator = sim.Elevator;
            Console.WriteLine($"{t,6:F0}s IAS {state.IndicatedAirspeedKnots,5:F1} kt  VS {vs,5:F0}  PITCH {state.PitchDegrees,5:F1}  " +
                              $"TRIM {elevator?.TrimDegrees,6:F2}°  ELEV {elevator?.Position,5:F2}  THR {throttle,5:F1}%  " +
                              $"BANK {state.BankDegrees,5:F1}  AIL {aileron,6}" +
                              (stableSince is { } since ? $"  stable {t - since:F0}s" : ""));
        }

        if (stableSince is { } s0 && t - s0 >= 20)
        {
            Console.WriteLine($"Level at {target} kt: trim {sim.Elevator?.TrimDegrees:F2}°, throttle {throttle:F1}%.");
            Console.WriteLine("Save the flight now from the EFB (\"C172ClassicCruise.flt\"). The throttle stays held until 'throttle off'.");
            return;
        }
        if (t > 300) { Console.WriteLine("Not stable after 5 minutes, stopped."); return; }
        Thread.Sleep((int)(step * 1000));
    }
    Console.WriteLine("Stopped. The throttle stays held until 'throttle off'.");
}


void Say(Dictionary<string, string> options, string text)
{
    if (text.Length == 0) text = "Rod Machado test: fly straight and level.";
    var layouts = options.GetValueOrDefault("layout", "all") == "all"
        ? DialogLayout.All
        : [DialogLayout.Get(options["layout"])];

    foreach (var layout in layouts)
    {
        var packet = sim.SayWith(layout, $"[{layout.Name}] {text}", null, null);
        Console.WriteLine($"{layout.Name}: sent as packet {packet}. Watch the screen; errors appear as [SimConnect] lines.");
        Thread.Sleep(4000);
    }
}

void Sound(Dictionary<string, string> options)
{
    var layout = DialogLayout.Get(options.GetValueOrDefault("layout", "dialog-min"));
    var clip = options.GetValueOrDefault("clip", "p1-1");
    string[] soundForms = [$"{clip}.wav", clip, $"sound/lessons/{clip}.wav", $"lessons/{clip}.wav"];
    string?[] packages = [CommunityPackageWriter.PackageFolderName, CommunityPackageWriter.PackageFolderName.ToLowerInvariant(), null];

    foreach (var package in packages)
    foreach (var form in soundForms)
    {
        var packet = sim.SayWith(layout, $"Sound test: '{form}' in '{package ?? "(no package)"}'", form, package);
        Console.WriteLine($"packet {packet}: SoundFileName='{form}' PackageName='{package}'. Did you hear Rod? (Enter = next)");
        Console.ReadLine();
    }
}

// Sends every documented action name with a small dummy payload (an empty one is rejected
// as SIZE_MISMATCH before the name is even looked up). A name MSFS knows must answer
// INCORRECT_ACTION_PARAMS (or succeed); ACTION_NOT_FOUND means the name is not reachable from SimConnect.
void ProbeActionNames()
{
    string[] documented =
    [
        "OneShotSoundAction", "DialogAction", "InstructorDialogAction", "AITakeControlsAction",
        "ChangeAssistanceItemAction", "FailureAction", "PlaySoundAction", "StopSoundAction",
        "SoundEffectAction", "RTPCAction", "RumbleAction", "RefillAction", "ShowLogbookAction",
        "FadeToColorAction", "FocusInstrumentAction", "LookAtInstrumentAction",
        "RequestTeleportCameraAction", "ForceMusicAction", "StopMusicAction", "PlayMusicAction", "TimeAction",
    ];
    var names = documented.Concat(["SimMission.DialogAction", "SimMission.FocusInstrumentAction", "ThisActionDoesNotExist"]);

    var results = new Dictionary<uint, string>();
    var replies = new Dictionary<string, string>();
    void OnException(SimConnectExceptionInfo info)
    {
        lock (replies) if (results.TryGetValue(info.SendId, out var n)) replies[n] = info.Name;
    }
    void OnCompleted(string action, uint request)
    {
        lock (replies) replies[action] = "COMPLETED";
    }

    client.ExceptionReceived += OnException;
    client.ActionCompleted += OnCompleted;
    try
    {
        uint request = 1000;
        foreach (var name in names)
        {
            var packet = client.ExecuteAction(request++, name, new byte[ActionParams.StringSize]);
            lock (replies) results[packet] = name;
        }
        Thread.Sleep(3000);
        lock (replies)
            foreach (var name in names)
                Console.WriteLine($"  {name,-36} {replies.GetValueOrDefault(name, "no reply (accepted?)")}");
    }
    finally
    {
        client.ExceptionReceived -= OnException;
        client.ActionCompleted -= OnCompleted;
    }
}

static (string Command, Dictionary<string, string> Options, string Text) Parse(string line)
{
    var tokens = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
    if (tokens.Count == 0) return ("", [], "");
    var command = tokens[0].ToLowerInvariant();
    var options = new Dictionary<string, string>();
    var rest = new List<string>();
    for (var i = 1; i < tokens.Count; i++)
    {
        if (tokens[i].StartsWith("--") && i + 1 < tokens.Count)
            options[tokens[i][2..]] = tokens[++i];
        else
            rest.Add(tokens[i]);
    }
    return (command, options, string.Join(' ', rest));
}
