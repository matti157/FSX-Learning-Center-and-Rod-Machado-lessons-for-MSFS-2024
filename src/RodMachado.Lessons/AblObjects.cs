using RodMachado.Abl;

namespace RodMachado.Lessons;

/// <summary>
/// The FSX lesson object model (getWorld, acMe, AP, cpOffice, radios, engines, S...) over <see cref="ILessonSim"/>.
/// Units follow the FSX scripts: knots, feet, feet/minute, degrees (pitch nose-up and bank right positive),
/// nautical miles, MHz for VHF radios and kHz for the ADF, levers 0..1.
/// </summary>
public abstract class AblObjectBase(string kind, LessonContext context) : IAblObject
{
    protected LessonContext Ctx { get; } = context;
    protected ILessonSim Sim => Ctx.Sim;
    protected double R(LessonVar v) => Ctx.Sim.Read(v);

    /// <summary>Speed, altitude, bank and power, for Rod's corrections in the lesson log.</summary>
    protected string Snapshot()
    {
        var power = Ctx.Sim.Profile.Jet
            ? $"N1 {R(LessonVar.N1Percent):0.0}/{R(LessonVar.Engine2N1Percent):0.0} thr {R(LessonVar.Throttle):0.00}"
            : $"MP {R(LessonVar.ManifoldPressureInHg):0.0} RPM {R(LessonVar.EngineRpm):0} thr {R(LessonVar.Throttle):0.00}";
        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"IAS {R(LessonVar.IndicatedAirspeedKnots):0} ALT {R(LessonVar.IndicatedAltitudeFeet):0} VS {R(LessonVar.VerticalSpeedFpm):0} bank {R(LessonVar.BankDegrees):0} {power}");
    }

    public virtual AblValue Get(string member) => throw Unknown(member);
    public virtual void Set(string member, AblValue value) => throw new AblRuntimeException($"{kind}.{member} cannot be set");
    public virtual AblValue Call(string method, IReadOnlyList<AblValue> args) => args.Count == 0 ? Get(method) : throw Unknown(method);

    protected AblRuntimeException Unknown(string member) => new($"{kind}.{member} is not supported");
    protected static AblValue N(double n) => AblValue.Of(n);
    protected static AblValue B(bool b) => AblValue.Of(b);
    protected static string Key(string member) => member.ToLowerInvariant();
    public override string ToString() => kind;
}

/// <summary>Shared state of one running lesson: simulator, autopilot model, sound queue, log.</summary>
public sealed class LessonContext(ILessonSim sim, Func<string, double?> clipSeconds, Action<string> log)
{
    public ILessonSim Sim { get; } = sim;
    public Action<string> Log { get; } = log;
    public Func<string, double?> ClipSeconds { get; } = clipSeconds;
    public LessonAutopilot Autopilot { get; } = new(sim, log);
    public SoundQueue Sound { get; } = new(sim, clipSeconds, log);
    /// <summary>Seconds of simulation since the lesson started (see LessonRunner: clock jumps are ignored).</summary>
    public double SimElapsed { get; set; }
    public bool Ended { get; set; }
    public int DoneFlag { get; set; }
    /// <summary>Last course deviation read with the localizer received, per NAV radio (1, 2): see VorRadioObject.</summary>
    public (double Mhz, double Deviation)[] LastLocalizer { get; } = new (double, double)[3];

    /// <summary>
    /// FSX's magnetic variation at a position (from the user's FSX magdec.bgl), or null to use the simulator's.
    /// The scripts then see headings in FSX's magnetic frame (posHere.MagneticVariation, hence nYaw), and the
    /// autopilot converts the script's headings to MSFS: the lessons keep the true courses they had in FSX.
    /// </summary>
    public Func<double, double, double>? FsxMagneticVariation
    {
        get => _fsxMagVar;
        set
        {
            _fsxMagVar = value;
            Autopilot.ScriptVariation = value is null ? null : () => value(Sim.Read(LessonVar.Latitude), Sim.Read(LessonVar.Longitude));
        }
    }
    private Func<double, double, double>? _fsxMagVar;

    private readonly SortedSet<int> _failedEngines = [];

    /// <summary>Engines the lesson has failed (0-based): repaired at the end of the lesson, Restart and Stop.</summary>
    public IReadOnlyCollection<int> FailedEngines => _failedEngines;

    /// <summary>
    /// The script cut the mixture of <paramref name="engine"/> (0-based): MSFS fails the engine (decision of 20/11:
    /// the real failure where the aircraft has it, tested on the Baron G58 and the 737 MAX 8). Called every loop while
    /// the script keeps the engine off; the simulator toggles the failure only when its state differs.
    /// </summary>
    public void FailEngine(int engine)
    {
        if (_failedEngines.Add(engine))
            Log($"engine {engine + 1} failed (FSX mixture cut-off -> MSFS engine failure)");
        Sim.CommandEngine(LessonCommand.EngineFailure, engine, 1);
    }

    /// <summary>The script gives the engine its mixture back: the failure is repaired.</summary>
    public void RepairEngine(int engine)
    {
        if (!_failedEngines.Remove(engine)) return;
        Sim.CommandEngine(LessonCommand.EngineFailure, engine, 0);
        Log($"engine {engine + 1} repaired");
    }

    /// <summary>Every failure of the lesson repaired (end of the lesson, Restart, Stop).</summary>
    public void RepairEngines()
    {
        foreach (var engine in _failedEngines.ToList()) RepairEngine(engine);
    }

    /// <summary>The flight is gone (back to the MSFS menu): nothing to repair, nothing is sent.</summary>
    public void ForgetEngineFailures() => _failedEngines.Clear();

    private double _fightSince = double.NaN, _fightLastSeen = double.NaN, _fightWarned = double.NegativeInfinity, _heldBefore = double.NaN;

    /// <summary>
    /// The script holds the throttle (fnThrottle_Hold / HoldRPM write it every loop) and the lever is at
    /// <paramref name="lever"/>; <paramref name="wanted"/> is this loop's value, the lever is compared with the previous
    /// loop's (an RPM hold ramps the lever by up to 0.25 a loop). A physical throttle can beat the hold: on the 737 MAX
    /// the levers follow it whenever the A/T is off (ATP 1, 22/11: the lesson started with the joystick throttle at full
    /// and the 737 rolled while Rod was still talking), on other aircraft a joystick that keeps sending its axis.
    /// After 3 s of mismatch: a tip on screen (every 20 s at most) and, standing on the ground with the throttle wanted
    /// near idle, the parking brake. Nothing changes while the hold wins (the C172 lessons as before).
    /// </summary>
    public void ThrottleHeld(double wanted, double lever)
    {
        var now = SimElapsed;
        // the hold writes the throttle every loop (about 1 s): a longer gap means a new hold
        var held = now - _fightLastSeen <= 2.5 ? _heldBefore : double.NaN;
        _heldBefore = wanted;
        if (double.IsNaN(held) || Math.Abs(lever - held) <= 0.15)
        {
            _fightSince = double.NaN;
            _fightLastSeen = now;
            return;
        }
        if (double.IsNaN(_fightSince)) _fightSince = now;
        _fightLastSeen = now;
        if (now - _fightSince < 3 || now - _fightWarned < 20) return;
        _fightWarned = now;
        var standing = Sim.Read(LessonVar.OnGround) != 0 && Sim.Read(LessonVar.IndicatedAirspeedKnots) < 10;
        var idle = wanted <= 0.2;
        var hint = idle
            ? "In MSFS: your physical throttle overrides Rod, who is holding the throttle at idle: pull it to idle" + (standing ? " (parking brake set)." : ".")
            : $"In MSFS: your physical throttle overrides Rod, who is holding the throttle at {wanted * 100:0} %: move it there.";
        Log($"throttle held at {wanted:0.00} by the script, lever at {lever:0.00} (physical throttle)");
        Log($"HINT {hint}");
        Sim.ShowText(hint, LessonHints.HintLevel);
        if (idle && standing && Sim.Read(LessonVar.ParkingBrake) == 0) Sim.Command(LessonCommand.ParkingBrake, 1);
    }

    /// <summary>The magnetic variation the script sees (FSX's when known, else the simulator's).</summary>
    public double ScriptMagneticVariation() =>
        _fsxMagVar?.Invoke(Sim.Read(LessonVar.Latitude), Sim.Read(LessonVar.Longitude)) ?? Sim.Read(LessonVar.MagneticVariationDegrees);
}

public sealed class WorldObject(LessonContext c) : AblObjectBase("World", c)
{
    private readonly AircraftObject _aircraft = new(c);
    private readonly FlightObject _flight = new(c);

    public override AblValue Get(string member) => Key(member) switch
    {
        "currentflight" => AblValue.OfObject(_flight),
        _ => throw Unknown(member),
    };

    public override AblValue Call(string method, IReadOnlyList<AblValue> args) => Key(method) switch
    {
        "aircraftbyid" => AblValue.OfObject(_aircraft),
        _ => base.Call(method, args),
    };
}

public sealed class FlightObject(LessonContext c) : AblObjectBase("Flight", c)
{
    public override AblValue Get(string member) => Key(member) switch
    {
        "elapsedtime" => N(Ctx.SimElapsed),
        "flightanalysis" => AblValue.Zero,
        _ => throw Unknown(member),
    };

    public override AblValue Call(string method, IReadOnlyList<AblValue> args)
    {
        switch (Key(method))
        {
            case "end":
                Ctx.Ended = true;
                Ctx.DoneFlag = args.Count > 0 ? (int)args[0].AsNumber : 0;
                Ctx.Log($"LESSON END (flight.End {Ctx.DoneFlag})");
                Sim.LessonEnded(Ctx.DoneFlag);
                return AblValue.Zero;
            case "flightanalysis":
                return AblValue.Zero;
            default:
                return base.Call(method, args);
        }
    }
}

/// <summary>The game shell S: voice clips (with its own queue, as in FSX) and on-screen text.</summary>
public sealed class ShellObject(LessonContext c) : AblObjectBase("Shell", c)
{
    public override AblValue Get(string member) => Key(member) switch
    {
        "getremainingsoundtime" => N(Ctx.Sound.RemainingSeconds),
        "advancesoundqueue" => Call(member, []),
        _ => throw Unknown(member),
    };

    public override AblValue Call(string method, IReadOnlyList<AblValue> args)
    {
        switch (Key(method))
        {
            case "playsound":
                Ctx.Sound.Play(args.Count > 0 ? args[0].AsString : "");
                return AblValue.Zero;
            case "advancesoundqueue":
                Ctx.Sound.Advance();
                return AblValue.Zero;
            case "textmessage":
            {
                var text = args.Count > 0 ? args[0].AsString : "";
                var level = args.Count > 1 ? (int)args[1].AsNumber : 0;
                // Rod's corrections (level 1-2: "Increase speed to 300 knots") with the numbers they answer to
                Ctx.Log(level > 0 && text.Trim().Length > 0 ? $"TEXT[{level}] {text} | {Snapshot()}" : $"TEXT[{level}] {text}");
                Sim.ShowText(text.Trim(), level);
                if (LessonHints.ForText(text) is { } hint)
                {
                    Ctx.Log($"HINT {hint}");
                    Sim.ShowText(hint, LessonHints.HintLevel);
                }
                return AblValue.Zero;
            }
            case "getremainingsoundtime":
                return N(Ctx.Sound.RemainingSeconds);
            default:
                return base.Call(method, args);
        }
    }
}

public sealed partial class AircraftObject(LessonContext c) : AblObjectBase("Aircraft", c)
{
    private readonly AutopilotObject _ap = new(c);
    private readonly CockpitObject _cockpit = new(c);
    private readonly VorRadioObject _nav1 = new(c, 1), _nav2 = new(c, 2);
    private readonly AdfRadioObject _adf = new(c);
    private readonly ComRadioObject _com = new(c);
    private readonly TransponderObject _xpdr = new(c);
    private readonly List<EngineObject> _engines = [];

    public override AblValue Get(string member) => Key(member) switch
    {
        "onground" => B(R(LessonVar.OnGround) != 0),
        "absoluteaglaltitude" => N(R(LessonVar.AltitudeAglFeet)),
        "pressurealtitude" => N(R(LessonVar.IndicatedAltitudeFeet)),
        "indicatedairspeed" => N(R(LessonVar.IndicatedAirspeedKnots)),
        "verticalspeed" => N(R(LessonVar.VerticalSpeedFpm)),
        "pitch" => N(R(LessonVar.PitchDegrees)),
        "bank" => N(R(LessonVar.BankDegrees)),
        "heading" => N(R(LessonVar.HeadingTrueDegrees)),
        "track" => N(R(LessonVar.TrackTrueDegrees)),
        "position" => AblValue.OfObject(new PositionObject(Ctx, R(LessonVar.Latitude), R(LessonVar.Longitude), Ctx.ScriptMagneticVariation())),
        "numengines" => N(Sim.Profile.Engines),
        "autopilot" => AblValue.OfObject(_ap),
        "cockpit" => AblValue.OfObject(_cockpit),
        "transponder" => AblValue.OfObject(_xpdr),
        _ => throw Unknown(member),
    };

    public override AblValue Call(string method, IReadOnlyList<AblValue> args)
    {
        var index = args.Count > 0 ? (int)args[0].AsNumber : 0;
        switch (Key(method))
        {
            case "vorradio": return AblValue.OfObject(index == 2 ? _nav2 : _nav1);
            case "adfradio": return AblValue.OfObject(_adf);
            case "comradio": return AblValue.OfObject(_com);
            case "engine": return AblValue.OfObject(EngineAt(index));
            case "transponder": return AblValue.OfObject(_xpdr);   // acMe.Transponder(1) (Private 5)
            case "gaugedisplay":
            {
                var gauge = args.Count > 0 ? args[0].AsString : "";
                var mode = args.Count > 1 ? args[1].AsString : "";
                var on = mode.Equals("Hilight", StringComparison.OrdinalIgnoreCase);
                Ctx.Log($"HIGHLIGHT {gauge} {(on ? "on" : "off")}");
                Sim.Highlight(gauge, on);
                return AblValue.Zero;
            }
            default: return base.Call(method, args);
        }
    }
}

// (AircraftObject) acMe.Engine(n), 0-based: one object per engine of the profile (index clamped)
public sealed partial class AircraftObject
{
    private EngineObject EngineAt(int index)
    {
        index = Math.Clamp(index, 0, Math.Max(0, Sim.Profile.Engines - 1));
        while (_engines.Count <= index) _engines.Add(new EngineObject(Ctx, _engines.Count));
        return _engines[index];
    }
}

public sealed class PositionObject(LessonContext c, double lat, double lon, double magvar) : AblObjectBase("Position", c)
{
    public override AblValue Get(string member) => Key(member) switch
    {
        "latitude" => N(lat),
        "longitude" => N(lon),
        "magneticvariation" => N(magvar),
        _ => throw Unknown(member),
    };

    public override AblValue Call(string method, IReadOnlyList<AblValue> args)
    {
        switch (Key(method))
        {
            case "distanceto" when args.Count >= 2:
                return N(Geo.DistanceNm(lat, lon, args[0].AsNumber, args[1].AsNumber));
            case "bearingto" when args.Count >= 2:
                return N(Geo.BearingTrue(lat, lon, args[0].AsNumber, args[1].AsNumber));
            default:
                return base.Call(method, args);
        }
    }
}

public sealed class AutopilotObject(LessonContext c) : AblObjectBase("AutoPilot", c)
{
    private LessonAutopilot Ap => Ctx.Autopilot;

    public override AblValue Get(string member) => Key(member) switch
    {
        "master" => B(Ap.Master),
        "heading" => N(Ap.Heading),
        "headinghold" => B(Ap.HeadingHold),
        "altitude" => N(Ap.Altitude),
        "altitudehold" => B(Ap.AltitudeHold),
        "verticalspeed" => N(Ap.VerticalSpeed),
        "navhold" => B(Ap.NavHold),
        "approachhold" => B(Ap.ApproachHold),
        "glideslopehold" => B(Ap.GlideSlopeHold),
        "wingleveler" => B(Ap.WingLeveler),
        "attitudehold" => B(Ap.AttitudeHold),
        "airspeedhold" => B(Ap.AirspeedHold),
        "airspeed" => N(Ap.Airspeed),
        "flightdirectoron" => B(Ap.FlightDirector),
        "armautothrottle" => B(Ap.AutothrottleArmed),
        // FSX: 1 when the autobrake is set (checkride ATP: RTO for takeoff, a landing setting on final), 0 when OFF
        "autobrake" => B(Math.Round(R(LessonVar.AutobrakeSwitch)) != Sim.Profile.AutobrakeOffPosition),
        _ => throw Unknown(member),
    };

    public override void Set(string member, AblValue value)
    {
        var on = value.IsTrue;
        switch (Key(member))
        {
            case "master": Ap.ScriptSetsMaster(on); break;
            case "heading": Ap.Heading = value.AsNumber; break;
            case "headinghold": Ap.HeadingHold = on; break;
            case "altitude": Ap.Altitude = value.AsNumber; break;
            case "altitudehold": Ap.AltitudeHold = on; break;
            case "verticalspeed": Ap.VerticalSpeed = value.AsNumber; break;
            case "navhold": Ap.NavHold = on; break;
            case "approachhold": Ap.ApproachHold = on; break;
            case "glideslopehold": Ap.GlideSlopeHold = on; break;
            case "wingleveler": Ap.WingLeveler = on; break;
            case "attitudehold": Ap.AttitudeHold = on; if (on) Ctx.Log("AP: attitude hold requested (not on the KAP140, ignored)"); break;
            case "airspeedhold":
                Ap.AirspeedHold = on;
                if (on && Sim.Profile.Autopilot == AutopilotKind.Kap140) Ctx.Log("AP: airspeed hold requested (not on the KAP140, ignored)");
                break;
            case "airspeed": Ap.Airspeed = value.AsNumber; break;
            case "flightdirectoron": Ap.FlightDirector = on; break;
            case "armautothrottle": Ap.AutothrottleArmed = on; break;
            default: base.Set(member, value); return;
        }
    }
}

public sealed class CockpitObject(LessonContext c) : AblObjectBase("Cockpit", c)
{
    private readonly List<EngineControllerObject> _controllers = [];

    /// <summary>
    /// FSX script trim value -> MSFS C172 ELEVATOR TRIM PCT. The scripts were written for the FSX C172: hands-off
    /// cruise around 0.30 (Student 1), takeoff 0.25 (Student 5), climb 0.65 (Private 5). The MSFS 2024 C172 cruises
    /// at about 0.06-0.08 (Student 1 and Private 5 logs, 100-105 kt), so FSX values are 4 times too nose-up: Private 5
    /// set 0.65 right after takeoff and the aircraft pitched to 30 degrees and stalled (18/11). Reads are scaled back,
    /// so scripts that read, adjust and write the trim (Student 1, Student 3) keep working in FSX units.
    /// </summary>
    public const double FsxTrimToMsfs = 0.25;   // the C172 value; other aircraft: AircraftProfile.FsxTrimToMsfs
    private double TrimScale => Sim.Profile.FsxTrimToMsfs;

    public override AblValue Get(string member) => Key(member) switch
    {
        "flapshandlepos" => N(R(LessonVar.FlapsHandleIndex)),
        "elevatortrim" => N(R(LessonVar.ElevatorTrim) / TrimScale),
        "parkingbrakeon" => B(R(LessonVar.ParkingBrake) != 0),
        "landinggearhandlepos" => N(R(LessonVar.GearHandle)),
        "landinglightson" => B(R(LessonVar.LandingLights) != 0),
        "marker" => N(R(LessonVar.MarkerBeacon)),
        _ => throw Unknown(member),
    };

    public override void Set(string member, AblValue value)
    {
        switch (Key(member))
        {
            case "elevatortrim":
                Sim.Command(LessonCommand.ElevatorTrim, value.AsNumber * TrimScale);
                Ctx.Log($"SET trim {value.AsNumber:0.###} (FSX) = {value.AsNumber * TrimScale:0.###} (MSFS)");
                break;
            default: base.Set(member, value); break;
        }
    }

    public override AblValue Call(string method, IReadOnlyList<AblValue> args)
    {
        if (Key(method) != "enginecontroller") return base.Call(method, args);
        // cpOffice.EngineController(n), 0-based (Throttle.abl loops over nEngineCount)
        var index = Math.Clamp(args.Count > 0 ? (int)args[0].AsNumber : 0, 0, Math.Max(0, Sim.Profile.Engines - 1));
        while (_controllers.Count <= index) _controllers.Add(new EngineControllerObject(Ctx, _controllers.Count));
        return AblValue.OfObject(_controllers[index]);
    }
}

public sealed class EngineControllerObject(LessonContext c, int engine = 0) : AblObjectBase(engine == 0 ? "EngineController" : $"EngineController({engine})", c)
{
    private static readonly Dictionary<string, (LessonVar Var, LessonCommand Cmd)> Levers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["throttle"] = (LessonVar.Throttle, LessonCommand.Throttle),
        ["mixture"] = (LessonVar.Mixture, LessonCommand.Mixture),
        ["prop"] = (LessonVar.Propeller, LessonCommand.Propeller),
        ["cowlflaps"] = (LessonVar.CowlFlaps, LessonCommand.CowlFlaps),
    };

    public override AblValue Get(string member) =>
        Levers.TryGetValue(member, out var l) ? N(Sim.ReadEngine(l.Var, engine)) : throw Unknown(member);

    public override void Set(string member, AblValue value)
    {
        if (!Levers.TryGetValue(member, out var l)) { base.Set(member, value); return; }
        var v = Math.Clamp(value.AsNumber, 0, 1);
        // a jet has no mixture, propeller or cowl flap lever: the FSX scripts still write them every frame (fnThrottle_SetEngines)
        if (Sim.Profile.Jet && l.Var is LessonVar.Mixture or LessonVar.Propeller or LessonVar.CowlFlaps) return;
        // FSX "fails" the engines with the mixture at cut-off (throttle.abl fnThrottle_Shutdown: Commercial 3 and the
        // Commercial checkride): in MSFS the engine really fails and the mixture lever stays where it is
        if (l.Var == LessonVar.Mixture)
        {
            if (v <= 0.05) { Ctx.FailEngine(engine); return; }
            Ctx.RepairEngine(engine);
        }
        // jets: the lever is read through a gain (AircraftProfile.ThrottleLeverGain) and N1 follows it only loosely: 2 % of travel
        var lever = Sim.ReadEngine(l.Var, engine);
        if (Math.Abs(lever - v) > (Sim.Profile.Jet && l.Var == LessonVar.Throttle ? 0.02 : 0.004)) Sim.CommandEngine(l.Cmd, engine, v);
        if (engine == 0 && l.Var == LessonVar.Throttle) Ctx.ThrottleHeld(v, lever);
    }
}

public sealed class EngineObject(LessonContext c, int engine = 0) : AblObjectBase(engine == 0 ? "Engine" : $"Engine({engine})", c)
{
    public override AblValue Get(string member) => Key(member) switch
    {
        "rpm" => N(Sim.ReadEngine(LessonVar.EngineRpm, engine)),
        "manifoldpressure" => N(Sim.ReadEngine(LessonVar.ManifoldPressureInHg, engine)),
        "n1" => N(Sim.ReadEngine(LessonVar.N1Percent, engine)),
        _ => throw Unknown(member),
    };
}

public sealed class VorRadioObject(LessonContext c, int index) : AblObjectBase($"VORRadio({index})", c)
{
    private LessonVar V(LessonVar one, LessonVar two) => index == 2 ? two : one;

    public override AblValue Get(string member) => Key(member) switch
    {
        "frequency" => N(R(V(LessonVar.Nav1Frequency, LessonVar.Nav2Frequency))),
        "obs" => N(R(V(LessonVar.Nav1Obs, LessonVar.Nav2Obs))),
        "dmedistance" => N(ShortRange() is { } far ? far.DistanceNm : R(V(LessonVar.Nav1Dme, LessonVar.Nav2Dme))),
        "tofrom" => N(R(V(LessonVar.Nav1ToFrom, LessonVar.Nav2ToFrom))),
        "coursedeviation" => N(ShortRange() is { } off ? off.CourseDeviation : LocalizerDeviation()),
        "gsdeviation" => N(R(V(LessonVar.Nav1GlideSlopeError, LessonVar.Nav2GlideSlopeError))),
        "standbyfrequency" when index != 2 => N(R(LessonVar.Nav1StandbyFrequency)),
        _ => throw Unknown(member),
    };

    /// <summary>
    /// The course deviation; on a localizer frequency without signal, the last one received. MSFS loses the localizer
    /// outside its sector (ATP 3, 3/12 01:02: turning to 085 for the Boeing Field ILS, 21 DME, signal lost for 45 s) and
    /// then reads 0, "centred": CaseTurn2_4 ("abs(nLocalizer) < 3.6", the CDI moving) asked to intercept at 11 degrees,
    /// "You're too far right" for 40 s, lesson ended. VORs keep MSFS's value.
    /// </summary>
    private double LocalizerDeviation()
    {
        var mhz = R(V(LessonVar.Nav1Frequency, LessonVar.Nav2Frequency));
        var deviation = R(V(LessonVar.Nav1RadialError, LessonVar.Nav2RadialError));
        if (!IsLocalizer(mhz)) return deviation;
        ref var last = ref Ctx.LastLocalizer[index == 2 ? 2 : 1];
        if (R(V(LessonVar.Nav1HasNav, LessonVar.Nav2HasNav)) != 0)
        {
            last = (mhz, deviation);
            return deviation;
        }
        return Math.Abs(last.Mhz - mhz) < 0.01 ? last.Deviation : deviation;
    }

    /// <summary>ILS localizers: 108.10-111.95 MHz with an odd tenth (108.10, 108.15, 108.30...).</summary>
    public static bool IsLocalizer(double mhz) => mhz is >= 108 and < 112 && (int)Math.Floor(mhz * 10 + 0.001) % 2 == 1;

    /// <summary>
    /// The radio tuned to a VOR that MSFS receives much closer than FSX did (<see cref="ShortRangeVors"/>), not received yet but
    /// within its FSX range: distance and course deviation from the FSX position of the VOR, as FSX showed them.
    /// </summary>
    private (double DistanceNm, double CourseDeviation)? ShortRange()
    {
        if (R(V(LessonVar.Nav1HasNav, LessonVar.Nav2HasNav)) != 0) return null;
        if (ShortRangeVors.At(R(V(LessonVar.Nav1Frequency, LessonVar.Nav2Frequency))) is not { } vor) return null;
        var (lat, lon) = (R(LessonVar.Latitude), R(LessonVar.Longitude));
        var distance = Geo.DistanceNm(lat, lon, vor.Lat, vor.Lon);
        if (distance > vor.FsxRangeNm) return null;
        // MSFS NAV RADIAL ERROR: magnetic bearing to the station minus the OBS (ATP 2, 28/11: 8.7 at 38.7 DME)
        var deviation = Geo.BearingTrue(lat, lon, vor.Lat, vor.Lon) - vor.FsxDeclination - R(V(LessonVar.Nav1Obs, LessonVar.Nav2Obs));
        deviation = ((deviation % 360) + 540) % 360 - 180;
        return (distance, deviation);
    }

    public override void Set(string member, AblValue value)
    {
        switch (Key(member))
        {
            case "frequency":
                Sim.Command(index == 2 ? LessonCommand.Nav2Frequency : LessonCommand.Nav1Frequency, value.AsNumber);
                Ctx.Log($"SET NAV{index} {value.AsNumber:0.00}");
                break;
            case "standbyfrequency" when index != 2:   // ATP 2-3 (only NAV1 in the scripts)
                Sim.Command(LessonCommand.Nav1StandbyFrequency, value.AsNumber);
                Ctx.Log($"SET NAV1 standby {value.AsNumber:0.00}");
                break;
            case "obs":
                Sim.Command(index == 2 ? LessonCommand.Nav2Obs : LessonCommand.Nav1Obs, value.AsNumber);
                Ctx.Log($"SET OBS{index} {value.AsNumber:0}");
                break;
            default: base.Set(member, value); break;
        }
    }
}

public sealed class AdfRadioObject(LessonContext c) : AblObjectBase("ADFRadio", c)
{
    public override AblValue Get(string member) => Key(member) switch
    {
        "frequency" => N(R(LessonVar.AdfFrequency)),
        "bearing" => N(R(LessonVar.AdfBearing)),
        _ => throw Unknown(member),
    };

    public override void Set(string member, AblValue value)
    {
        if (Key(member) != "frequency") { base.Set(member, value); return; }
        Sim.Command(LessonCommand.AdfFrequency, value.AsNumber);
        Ctx.Log($"SET ADF {value.AsNumber:0.#}");
    }
}

public sealed class ComRadioObject(LessonContext c) : AblObjectBase("COMRadio", c)
{
    public override AblValue Get(string member) =>
        Key(member) == "frequency" ? N(R(LessonVar.Com1Frequency)) : throw Unknown(member);

    public override void Set(string member, AblValue value)
    {
        if (Key(member) != "frequency") { base.Set(member, value); return; }
        Sim.Command(LessonCommand.Com1Frequency, value.AsNumber);
        Ctx.Log($"SET COM1 {value.AsNumber:0.000}");
    }
}

public sealed class TransponderObject(LessonContext c) : AblObjectBase("Transponder", c)
{
    public override AblValue Get(string member) =>
        Key(member) == "transpondercode" ? N(R(LessonVar.TransponderCode)) : throw Unknown(member);

    public override void Set(string member, AblValue value)
    {
        if (Key(member) != "transpondercode") { base.Set(member, value); return; }
        Sim.Command(LessonCommand.TransponderCode, value.AsNumber);
        Ctx.Log($"SET XPDR {value.AsNumber:0000}");
    }
}

/// <summary>
/// VORs that MSFS 2024 receives much closer than FSX (fsx-navaids.json: range, position, declination).
/// ATP 2 (28/11 01:03): Paine (PAE 110.6) came in at 38.7 DME in the 737, FSX gave it 60 nm, and the descent from 60 DME
/// ("at 54 DME you should be at 26,000", "track the 255 inbound course") read a DME of 0 and a course of 0, then 9 degrees
/// off at once and the timeout.
/// </summary>
public static class ShortRangeVors
{
    public sealed record Vor(string Ident, double Frequency, double Lat, double Lon, double FsxDeclination, double FsxRangeNm);

    public static readonly IReadOnlyList<Vor> All =
    [
        new("PAE", 110.60, 47.9198332875967, -122.27783337235451, 20, 60),
        // Spokane (NAV2 in ATP 2): the descent starts at 129.5 DME from it; MSFS lost it between 125 and 129.5 (29/11)
        new("GEG", 115.50, 47.56494451314211, -117.62688875198364, 21, 195),
    ];

    public static Vor? At(double frequency) => All.FirstOrDefault(v => Math.Abs(v.Frequency - frequency) < 0.005);
}

public static class Geo
{
    private const double EarthRadiusNm = 3440.065;

    public static double DistanceNm(double lat1, double lon1, double lat2, double lon2)
    {
        double ToRad(double d) => d * Math.PI / 180;
        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * EarthRadiusNm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    public static double BearingTrue(double lat1, double lon1, double lat2, double lon2)
    {
        double ToRad(double d) => d * Math.PI / 180;
        var y = Math.Sin(ToRad(lon2 - lon1)) * Math.Cos(ToRad(lat2));
        var x = Math.Cos(ToRad(lat1)) * Math.Sin(ToRad(lat2)) - Math.Sin(ToRad(lat1)) * Math.Cos(ToRad(lat2)) * Math.Cos(ToRad(lon2 - lon1));
        return (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
    }
}
