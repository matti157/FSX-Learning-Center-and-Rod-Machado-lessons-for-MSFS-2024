using System.Diagnostics;
using RodMachado.Abl;

namespace RodMachado.Lessons;

/// <summary>
/// Runs one FSX lesson script against the simulator: the ABL module code once per second of simulation
/// time (FSX ran the lesson scripts about once a second: see the "1 second/1 loop" pauses of SimQueue.abl),
/// the KAP140 emulation and Rod's sound queue ten times a second, and the asynchronous events
/// (OnStall on the stall warning, on_Crash when the simulator crashes the aircraft).
/// </summary>
public sealed class LessonRunner : IAblHost
{
    private readonly Interpreter _script;
    private readonly LessonContext _ctx;
    private readonly ShellObject _shell;
    private readonly WorldObject _world;
    private readonly Dictionary<string, double> _errorTimes = [];
    private double _lastFrameElapsed = double.NegativeInfinity, _lastSimClock;
    private double _keysArmedAt = double.NaN;
    // Switches read as Ctrl+[ / Ctrl+] only 30 s after the start and not around a simulator clock jump: MSFS sets the
    // lights while the flight goes live (Private 2 test: taxi light changed 26 s in, together with a -260 s clock jump).
    private const double KeysArmDelay = 30;
    private const double KeyLifetime = 30;   // a key the script has not used within 30 s is forgotten
    private double _lastClockJump = double.NegativeInfinity;
    private readonly double[] _keyTime = [double.NaN, double.NaN, double.NaN];
    private bool _stall, _crash, _started, _waitLogged;
    private double _lastLat = double.NaN, _lastLon, _lastIas, _lastSampleElapsed;
    private double _taxiLight, _pitotHeat;

    /// <param name="scriptFlies">False for a solo flight (<see cref="SoloFlight"/>): no script drives the autopilot, which
    /// is the pilot's alone (the app autopilot would otherwise switch off an autopilot the script never asked for).</param>
    public LessonRunner(string source, string fileName, IIncludeResolver includes, ILessonSim sim,
                        Func<string, double?> clipSeconds, Action<string> log, bool scriptFlies = true)
    {
        _scriptFlies = scriptFlies;
        _ctx = new LessonContext(sim, clipSeconds, log);
        LessonHints.Reset();
        _shell = new ShellObject(_ctx);
        _world = new WorldObject(_ctx);
        _script = new Interpreter(Parser.ParseModule(source, fileName, includes), this);
        Phases = LessonProgression.FromSource(source);
        _phaseOfState = _script.Constants
            .Where(c => c.Name.StartsWith("Case", StringComparison.OrdinalIgnoreCase))
            .SelectMany(c => Phases.Where(p => p.States.Contains(c.Name, StringComparer.OrdinalIgnoreCase)).Select(p => (Value: c.Value.AsString, p.Index)))
            .GroupBy(c => c.Value).ToDictionary(g => g.Key, g => g.First().Index);
        // every state the script goes through, also those it leaves within the same run (CaseTalk1 queues Rod's briefing
        // and waits in CaseWait at once: after the run nState is already CaseWait)
        _script.WatchedName = "nState";
        _script.Watch = v => { if (_phaseOfState.TryGetValue(v.AsString, out var phase)) _phase = phase; };
    }

    // ------------------------------------------------------------------ the pilot's throttle while Rod holds it

    private bool _pilotThrottleLocked;

    /// <summary>The pilot's throttle hardware is ignored (the script holds the throttle).</summary>
    public bool PilotThrottleLocked => _pilotThrottleLocked;

    /// <summary>
    /// While the script holds the throttle (throttle.abl: nThrottleHold = THROTTLE_LEVEL / THROTTLE_RPM, set by
    /// fnThrottle_Hold / HoldRPM, back to THROTTLE_MANUAL = 0 with fnThrottle_Manual) the pilot's throttle axes and keys
    /// are ignored, as the hold did in FSX (MSFS: a joystick lever beat the hold, the 737 MAX rolled; bridge test 22/11:
    /// the lever is blocked, Rod's THROTTLE1_SET still moves it). Free again when the lesson ends.
    /// </summary>
    private void UpdatePilotThrottleLock()
    {
        var held = !Finished && _started && _script.Read("nThrottleHold") is { } mode && mode.AsNumber != 0;
        if (held == _pilotThrottleLocked) return;
        _pilotThrottleLocked = held;
        _ctx.Sim.Command(LessonCommand.PilotThrottleLock, held ? 1 : 0);
        _ctx.Log(held ? "pilot's throttle locked: the script holds the throttle" : "pilot's throttle free again");
    }

    /// <summary>
    /// Test aid (<see cref="LessonTestJump"/>): the script goes on from <paramref name="jump"/>'s state. Rod's queue is
    /// emptied first (a queued fnSQ_ChangeState would move the lesson back), every tolerance check and delayed check is
    /// stopped, then the variables of the jump are set.
    /// </summary>
    private double _jumpedAt = double.NegativeInfinity;
    private const double JumpSettleSeconds = 10;  // the new position reaches the samples within a frame or two; the altimeter
                                                  // and the radios take longer (ATP 2 2/12: 4 s from FL280 to 8,000 ft)
    private double _jumpAltitude = double.NaN;
    private bool _jumpTunesNav1;

    public void JumpTo(LessonTestJump jump)
    {
        if (_script.Read(jump.State) is not { } state) throw new AblRuntimeException($"no state {jump.State} in the script");
        _script.CallEvent("fnSQ_ClearAll");
        _ctx.Sound.StopAll();
        foreach (var check in LessonTestJump.AllChecks)
            if (_script.Read(check) is not null) _script.Write(check, AblValue.Zero);
        if (_script.Read("nTFStart")?.Object is AblArray timers)
            for (var i = 0; i < timers.Dimensions[0]; i++) timers[[i]] = AblValue.Zero;
        // the warning timer of the tolerances starts again: a warning running before the jump would end the lesson at once
        // ("since you seem to be distracted", ATP 3 1/12: 337 knots before the jump, CaseMovinOn 11 s after it)
        if (_script.Read("nToleranceTimer") is not null) _script.Write("nToleranceTimer", AblValue.Zero);
        if (_script.Read("sWarningLast") is not null) _script.Write("sWarningLast", AblValue.Of(" "));
        foreach (var (name, value) in jump.Globals) WriteJumpGlobal(name, value);
        if (jump.AutopilotOff) _ctx.Autopilot.ScriptSetsMaster(false);
        _script.Write("nState", state);
        if (_phaseOfState.TryGetValue(state.AsString, out var phase)) _phase = phase;
        _jumpedAt = _ctx.SimElapsed;
        _jumpAltitude = jump.AltFeet;
        _jumpTunesNav1 = jump.Nav1Mhz is not null;
        _lastLat = double.NaN;
        _ctx.Log($"=== test jump: the script goes on from {jump.State}");
    }

    /// <summary>
    /// A variable of a test jump: a name, or an array element as "nPoint[1,0]" (indexes as numbers: the runway corners
    /// that an earlier state sets, Lat = 0 and Lon = 1 in stdkonstants.abl).
    /// </summary>
    private void WriteJumpGlobal(string name, double value)
    {
        var bracket = name.IndexOf('[');
        if (bracket < 0) { _script.Write(name, AblValue.Of(value)); return; }
        var index = name[(bracket + 1)..name.IndexOf(']')].Split(',')
            .Select(i => int.Parse(i.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        if (_script.Read(name[..bracket])?.Object is not AblArray array) throw new AblRuntimeException($"no array {name[..bracket]} in the script");
        array[index] = AblValue.Of(value);
    }

    /// <summary>Repairs the engines the lesson failed (lesson over, restarted, stopped, closed).</summary>
    public void RepairEngines() => _ctx.RepairEngines();

    /// <summary>Frees the pilot's throttle (lesson closed, restarted, stopped).</summary>
    public void ReleasePilotThrottle()
    {
        if (!_pilotThrottleLocked) return;
        _pilotThrottleLocked = false;
        _ctx.Sim.Command(LessonCommand.PilotThrottleLock, 0);
        _ctx.Log("pilot's throttle free again");
    }

    // ------------------------------------------------------------------ phases ("Progression" tab)

    /// <summary>The phases of the lesson, in the order of the script.</summary>
    public IReadOnlyList<ProgressionPhase> Phases { get; }

    private readonly Dictionary<string, int> _phaseOfState;
    private int _phase = -1;

    /// <summary>
    /// The phase the lesson is in (-1 before the first one). The shared states of STDCases.abl (CaseWait while Rod's queue
    /// runs, CaseMovinOn...) belong to no phase: the lesson is still in the last phase it was in.
    /// </summary>
    public int Phase => _phase;


    /// <summary>Seconds of simulation time between two runs of the lesson script.</summary>
    public double ScriptPeriod { get; init; } = 1.0;

    public Interpreter Script => _script;
    public LessonContext Context => _ctx;

    /// <summary>True once the script ended the lesson (fltThisFlight.End or bFinished).</summary>
    public bool Finished => _ctx.Ended || (_script.Read("bFinished")?.IsTrue ?? false);

    public string State => _script.Read("nState")?.AsString ?? "?";

    /// <summary>True once the flight is live and the lesson script has started.</summary>
    public bool Started => _started;

    /// <summary>The simulator clock has not moved for <see cref="PauseAfterSeconds"/> of real time.</summary>
    public bool Paused { get; private set; }
    private const double PauseAfterSeconds = 0.5;
    private double _pauseClock = double.NaN, _clockMovedAt, _lastRealTick = double.NaN, _activeReal;

    /// <summary>MSFS crashed the aircraft during the lesson.</summary>
    public bool Crashed { get; private set; }

    /// <summary>The simulator clock jumped back by more than 10 s (flight restarted): see LessonSession.</summary>
    public bool FlightReset { get; private set; }

    /// <summary>Call ten times a second with the real time (seconds, monotonic).</summary>
    public void Tick(double realNow)
    {
        var sim = _ctx.Sim;
        if (!_started)
        {
            // Wait until the flight is live (engine running or flying): during the MSFS briefing and loading
            // screens the aircraft is still, and the simulator then resets clock and lights when it starts.
            var engineRunning = sim.Profile.Jet ? sim.Read(LessonVar.N1Percent) >= 15 : sim.Read(LessonVar.EngineRpm) >= 300;
            if (!engineRunning && sim.Read(LessonVar.IndicatedAirspeedKnots) < 30)
            {
                if (!_waitLogged) { _waitLogged = true; _ctx.Log("waiting for the flight to start (engine running or flying)"); }
                return;
            }
            _ctx.Log("flight live: lesson starts");
            _started = true;
            _lastSimClock = sim.Read(LessonVar.SimTimeSeconds);
            if (_scriptFlies && !_ctx.Autopilot.Preset) _ctx.Autopilot.LoadFromSim();
            Guard("Init", () => _script.Start());
        }
        // Pause (full pause, active pause, ESC menu): the simulator clock stands still. Everything that runs on
        // real time (Rod's clip queue, the app autopilot controllers) stops too and resumes where it was: otherwise
        // the controllers would integrate a frozen error and move trim/ailerons during the pause, and the next clip
        // could start over one MSFS has paused. The script already stops (it runs on the lesson clock), as in FSX.
        var simClock = sim.Read(LessonVar.SimTimeSeconds);
        if (simClock != _pauseClock) { _pauseClock = simClock; _clockMovedAt = realNow; }
        var paused = realNow - _clockMovedAt > PauseAfterSeconds;
        if (paused != Paused)
        {
            Paused = paused;
            _ctx.Log(paused ? "simulator paused: lesson on hold" : "simulator running again: lesson resumes");
        }
        if (!double.IsNaN(_lastRealTick) && !paused) _activeReal += Math.Clamp(realNow - _lastRealTick, 0, 1);
        _lastRealTick = realNow;
        if (paused) return;

        _ctx.Sound.Tick(_activeReal);
        UpdatePilotThrottleLock();
        if (Finished) return;

        var stall = sim.Read(LessonVar.StallWarning) != 0;
        if (stall && !_stall) Guard("OnStall", () => { if (_script.CallEvent("OnStall")) _ctx.Log("EVENT OnStall"); });
        _stall = stall;
        var crash = sim.Read(LessonVar.Crashed) != 0;
        if (crash && !_crash)
        {
            Crashed = true;
            _lastClockJump = _ctx.SimElapsed;   // MSFS resets the aircraft (and its lights): no Ctrl+[ from the switches
            _ctx.Sound.StopAll();               // Rod falls silent at the crash (his crash words, if any, come after)
            Guard("on_Crash", () => { _ctx.Log("EVENT crash"); _script.CallEvent("on_Crash"); });
        }
        _crash = crash;
        if (!Crashed && AircraftWasReset(sim))
        {
            Crashed = true;
            _lastClockJump = _ctx.SimElapsed;
            _ctx.Sound.StopAll();
            Guard("on_Crash", () => { _ctx.Log("EVENT crash"); _script.CallEvent("on_Crash"); });
        }

        // Lesson clock: the simulator clock advances, but it can jump (the flight date and time are applied
        // after loading: -20 s; a crash or reset: +93 days). Steps outside 0..2 s are ignored.
        var clock = sim.Read(LessonVar.SimTimeSeconds);
        var step = clock - _lastSimClock;
        _lastSimClock = clock;
        if (step is >= 0 and <= 2) _ctx.SimElapsed += step;
        else
        {
            _ctx.Log($"simulator clock jump of {step:0.#} s ignored");
            _lastClockJump = _ctx.SimElapsed;
            // Only a jump BACK is a restart (ready-to-fly click: -260 s). A jump forward comes from a pause or the
            // menu (Instrument 2 test, 17/11: +47.7 s after a pause restarted the lesson in mid-flight).
            if (step < -10) FlightReset = true;
        }

        // FSX Ctrl+[ and Ctrl+] (user events 1 and 2): flipping the taxi light or the pitot heat switch
        if (double.IsNaN(_keysArmedAt) && _ctx.SimElapsed >= KeysArmDelay)
        {
            _keysArmedAt = _ctx.SimElapsed;
            _taxiLight = sim.Read(LessonVar.TaxiLight);
            _pitotHeat = sim.Read(LessonVar.PitotHeat);
        }
        else if (!double.IsNaN(_keysArmedAt) && _ctx.SimElapsed - _lastClockJump < 5)
        {
            _taxiLight = sim.Read(LessonVar.TaxiLight);   // the simulator is resetting the flight: new baseline
            _pitotHeat = sim.Read(LessonVar.PitotHeat);
        }
        else if (!double.IsNaN(_keysArmedAt))
        {
            var taxi = sim.Read(LessonVar.TaxiLight);
            if (taxi != _taxiLight) { _taxiLight = taxi; _ctx.Log("taxi light switch = Ctrl+["); UserEvent(1); }
            var pitot = sim.Read(LessonVar.PitotHeat);
            if (pitot != _pitotHeat) { _pitotHeat = pitot; _ctx.Log("pitot heat switch = Ctrl+]"); UserEvent(2); }
        }

        for (var key = 1; key <= 2; key++)
            if (!double.IsNaN(_keyTime[key]) && _ctx.SimElapsed - _keyTime[key] > KeyLifetime)
            {
                _keyTime[key] = double.NaN;
                if (_script.Read($"bUserKey{key}")?.IsTrue == true)
                {
                    _script.Write($"bUserKey{key}", AblValue.Zero);
                    _ctx.Log($"user key {key} not used by the lesson within {KeyLifetime:0} s: forgotten");
                }
            }

        // Test jump: the script waits until MSFS has put the aircraft at the jump. The first samples can still show it
        // where it was: on the runway (27/11 00:30, jump during the briefing) bWOW with no runway check is a crash for
        // stdhousekeeping.abl ("Since you've crashed, we are ending the flight"), and the old speed and altitude are
        // tolerance warnings. At least a second, then until it is off the ground (at most JumpSettleSeconds).
        // In the air the script also waits for the altimeter at the jump's altitude and, when the jump tunes NAV1, for its
        // signal: ATP 2 (2/12 23:32), the first frame after the jump to 8,000 ft before Paine read 14,113 ft on the
        // altimeter still unwinding and NAV1 being tuned (TO/FROM off, DME 0): "crossing the VOR more than 500 feet
        // above", the lesson ended.
        var sinceJump = _ctx.SimElapsed - _jumpedAt;
        var jumpSettling = sinceJump < JumpSettleSeconds && (sinceJump < 1 || sim.Read(LessonVar.OnGround) != 0
            || (_jumpAltitude > 0 && Math.Abs(sim.Read(LessonVar.IndicatedAltitudeFeet) - _jumpAltitude) > 300)
            || (_jumpTunesNav1 && sim.Read(LessonVar.Nav1HasNav) == 0));
        if (jumpSettling) _lastFrameElapsed = _ctx.SimElapsed;
        else if (_ctx.SimElapsed - _lastFrameElapsed >= ScriptPeriod)
        {
            _lastFrameElapsed = _ctx.SimElapsed;
            Guard("frame", _script.RunFrame);
        }
        if (_scriptFlies) _ctx.Autopilot.Update(_activeReal);
    }

    private readonly bool _scriptFlies;

    /// <summary>
    /// MSFS put the aircraft back somewhere without a crash event and without a clock jump (ATP 1, 22/11 02:42: at
    /// 215 kt off the end of the KSEA runway the 737 was reset to the start, 0 kt, flaps and trim at 0; the lesson went on
    /// and the reset of the lights was read as Ctrl+[). Signs: a position jump much larger than the speed allows, or
    /// the speed falling from flying/rolling fast to standstill within a second. Only after 20 s of lesson (the
    /// ready-to-fly reset and the instructor's own Restart move the aircraft at the start).
    /// </summary>
    private bool AircraftWasReset(ILessonSim sim)
    {
        var lat = sim.Read(LessonVar.Latitude);
        var lon = sim.Read(LessonVar.Longitude);
        var ias = sim.Read(LessonVar.IndicatedAirspeedKnots);
        var previousLat = _lastLat;
        var previousLon = _lastLon;
        var previousIas = _lastIas;
        var dt = _ctx.SimElapsed - _lastSampleElapsed;
        _lastLat = lat; _lastLon = lon; _lastIas = ias; _lastSampleElapsed = _ctx.SimElapsed;
        if (double.IsNaN(previousLat) || _ctx.SimElapsed < 20 || dt is <= 0 or > 1.5) return false;
        // the test jump moves the aircraft on purpose (26/11 00:32: read as a reset, the lesson ended as a crash)
        if (_ctx.SimElapsed - _jumpedAt < JumpSettleSeconds) return false;
        if (lat == 0 && lon == 0) return false;   // no data yet

        var metres = 111_195 * Math.Sqrt(Math.Pow(lat - previousLat, 2) +
                                         Math.Pow((lon - previousLon) * Math.Cos(lat * Math.PI / 180), 2));
        var possible = Math.Max(previousIas, ias) * 0.5144 * 2 * dt + 200;   // twice the airspeed, plus wind and noise
        var jumped = metres > possible;
        // standing still as well: an airspeed that drops to 0 while the aircraft moves on is a pitot problem, not a reset
        var stopped = previousIas > 60 && ias < 5 && metres < 10 * dt;
        if (!jumped && !stopped) return false;
        _ctx.Log(jumped
            ? $"=== MSFS moved the aircraft {metres:0} m in {dt:0.0} s (IAS {previousIas:0} -> {ias:0} kt): flight reset, treated as a crash"
            : $"=== airspeed {previousIas:0} -> {ias:0} kt in {dt:0.0} s: flight reset, treated as a crash");
        return true;
    }

    /// <summary>Ctrl+[ (1) or Ctrl+] (2) of FSX.</summary>
    public void UserEvent(int key)
    {
        _ctx.Log($"EVENT user key {key}");
        if (key is 1 or 2) _keyTime[key] = _ctx.SimElapsed;
        Guard("user event", () => _script.CallEvent(key == 1 ? "onUserEvent1" : "onUserEvent2"));
    }

    private void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception e) when (e is AblRuntimeException or AblException)
        {
            var now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            if (!_errorTimes.TryGetValue(e.Message, out var last) || now - last > 30)
            {
                _errorTimes[e.Message] = now;
                _ctx.Log($"SCRIPT ERROR ({what}, state {State}): {e.Message}");
            }
        }
    }

    // ------------------------------------------------------------------ IAblHost

    public bool TryCallBuiltin(string name, IReadOnlyList<AblValue> args, out AblValue result)
    {
        switch (name.ToLowerInvariant())
        {
            case "getshell": result = AblValue.OfObject(_shell); return true;
            case "getworld": result = AblValue.OfObject(_world); return true;
            case "round": result = AblValue.Of(Math.Round(args.Count > 0 ? args[0].AsNumber : 0, MidpointRounding.AwayFromZero)); return true;
            case "abs": result = AblValue.Of(Math.Abs(args.Count > 0 ? args[0].AsNumber : 0)); return true;
            case "print":
                Print(args.Count > 0 ? args[0].AsString : "");
                result = AblValue.Zero;
                return true;
            default:
                result = AblValue.Zero;
                return false;
        }
    }

    public void Print(string text) => _ctx.Log("abl: " + text.TrimEnd());
}

/// <summary>Durations of the FSX voice clips, read from the WAV headers (MS ADPCM or PCM).</summary>
public static class WavDurations
{
    public static Func<string, double?> FromFolder(string folder)
    {
        // local copy of the installer (no WAVs, only their lengths: the clips are in the Community package)
        var list = Path.Combine(folder, "durations.json");
        if (File.Exists(list))
        {
            var known = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(list)) ?? [];
            var lengths = new Dictionary<string, double>(known, StringComparer.OrdinalIgnoreCase);
            return clip => lengths.TryGetValue(clip, out var seconds) ? seconds : null;
        }
        var cache = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase);
        var files = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.wav").ToDictionary(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>();
        return clip =>
        {
            if (cache.TryGetValue(clip, out var d)) return d;
            d = files.TryGetValue(clip, out var path) ? Seconds(File.ReadAllBytes(path)) : null;
            cache[clip] = d;
            return d;
        };
    }

    public static double? Seconds(byte[] wav)
    {
        if (wav.Length < 12 || wav[0] != 'R' || wav[8] != 'W') return null;
        int avgBytes = 0, dataSize = -1;
        for (var p = 12; p + 8 <= wav.Length;)
        {
            var id = System.Text.Encoding.ASCII.GetString(wav, p, 4);
            var size = BitConverter.ToInt32(wav, p + 4);
            if (id == "fmt " && p + 16 <= wav.Length) avgBytes = BitConverter.ToInt32(wav, p + 16);
            if (id == "data") { dataSize = Math.Min(size, wav.Length - p - 8); break; }
            p += 8 + size + (size & 1);
        }
        return avgBytes > 0 && dataSize >= 0 ? dataSize / (double)avgBytes : null;
    }
}
