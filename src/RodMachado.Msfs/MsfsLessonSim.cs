using System.Runtime.InteropServices;
using System.Text;
using RodMachado.Lessons;
using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// <see cref="ILessonSim"/> over SimConnect: one data definition streamed every simulation frame for
/// every value the FSX scripts read, K: events for radios, levers and autopilot, the KAP140 NAV/APR
/// buttons as input events, Rod's voice and instrument highlights through the mission bridge.
/// </summary>
public sealed class MsfsLessonSim : ILessonSim, IDisposable
{
    private const uint Definition = 50;
    private const uint Request = 50;
    private const uint InputEnumRequest = 51;
    private const uint InputReadRequest = 52;
    private const uint IdentDefinition = 53, IdentRequest = 53, TitleDefinition = 54, TitleRequest = 54;
    private const uint FirstEvent = 500;

    private static readonly (LessonVar Var, string Name, string Unit, Func<double, double> Convert)[] Vars =
    [
        (LessonVar.SimTimeSeconds, "ABSOLUTE TIME", "seconds", v => v),
        (LessonVar.IndicatedAirspeedKnots, "AIRSPEED INDICATED", "knots", v => v),
        (LessonVar.IndicatedAltitudeFeet, "INDICATED ALTITUDE", "feet", v => v),
        (LessonVar.AltitudeAglFeet, "PLANE ALT ABOVE GROUND", "feet", v => v),
        (LessonVar.VerticalSpeedFpm, "VERTICAL SPEED", "feet per minute", v => v),
        (LessonVar.PitchDegrees, "PLANE PITCH DEGREES", "degrees", v => -v),   // MSFS: nose down positive
        (LessonVar.BankDegrees, "PLANE BANK DEGREES", "degrees", v => -v),     // MSFS: left bank positive
        (LessonVar.HeadingTrueDegrees, "PLANE HEADING DEGREES TRUE", "degrees", v => v),
        (LessonVar.TrackTrueDegrees, "GPS GROUND TRUE TRACK", "degrees", v => v),
        (LessonVar.MagneticVariationDegrees, "MAGVAR", "degrees", v => v > 180 ? v - 360 : v),
        (LessonVar.Latitude, "PLANE LATITUDE", "degrees", v => v),
        (LessonVar.Longitude, "PLANE LONGITUDE", "degrees", v => v),
        (LessonVar.OnGround, "SIM ON GROUND", "bool", v => v),
        (LessonVar.StallWarning, "STALL WARNING", "bool", v => v),
        (LessonVar.Crashed, "CRASH SEQUENCE", "number", v => v),
        (LessonVar.EngineRpm, "GENERAL ENG RPM:1", "rpm", v => v),
        (LessonVar.ManifoldPressureInHg, "RECIP ENG MANIFOLD PRESSURE:1", "inHg", v => v),
        (LessonVar.N1Percent, "TURB ENG N1:1", "percent", v => v),
        (LessonVar.Throttle, "GENERAL ENG THROTTLE LEVER POSITION:1", "percent", v => v / 100),
        (LessonVar.Mixture, "GENERAL ENG MIXTURE LEVER POSITION:1", "percent", v => v / 100),
        (LessonVar.Propeller, "GENERAL ENG PROPELLER LEVER POSITION:1", "percent", v => v / 100),
        (LessonVar.CowlFlaps, "RECIP ENG COWL FLAP POSITION:1", "percent", v => v / 100),
        (LessonVar.FlapsHandleIndex, "FLAPS HANDLE INDEX", "number", v => v),
        (LessonVar.ElevatorTrim, "ELEVATOR TRIM PCT", "percent over 100", v => v),
        (LessonVar.ElevatorPosition, "ELEVATOR POSITION", "position", v => v),
        (LessonVar.TotalWeightLb, "TOTAL WEIGHT", "pounds", v => v),
        (LessonVar.CameraState, "CAMERA STATE", "number", v => v),
        (LessonVar.ReadyToFlyClicks, "L:RML_READY", "number", v => v),
        (LessonVar.ElevatorTrimDegrees, "ELEVATOR TRIM POSITION", "degrees", v => v),
        (LessonVar.CgPercent, "CG PERCENT", "percent over 100", v => v),
        (LessonVar.AngleOfAttackDegrees, "INCIDENCE ALPHA", "degrees", v => v),
        (LessonVar.SpoilersHandle, "SPOILERS HANDLE POSITION", "percent", v => v / 100),
        (LessonVar.FlapsLeftPercent, "TRAILING EDGE FLAPS LEFT PERCENT", "percent", v => v),
        (LessonVar.ParkingBrake, "BRAKE PARKING POSITION", "bool", v => v),
        (LessonVar.GearHandle, "GEAR HANDLE POSITION", "bool", v => v),
        (LessonVar.LandingLights, "LIGHT LANDING", "bool", v => v),
        (LessonVar.MarkerBeacon, "MARKER BEACON STATE", "number", v => v),
        (LessonVar.Nav1Frequency, "NAV ACTIVE FREQUENCY:1", "MHz", v => v),
        (LessonVar.Nav1Obs, "NAV OBS:1", "degrees", Obs),
        (LessonVar.Nav1Dme, "NAV DME:1", "nautical miles", v => v),
        (LessonVar.Nav1ToFrom, "NAV TOFROM:1", "enum", v => v),
        (LessonVar.Nav1RadialError, "NAV RADIAL ERROR:1", "degrees", v => v),
        (LessonVar.Nav1GlideSlopeError, "NAV GLIDE SLOPE ERROR:1", "degrees", v => v),
        (LessonVar.Nav1Cdi, "NAV CDI:1", "number", v => v),
        (LessonVar.Nav1HasLocalizer, "NAV HAS LOCALIZER:1", "bool", v => v),
        (LessonVar.Nav1HasNav, "NAV HAS NAV:1", "bool", v => v),
        (LessonVar.Nav1HasGlideSlope, "NAV HAS GLIDE SLOPE:1", "bool", v => v),
        (LessonVar.Nav1LocalizerCourse, "NAV LOCALIZER:1", "degrees", v => v),
        (LessonVar.Nav2Frequency, "NAV ACTIVE FREQUENCY:2", "MHz", v => v),
        (LessonVar.Nav2Obs, "NAV OBS:2", "degrees", Obs),
        (LessonVar.Nav2Dme, "NAV DME:2", "nautical miles", v => v),
        (LessonVar.Nav2ToFrom, "NAV TOFROM:2", "enum", v => v),
        (LessonVar.Nav2RadialError, "NAV RADIAL ERROR:2", "degrees", v => v),
        (LessonVar.Nav2GlideSlopeError, "NAV GLIDE SLOPE ERROR:2", "degrees", v => v),
        (LessonVar.AdfFrequency, "ADF ACTIVE FREQUENCY:1", "kHz", v => Math.Round(v * 10) / 10), // "ADF1.Frequency <> 362.0"
        (LessonVar.AdfBearing, "ADF RADIAL:1", "degrees", v => v),
        (LessonVar.Com1Frequency, "COM ACTIVE FREQUENCY:1", "MHz", v => v),
        (LessonVar.TransponderCode, "TRANSPONDER CODE:1", "number", Squawk),
        (LessonVar.ApMaster, "AUTOPILOT MASTER", "bool", v => v),
        (LessonVar.ApHeadingLock, "AUTOPILOT HEADING LOCK", "bool", v => v),
        (LessonVar.ApHeadingBug, "AUTOPILOT HEADING LOCK DIR", "degrees", v => v),
        (LessonVar.ApAltitudeLock, "AUTOPILOT ALTITUDE LOCK", "bool", v => v),
        (LessonVar.ApAltitudeTarget, "AUTOPILOT ALTITUDE LOCK VAR", "feet", v => v),
        (LessonVar.ApVerticalSpeedHold, "AUTOPILOT VERTICAL HOLD", "bool", v => v),
        (LessonVar.ApVerticalSpeedTarget, "AUTOPILOT VERTICAL HOLD VAR", "feet/minute", v => v),
        (LessonVar.ApNav1Lock, "AUTOPILOT NAV1 LOCK", "bool", v => v),
        (LessonVar.ApApproachHold, "AUTOPILOT APPROACH HOLD", "bool", v => v),
        (LessonVar.ApGlideSlopeHold, "AUTOPILOT GLIDESLOPE HOLD", "bool", v => v),
        (LessonVar.ApWingLeveler, "AUTOPILOT WING LEVELER", "bool", v => v),
        (LessonVar.GpsDrivesNav1, "GPS DRIVES NAV1", "bool", v => v),
        (LessonVar.TaxiLight, "LIGHT TAXI", "bool", v => v),
        (LessonVar.PitotHeat, "PITOT HEAT", "bool", v => v),
        (LessonVar.Gns530CdiGps, "L:AS530_CDI_Source_1", "Bool", v => v),
        (LessonVar.Gns430CdiGps, "L:AS430_CDI_Source_1", "Bool", v => v),
        (LessonVar.Nav1HasDme, "NAV HAS DME:1", "bool", v => v),
        (LessonVar.Nav2HasDme, "NAV HAS DME:2", "bool", v => v),
        (LessonVar.Nav2HasNav, "NAV HAS NAV:2", "bool", v => v),
        // Baron G58 / 737 MAX (0 on the C172)
        (LessonVar.Engine2Rpm, "GENERAL ENG RPM:2", "rpm", v => v),
        (LessonVar.Engine2ManifoldPressureInHg, "RECIP ENG MANIFOLD PRESSURE:2", "inHg", v => v),
        (LessonVar.Engine2N1Percent, "TURB ENG N1:2", "percent", v => v),
        (LessonVar.Throttle2, "GENERAL ENG THROTTLE LEVER POSITION:2", "percent", v => v / 100),
        (LessonVar.Mixture2, "GENERAL ENG MIXTURE LEVER POSITION:2", "percent", v => v / 100),
        (LessonVar.Propeller2, "GENERAL ENG PROPELLER LEVER POSITION:2", "percent", v => v / 100),
        (LessonVar.CowlFlaps2, "RECIP ENG COWL FLAP POSITION:2", "percent", v => v / 100),
        (LessonVar.Nav1StandbyFrequency, "NAV STANDBY FREQUENCY:1", "MHz", v => v),
        (LessonVar.EngineFailed, "ENG FAILED:1", "bool", v => v),
        (LessonVar.Engine2Failed, "ENG FAILED:2", "bool", v => v),
        (LessonVar.WindKnots, "AMBIENT WIND VELOCITY", "knots", v => v),
        (LessonVar.WindDirectionTrue, "AMBIENT WIND DIRECTION", "degrees", v => v),
        (LessonVar.AutobrakeSwitch, "AUTO BRAKE SWITCH CB", "number", v => v),
        (LessonVar.ApFlightDirector, "AUTOPILOT FLIGHT DIRECTOR ACTIVE", "bool", v => v),
        (LessonVar.ApAutothrottleArmed, "AUTOPILOT THROTTLE ARM", "bool", v => v),
        (LessonVar.ApAirspeedHold, "AUTOPILOT AIRSPEED HOLD", "bool", v => v),
        (LessonVar.ApAirspeedTarget, "AUTOPILOT AIRSPEED HOLD VAR", "knots", v => v),
        // logbook (step 6): the simulator's UTC date and time, clouds and visibility
        (LessonVar.ZuluSeconds, "ZULU TIME", "seconds", v => v),
        (LessonVar.ZuluDayOfYear, "ZULU DAY OF YEAR", "number", v => v),
        (LessonVar.ZuluYear, "ZULU YEAR", "number", v => v),
        (LessonVar.InCloud, "AMBIENT IN CLOUD", "bool", v => v),
        (LessonVar.VisibilityMeters, "AMBIENT VISIBILITY", "meters", v => v),
    ];

    /// <summary>The aircraft of the lesson being flown (set by the instructor from the lesson catalog).</summary>
    public AircraftProfile Profile { get; set; } = AircraftProfile.C172Classic;

    public double ReadEngine(LessonVar variable, int engine) => Read(engine <= 0 ? variable : EngineVars.Second(variable));

    /// <summary>Levers of engine 1 or 2 (0-based): THROTTLEn_SET, MIXTUREn_SET, PROP_PITCHn_SET, COWLFLAPn_SET.</summary>
    public void CommandEngine(LessonCommand command, int engine, double value)
    {
        if (engine <= 0) { Command(command, value); return; }
        if (engine >= Profile.Engines) return;
        var n = engine + 1;
        switch (command)
        {
            case LessonCommand.Throttle: Send($"THROTTLE{n}_SET", Axis(value)); break;
            case LessonCommand.Mixture: Send($"MIXTURE{n}_SET", Axis(value)); break;
            case LessonCommand.Propeller: Send($"PROP_PITCH{n}_SET", Axis(value)); break;
            case LessonCommand.CowlFlaps: Send($"COWLFLAP{n}_SET", Axis(value)); break;
            case LessonCommand.EngineFailure: SetEngineFailure(engine, value != 0); break;
            default: Command(command, value); break;
        }
    }

    private readonly long[] _failureToggled = new long[2];

    /// <summary>
    /// TOGGLE_ENGINEn_FAILURE (compat aircraft 21/11: fails and repairs engine 1 and 2 on the Baron G58 and the 737 MAX 8,
    /// ENG FAILED follows). A toggle: sent only when ENG FAILED differs, and not again for 3 s while the SimVar catches up.
    /// </summary>
    private void SetEngineFailure(int engine, bool failed)
    {
        if (engine < 0 || engine >= Math.Min(2, Profile.Engines)) return;
        if ((ReadEngine(LessonVar.EngineFailed, engine) != 0) == failed) return;
        var now = Environment.TickCount64;
        if (now - _failureToggled[engine] < 3000) return;
        _failureToggled[engine] = now;
        Send($"TOGGLE_ENGINE{engine + 1}_FAILURE", 0);
        _log($"MSFS: engine {engine + 1} {(failed ? "failed" : "repaired")} (TOGGLE_ENGINE{engine + 1}_FAILURE)");
    }

    private readonly SimConnectClient _client;
    private readonly MsfsSimulator _sim;
    private readonly Action<string> _log;
    private readonly double[] _values = new double[Enum.GetValues<LessonVar>().Length];
    private readonly Dictionary<string, uint> _events = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ulong> _inputs = new(StringComparer.OrdinalIgnoreCase);
    private uint _nextEvent = FirstEvent;
    private volatile bool _hasData;

    // 737 MAX 8 (compat watch 21/11): no SimVar tells the state of the autothrottle; its ARM switch is the input event
    // FCC_AUTOTHROTTLE (0/1, readable with SimConnect_GetInputEvent and settable). SPD is the momentary button FCC_SPEED.
    private volatile bool _atKnown, _atArmed, _speedLatched, _boeingLogged, _atMissingLogged, _atAskedLogged;
    private int _atAttempts;
    private Timer? _inputTimer;
    private bool BoeingInputs => Profile.Autopilot == AutopilotKind.Boeing737Mcp;

    public MsfsLessonSim(SimConnectClient client, MsfsSimulator sim, Action<string> log)
    {
        _client = client;
        _sim = sim;
        _log = log;
        _client.DataReceived += OnData;
        _client.MessageReceived += OnMessage;
        Hoops = new EfisHoops(client, log);
        foreach (var (_, name, unit, _) in Vars)
            _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, Definition, name, unit, SimConnectDataType.Float64, 0, SimConnectNative.Unused), $"Define {name}");
        _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(h, Request, Definition, SimConnectNative.UserAircraft, SimConnectPeriod.SimFrame, 0, 0, 0, 0), "Request lesson data");
        // identifier of the station NAV1 receives (ILS 110.30 of KSEA: two stations share the frequency, ISNQ 16L and ISEA 34R)
        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, IdentDefinition, "NAV IDENT:1", null, SimConnectDataType.String8, 0, SimConnectNative.Unused), "Define NAV IDENT:1");
        _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(h, IdentRequest, IdentDefinition, SimConnectNative.UserAircraft, SimConnectPeriod.Second, 0, 0, 0, 0), "Request NAV IDENT:1");
        // title of the loaded aircraft: the lesson checks it is the aircraft of the lesson (AircraftProfile.MatchesTitle)
        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, TitleDefinition, "TITLE", null, SimConnectDataType.String256, 0, SimConnectNative.Unused), "Define TITLE");
        _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(h, TitleRequest, TitleDefinition, SimConnectNative.UserAircraft, SimConnectPeriod.Second, 0, 0, 0, 0), "Request TITLE");
        EnumerateInputs(null);
        _inputTimer = new Timer(_ => PollInputState(), null, 1000, 500);
        // Crash: "CRASH SEQUENCE" did not change when MSFS crashed and reset the aircraft (Student 7, 20/11): the system
        // events are the reliable signal; Read(Crashed) stays 1 for a few seconds after one of them.
        _client.EventReceived += OnEvent;
        _client.Call(h => SimConnectNative.SimConnect_SubscribeToSystemEvent(h, CrashedEvent, "Crashed"), "Subscribe Crashed");
        _client.Call(h => SimConnectNative.SimConnect_SubscribeToSystemEvent(h, CrashResetEvent, "CrashReset"), "Subscribe CrashReset");
        // the flight ends (main menu, another flight): LessonVar.SimStops
        _client.Call(h => SimConnectNative.SimConnect_SubscribeToSystemEvent(h, SimStopEvent, "SimStop"), "Subscribe SimStop");
    }

    private const uint CrashedEvent = 61, CrashResetEvent = 62, SimStopEvent = 63;
    private long _crashTicks;
    private long _simStops;

    private void OnEvent(uint eventId, uint data)
    {
        if (eventId == SimStopEvent)
        {
            Interlocked.Increment(ref _simStops);
            return;
        }
        if (eventId is not (CrashedEvent or CrashResetEvent)) return;
        Interlocked.Exchange(ref _crashTicks, Environment.TickCount64);
        _log(eventId == CrashedEvent ? "MSFS: aircraft crashed" : "MSFS: crash reset");
    }

    private bool RecentCrash => Environment.TickCount64 - Interlocked.Read(ref _crashTicks) < 10_000 && Interlocked.Read(ref _crashTicks) != 0;

    public bool HasData => _hasData;

    private volatile string _nav1Ident = "";

    /// <summary>Identifier of the station tuned on NAV1 (empty when none): for the logs.</summary>
    public string Nav1Ident => _nav1Ident;

    private volatile string _aircraftTitle = "";

    /// <summary>TITLE of the loaded aircraft (empty until read).</summary>
    public string AircraftTitle => _aircraftTitle;

    /// <summary>FSX EFIS hoops along the ILS (Student 6a).</summary>
    public EfisHoops Hoops { get; }

    public double Read(LessonVar variable) => variable == LessonVar.SimStops ? Interlocked.Read(ref _simStops)
        : variable == LessonVar.Crashed
        ? (RecentCrash ? 1 : Volatile.Read(ref _values[(int)LessonVar.Crashed]))
        : variable == LessonVar.ApAutothrottleArmed && BoeingInputs && _atKnown ? (_atArmed ? 1 : 0)
        : variable == LessonVar.ApAirspeedHold && BoeingInputs && _atKnown ? (_atArmed && _speedLatched ? 1 : 0)
        : variable is LessonVar.Throttle or LessonVar.Throttle2 && Profile.ThrottleLeverGain != 1.0
        ? Math.Min(1, Volatile.Read(ref _values[(int)variable]) / Profile.ThrottleLeverGain)   // 737: the lever tops out at ~0.885
        : variable == LessonVar.GpsDrivesNav1
        // Instrument 2 test (17/11): the 2024 GNS 530 keeps its CDI source in its own L:var, TOGGLE_GPS_DRIVES_NAV1 is ignored
        ? Math.Max(Volatile.Read(ref _values[(int)LessonVar.GpsDrivesNav1]), Volatile.Read(ref _values[(int)LessonVar.Gns530CdiGps]))
        : Volatile.Read(ref _values[(int)variable]);

    private DateTime _lastCdiPress = DateTime.MinValue, _last430Press = DateTime.MinValue;

    private DateTime _lastEnumeration = DateTime.MinValue;
    private string? _enumerationReason;

    /// <summary>Asks for the input events of the loaded aircraft (the answer comes in <see cref="OnMessage"/>).</summary>
    private void EnumerateInputs(string? reason)
    {
        _lastEnumeration = DateTime.UtcNow;
        _enumerationReason = reason;
        try { _client.Call(h => SimConnectNative.SimConnect_EnumerateInputEvents(h, InputEnumRequest), "EnumerateInputEvents"); }
        catch { /* the connection may be closing */ }
    }

    private bool HasInput(string name)
    {
        lock (_inputs) return _inputs.ContainsKey(name);
    }

    public void Command(LessonCommand command, double value)
    {
        switch (command)
        {
            case LessonCommand.Nav1Frequency: Send("NAV1_RADIO_SET_HZ", (uint)Math.Round(value * 1_000_000)); break;
            case LessonCommand.Nav2Frequency: Send("NAV2_RADIO_SET_HZ", (uint)Math.Round(value * 1_000_000)); break;
            case LessonCommand.Com1Frequency: Send("COM_RADIO_SET_HZ", (uint)Math.Round(value * 1_000_000)); break;
            case LessonCommand.Nav1Obs: Send("VOR1_SET", (uint)Math.Round(Norm360(value))); break;
            case LessonCommand.Nav2Obs: Send("VOR2_SET", (uint)Math.Round(Norm360(value))); break;
            case LessonCommand.AdfFrequency: Send("ADF_ACTIVE_SET", Bcd((uint)Math.Round(value * 10_000))); break; // BCD of Hz x 10 (probe)
            case LessonCommand.TransponderCode: Send("XPNDR_SET", Bcd((uint)Math.Round(value))); break;
            // bridge (RML_Bridge.xml): mission actions triggered by L:vars
            case LessonCommand.PilotThrottleLock: _sim.PulseLVar("RML_FILTER", value != 0 ? 1 : 9); break;
            case LessonCommand.ScreenFade: _sim.PulseLVar("RML_FADE", value != 0 ? 1 : 2); break;
            case LessonCommand.EngineFailure: SetEngineFailure(0, value != 0); break;
            case LessonCommand.ParkingBrake:
                // PARKING_BRAKE_SET is absolute (the PARKING_BRAKES toggle, sent when the last read said "released",
                // could release a brake the flight had just set: ATP 1, 22/11, the 737 rolled with the brake "set")
                Send("PARKING_BRAKE_SET", value != 0 ? 1u : 0u);
                break;
            case LessonCommand.Throttle: Send("THROTTLE1_SET", Axis(value)); break;
            case LessonCommand.Mixture: Send("MIXTURE1_SET", Axis(value)); break;
            case LessonCommand.Propeller: Send("PROP_PITCH1_SET", Axis(value)); break;
            case LessonCommand.CowlFlaps: Send("COWLFLAP1_SET", Axis(value)); break;
            case LessonCommand.ElevatorTrim: Send("ELEVATOR_TRIM_SET", unchecked((uint)(int)Math.Round(Math.Clamp(value, -1, 1) * 16383))); break;
            case LessonCommand.ApMaster: Send(value != 0 ? "AUTOPILOT_ON" : "AUTOPILOT_OFF", 0); break;
            case LessonCommand.ApHeadingBug: Send("HEADING_BUG_SET", (uint)Math.Round(Norm360(value))); break;
            case LessonCommand.ApHeadingHold: Send(value != 0 ? "AP_HDG_HOLD_ON" : "AP_HDG_HOLD_OFF", 0); break;
            case LessonCommand.ApAltitudeTarget:
                Send("AP_ALT_VAR_SET_ENGLISH", (uint)Math.Max(0, Math.Round(value)));
                // 737 MAX (ATP 1, 02/12): the MCP altitude window stayed at 12,000 and ALT HOLD climbed back to it; the window
                // is the input event FCC_ALTITUDE_SEL (feet, like FCC_SPEED_SEL in knots, compat at 02/12)
                if (BoeingInputs && HasInput("FCC_ALTITUDE_SEL")) Input("FCC_ALTITUDE_SEL", Math.Max(0, Math.Round(value)));
                break;
            case LessonCommand.ApAltitudeHold: Send(value != 0 ? "AP_ALT_HOLD_ON" : "AP_ALT_HOLD_OFF", 0); break;
            case LessonCommand.ApVerticalSpeedTarget: Send("AP_VS_VAR_SET_ENGLISH", unchecked((uint)(int)Math.Round(value))); break;
            case LessonCommand.ApVerticalSpeedHold: Send(value != 0 ? "AP_VS_ON" : "AP_VS_OFF", 0); break;
            case LessonCommand.ApWingLeveler: Send(value != 0 ? "AP_WING_LEVELER_ON" : "AP_WING_LEVELER_OFF", 0); break;
            case LessonCommand.AileronAxis:
                // AXIS_AILERONS_SET: positive values roll the C172 to the LEFT (measured)
                Send("AXIS_AILERONS_SET", unchecked((uint)(int)Math.Round(-Math.Clamp(value, -1, 1) * 16383)));
                break;
            case LessonCommand.SimPause: Send(value != 0 ? "PAUSE_ON" : "PAUSE_OFF", 0); break;
            // bridge: FlowEventAction PANEL_RODMACHADO_LESSONS_SHOW / _HIDE (tested 22/11 23:51)
            case LessonCommand.ShowPanel: _sim.PulseLVar("RML_PANEL", value != 0 ? 1 : 3); break;
            case LessonCommand.Nav1StandbyFrequency: Send("NAV1_STBY_SET_HZ", (uint)Math.Round(value * 1_000_000)); break;
            case LessonCommand.ApNavHold:
                // 737 MAX (compat 21/11): AP_NAV1_HOLD_ON does not engage NAV, the MCP VOR LOC button does (a toggle,
                // and AUTOPILOT NAV1 LOCK follows it): press it only when the state differs
                if (Profile.Autopilot == AutopilotKind.Boeing737Mcp && HasInput("FCC_VOR_LOC"))
                {
                    // (compat vor 02/12: VOR/LOC tracks the VOR with GPS DRIVES NAV1 on too: nothing to switch first)
                    if ((Read(LessonVar.ApNav1Lock) != 0) != (value != 0)) { Input("FCC_VOR_LOC", 1); _log($"737: VOR/LOC pressed ({(value != 0 ? "on" : "off")})"); }
                }
                else Send(value != 0 ? "AP_NAV1_HOLD_ON" : "AP_NAV1_HOLD_OFF", 0);
                break;
            case LessonCommand.ApApproachHold:
                // 737 MAX (compat 21/11): once on, the APP mode cannot be switched off (not by the button, nor by the event)
                if (BoeingInputs) { LogBoeingOnce("737: APP is not commanded (it could not be switched off again)"); break; }
                Send(value != 0 ? "AP_APR_HOLD_ON" : "AP_APR_HOLD_OFF", 0);
                break;
            // FD and A/T arm are toggles in MSFS: send them only when the state differs
            case LessonCommand.ApFlightDirector:
                if ((Read(LessonVar.ApFlightDirector) != 0) != (value != 0)) Send("TOGGLE_FLIGHT_DIRECTOR", 0);
                break;
            case LessonCommand.ApAutothrottleArm:
                if (BoeingInputs)
                {
                    if (!_atKnown) { LogBoeingOnce("737: the A/T arm switch (FCC_AUTOTHROTTLE) is not readable, the A/T is left alone"); break; }
                    if (_atArmed == (value != 0)) { _atAttempts = 0; break; }
                    // the input event sets the switch (compat at 02/12: FCC_AUTOTHROTTLE = 1 armed it, then FCC_SPEED engaged SPD);
                    // K:AUTO_THROTTLE_ARM toggles it (compat 21/11): only as the second try, at most 3 tries
                    if (_atAttempts >= 3) { LogBoeingOnce("737: the A/T arm switch does not follow the commands, giving up"); break; }
                    _log($"737: A/T arm switch -> {(value != 0 ? "ARM" : "off")}");
                    if (_atAttempts++ % 2 == 0) Input("FCC_AUTOTHROTTLE", value != 0 ? 1 : 0);
                    else Send("AUTO_THROTTLE_ARM", 0);
                    break;
                }
                if ((Read(LessonVar.ApAutothrottleArmed) != 0) != (value != 0)) Send("AUTO_THROTTLE_ARM", 0);
                break;
            case LessonCommand.ApAirspeedTarget: Send("AP_SPD_VAR_SET", (uint)Math.Max(0, Math.Round(value))); break;
            case LessonCommand.ApAirspeedHold:
                if (BoeingInputs)
                {
                    // SPD: the MCP SPEED button, with the A/T armed; it cannot be switched off (another mode replaces it)
                    if (value == 0) _speedLatched = false;
                    else if (_atKnown && _atArmed && !_speedLatched && HasInput("FCC_SPEED")) { Input("FCC_SPEED", 1); _speedLatched = true; _log("737: SPD pressed (A/T armed)"); }
                    break;
                }
                Send(value != 0 ? "AP_AIRSPEED_ON" : "AP_AIRSPEED_OFF", 0);
                break;
            case LessonCommand.Kap140Button: Input(value == 2 ? "AUTOPILOT_KAP140_APR" : "AUTOPILOT_KAP140_NAV", 1); break;
            case LessonCommand.GpsDrivesNav1:
                // The GNS CDI keys toggle GPS/VLOC: only when the state differs, and not again before the L:var
                // has had time to follow (otherwise two presses in a row would put it back on GPS).
                // NAV1 = GNS 530, NAV2 = GNS 430 (VOR 2 indicator): both on VLOC as in the FSX radio stack.
                if ((Read(LessonVar.GpsDrivesNav1) != 0) != (value != 0) && DateTime.UtcNow - _lastCdiPress >= TimeSpan.FromSeconds(3))
                {
                    _lastCdiPress = DateTime.UtcNow;
                    if (HasInput("AS530_CDI")) { Input("AS530_CDI", 1); _log("GNS 530: CDI key pressed (VLOC/GPS)"); }
                    else Send("TOGGLE_GPS_DRIVES_NAV1", 0);
                }
                if (value == 0 && Read(LessonVar.Gns430CdiGps) != 0 && DateTime.UtcNow - _last430Press >= TimeSpan.FromSeconds(3)
                    && HasInput("AS430_GNS430_CDI"))
                {
                    _last430Press = DateTime.UtcNow;
                    Input("AS430_GNS430_CDI", 1);
                    _log("GNS 430: CDI key pressed (GPS -> VLOC)");
                }
                break;
        }
    }

    public void PlayClip(string clip)
    {
        if (!_sim.TrySayClip(clip)) _log($"SOUND {clip}: not in the mission bridge");
    }

    public void StopClip() => _sim.StopRod();

    /// <summary>A lesson text (FSX text window): shown by the instructor's command center.</summary>
    public event Action<string, int>? TextShown;

    public void ShowText(string text, int level) => TextShown?.Invoke(text, level); // SimConnect_Text is not shown by MSFS 2024

    public void Highlight(string gauge, bool on)
    {
        // FSX: GaugeDisplay(name, "Hilight") then GaugeDisplay(name, "Normal") when the SimQueue pause ends
        if (!_sim.SetHighlight(gauge, on, Profile.Id)) _log($"HIGHLIGHT {gauge}: no {Profile.MsfsName} instrument for it");
    }

    public void LessonEnded(int doneFlag) { }

    private void Send(string simEvent, uint data)
    {
        uint id;
        lock (_events)   // the speed brake watch sends from the input timer
            if (!_events.TryGetValue(simEvent, out id))
            {
                id = _nextEvent++;
                var eventId = id;
                _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, eventId, simEvent), $"Map {simEvent}");
                _events[simEvent] = id;
            }
        _client.Call(h => SimConnectNative.SimConnect_TransmitClientEvent(h, SimConnectNative.UserAircraft, id, data,
            SimConnectNative.GroupPriorityHighest, SimConnectNative.EventFlagGroupIdIsPriority), $"Transmit {simEvent}");
    }

    private void Input(string name, double value)
    {
        ulong hash;
        lock (_inputs)
            if (!_inputs.TryGetValue(name, out hash)) { _log($"input event {name} not available on this aircraft"); return; }
        var bytes = BitConverter.GetBytes(value);
        _client.Call(h => SimConnectNative.SimConnect_SetInputEvent(h, hash, (uint)bytes.Length, bytes), $"SetInputEvent({name})");
    }

    // ------------------------------------------------------------------ start pose (command center "Restart")
    // SimConnect_FlightLoad of the activity flight does nothing in MSFS 2024 (test 20/11 22:13): the lesson is
    // restarted in place, putting the aircraft back where and how it was when the lesson started.

    /// <summary>Position, attitude and speed of the aircraft (raw MSFS units).</summary>
    public sealed record Pose(double Lat, double Lon, double AltFeet, double HeadingTrue, double Pitch, double Bank,
        double VelX, double VelY, double VelZ, double FlapsIndex, bool OnGround, double TrimPct = double.NaN);

    private const uint PoseDefinition = 58, PoseRequest = 58;
    private static readonly (string Name, string Unit)[] PoseVars =
    [
        ("PLANE LATITUDE", "degrees"), ("PLANE LONGITUDE", "degrees"), ("PLANE ALTITUDE", "feet"), ("PLANE HEADING DEGREES TRUE", "degrees"),
        ("PLANE PITCH DEGREES", "degrees"), ("PLANE BANK DEGREES", "degrees"),
        ("VELOCITY BODY X", "feet per second"), ("VELOCITY BODY Y", "feet per second"), ("VELOCITY BODY Z", "feet per second"),
    ];
    private bool _poseDefined;
    private TaskCompletionSource<double[]>? _poseRead;

    private void DefinePose()
    {
        if (_poseDefined) return;
        _poseDefined = true;
        foreach (var (name, unit) in PoseVars)
            _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, PoseDefinition, name, unit, SimConnectDataType.Float64, 0, SimConnectNative.Unused), $"Define pose {name}");
    }

    /// <summary>Reads the pose of the aircraft now (null if MSFS does not answer).</summary>
    public async Task<Pose?> CapturePoseAsync()
    {
        DefinePose();
        var tcs = new TaskCompletionSource<double[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _poseRead = tcs;
        _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(h, PoseRequest, PoseDefinition, SimConnectNative.UserAircraft, SimConnectPeriod.Once, 0, 0, 0, 0), "Read pose");
        if (await Task.WhenAny(tcs.Task, Task.Delay(2000)) != tcs.Task) return null;
        var v = tcs.Task.Result;
        return new Pose(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], Read(LessonVar.FlapsHandleIndex), Read(LessonVar.OnGround) >= 0.5,
            Read(LessonVar.ElevatorTrim));
    }

    /// <summary>Puts the aircraft back in <paramref name="pose"/> (flaps too).</summary>
    public void RestorePose(Pose pose)
    {
        DefinePose();
        double[] values = [pose.Lat, pose.Lon, pose.AltFeet, pose.HeadingTrue, pose.Pitch, pose.Bank, pose.VelX, pose.VelY, pose.VelZ];
        var bytes = new byte[values.Length * 8];
        for (var i = 0; i < values.Length; i++) BitConverter.GetBytes(values[i]).CopyTo(bytes, i * 8);
        _client.Call(h => SimConnectNative.SimConnect_SetDataOnSimObject(h, PoseDefinition, SimConnectNative.UserAircraft, 0, 0, (uint)bytes.Length, bytes), "Restore pose");
        // FLAPS_SET 0..16383 over the notches of the aircraft (C172: 0, 10, 20, 30 degrees)
        Send("FLAPS_SET", Profile.FlapsSetValue(pose.FlapsIndex));
        // and the trim of the start (a restart after a takeoff would keep the climb trim)
        if (!double.IsNaN(pose.TrimPct)) Command(LessonCommand.ElevatorTrim, pose.TrimPct);
    }

    /// <summary>
    /// Test jump (LessonTestJump): gear, flaps and the same power on every engine (THROTTLE_SET moves all the throttles),
    /// so the aircraft does not slow down at once; the pilot then sets the power Rod asks for.
    /// </summary>
    public void JumpConfiguration(bool gearDown, int flapsIndex, double throttle)
    {
        Send(gearDown ? "GEAR_DOWN" : "GEAR_UP", 0);
        Send("FLAPS_SET", Profile.FlapsSetValue(flapsIndex));
        Send("THROTTLE_SET", (uint)Math.Round(Math.Clamp(throttle, 0, 1) * 16383));
        // ATP 1, 02/12: after a jump from the runway the 737 had the speed brake fully out (SPEEDBRAKE EXTENDED) and
        // SPOILERS_OFF did not move the MAX's handle: the handle input event, watched for 20 s (PollInputState)
        if (Profile.Jet) { RetractSpeedBrake(); _retractSpeedBrakeUntil = DateTime.UtcNow.AddSeconds(20); }
    }

    private void OnData(uint requestId, nint data)
    {
        if (requestId == IdentRequest)
        {
            _nav1Ident = Marshal.PtrToStringAnsi(data, 8).Split('\0')[0].Trim();
            return;
        }
        if (requestId == TitleRequest)
        {
            var title = Marshal.PtrToStringAnsi(data, 256).Split('\0')[0].Trim();
            // another aircraft: its input events (the MCP and GNS buttons) have to be read again (compat at, 02/12: with the
            // 737 loaded there are 833, FCC_AUTOTHROTTLE included; the lessons enumerated them only when the instructor connected)
            if (title.Length > 0 && title != _aircraftTitle) EnumerateInputs($"aircraft '{title}'");
            _aircraftTitle = title;
            return;
        }
        if (requestId == PoseRequest && _poseRead is { } pose)
        {
            var values = new double[PoseVars.Length];
            Marshal.Copy(data, values, 0, values.Length);
            pose.TrySetResult(values);
            return;
        }
        if (requestId != Request) return;
        var raw = new double[Vars.Length];
        Marshal.Copy(data, raw, 0, raw.Length);
        for (var i = 0; i < Vars.Length; i++) Volatile.Write(ref _values[(int)Vars[i].Var], Vars[i].Convert(raw[i]));
        _hasData = true;
    }

    private void LogBoeingOnce(string text)
    {
        if (_boeingLogged) return;
        _boeingLogged = true;
        _log(text);
    }

    private DateTime _retractSpeedBrakeUntil = DateTime.MinValue, _lastSpeedBrakeRetract = DateTime.MinValue;

    private void RetractSpeedBrake()
    {
        _lastSpeedBrakeRetract = DateTime.UtcNow;
        Send("SPOILERS_SET", 0);
        Send("SPOILERS_ARM_OFF", 0);
        if (HasInput("HANDLING_SPEED_BRAKES")) Input("HANDLING_SPEED_BRAKES", 0);
        _log($"speed brake retracted (handle {Read(LessonVar.SpoilersHandle):0.00})");
    }

    /// <summary>Asks for the A/T arm switch of the 737 (the answer comes in <see cref="OnMessage"/>).</summary>
    private void PollInputState()
    {
        if (DateTime.UtcNow < _retractSpeedBrakeUntil && Read(LessonVar.SpoilersHandle) > 0.1
            && DateTime.UtcNow - _lastSpeedBrakeRetract > TimeSpan.FromSeconds(2))
            RetractSpeedBrake();
        if (!BoeingInputs) { _atKnown = false; return; }
        ulong hash;
        int count;
        lock (_inputs)
        {
            count = _inputs.Count;
            if (!_inputs.TryGetValue("FCC_AUTOTHROTTLE", out hash))
            {
                // diagnostics (01/12): the A/T was "not readable" in ATP 2 and 3; the input events are enumerated when the
                // instructor connects, possibly before the 737 is loaded
                if (!_atMissingLogged) { _atMissingLogged = true; _log($"737: FCC_AUTOTHROTTLE is not among the {count} input events read so far: reading them again"); }
                if (DateTime.UtcNow - _lastEnumeration > TimeSpan.FromSeconds(5)) EnumerateInputs("737 A/T arm switch missing");
                return;
            }
        }
        if (!_atAskedLogged) { _atAskedLogged = true; _log($"737: reading the A/T arm switch (FCC_AUTOTHROTTLE, {count} input events)"); }
        try { _client.Call(h => SimConnectNative.SimConnect_GetInputEvent(h, InputReadRequest, hash), "GetInputEvent(FCC_AUTOTHROTTLE)"); }
        catch { /* the connection may be closing */ }
    }

    private void OnMessage(uint id, nint data, uint size)
    {
        if (id == (uint)SimConnectRecvId.GetInputEvent)
        {
            // SIMCONNECT_RECV (12) + RequestID + eType + Value (packed)
            if ((uint)Marshal.ReadInt32(data, 12) != InputReadRequest || Marshal.ReadInt32(data, 16) != 0) return;
            var armed = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(data, 20)) > 0.5;
            if (!_atKnown || armed != _atArmed) { _log($"737: A/T arm switch {(armed ? "ARMED" : "off")}"); _atAttempts = 0; }
            _atArmed = armed;
            _atKnown = true;
            if (!armed) _speedLatched = false;
            return;
        }
        if (id != (uint)SimConnectRecvId.EnumerateInputEvents) return;
        var count = Marshal.ReadInt32(data, 16);
        lock (_inputs)
            for (var i = 0; i < count; i++)
            {
                var p = data + 28 + i * 76;
                var bytes = new byte[64];
                Marshal.Copy(p, bytes, 0, 64);
                var end = Array.IndexOf(bytes, (byte)0);
                _inputs[Encoding.ASCII.GetString(bytes, 0, end < 0 ? 64 : end)] = (ulong)Marshal.ReadInt64(p + 64);
            }
        // last packet of the list (SIMCONNECT_RECV_LIST_TEMPLATE: dwEntryNumber at 20, dwOutOf at 24)
        if (Marshal.ReadInt32(data, 20) + 1 >= Marshal.ReadInt32(data, 24) && _enumerationReason is { } why)
        {
            _enumerationReason = null;
            int total; bool at;
            lock (_inputs) { total = _inputs.Count; at = _inputs.ContainsKey("FCC_AUTOTHROTTLE"); }
            _log($"input events read again ({why}): {total}{(at ? ", 737 A/T arm switch found" : "")}");
        }
    }

    /// <summary>OBS as the FSX scripts compare it ("VHFNAV1.OBS &lt;&gt; nOBS1Target"): whole degrees 0..359.</summary>
    private static double Obs(double v) => ((Math.Round(v) % 360) + 360) % 360;

    /// <summary>
    /// The transponder code as the scripts compare it (1200). MSFS may report the BCO16 encoding
    /// (0x1200 = 4608): when the hexadecimal digits are all octal, they are the code.
    /// </summary>
    public static double Squawk(double v)
    {
        var n = (long)Math.Round(v);
        var hex = n.ToString("X");
        return n > 0 && hex.All(c => c is >= '0' and <= '7') ? long.Parse(hex) : n;
    }

    private static uint Axis(double lever) => (uint)Math.Round(Math.Clamp(lever, 0, 1) * 16383);
    private static double Norm360(double d) => ((d % 360) + 360) % 360;

    public static uint Bcd(uint value)
    {
        uint result = 0;
        for (var shift = 0; value > 0; shift += 4, value /= 10) result |= (value % 10) << shift;
        return result;
    }

    public void Dispose()
    {
        _inputTimer?.Dispose();
        Hoops.Dispose();
        _client.DataReceived -= OnData;
        _client.MessageReceived -= OnMessage;
    }
}
