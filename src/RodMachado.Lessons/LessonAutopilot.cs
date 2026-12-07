namespace RodMachado.Lessons;

/// <summary>
/// The FSX autopilot as the lesson scripts see it (AP.Master, AP.HeadingHold, AP.AltitudeHold...).
/// In FSX every hold is independent: with only AltitudeHold the pilot banks freely while the autopilot
/// keeps the altitude (Private 2 steep turns: "I'll help you out with altitude"); with only HeadingHold
/// or WingLeveler the pilot pitches freely (Student 1 climbs). The KAP140 cannot do that (it always flies
/// both axes), so <see cref="Update"/> (10 times a second) chooses:
/// <list type="bullet">
/// <item>lateral AND vertical modes: the real KAP140 (HDG/ROL, NAV and APR with its buttons, ALT,
/// "hold altitude X" as FSX did it: vertical speed toward X, then ALT within 40 ft);</item>
/// <item>only one axis: KAP140 off, and the app flies that axis alone - roll with the aileron axis
/// (heading, wings level, or the NAV1 needle), pitch with the elevator trim (altitude or attitude) -
/// leaving the other axis to the pilot;</item>
/// <item>no mode: KAP140 off.</item>
/// </list>
/// Attitude hold holds both axes as in FSX (bank: wings level, KAP140 HDG on the heading it had when engaged, because
/// the KAP140 ROL mode drifts; pitch: VS, or ALT with altitude hold).
/// Airspeed hold is never engaged by the C172 lessons (only switched off): ignored on the KAP140.
/// <para>Baron G58 (GFC 700) and 737 MAX (MCP), see <see cref="AircraftProfile"/>: the same rules with standard K: events
/// for NAV/APR instead of the KAP140 buttons; on the 737 also speed hold with the autothrottle and the flight director
/// (ATP 1: HDG + ALT + SPD 250 with A/T armed). The FSX lessons of these aircraft never use a single-axis mode.</para>
/// </summary>
public sealed class LessonAutopilot(ILessonSim sim, Action<string> log)
{
    private const double CaptureFeet = 40;
    private double DefaultClimbFpm => sim.Profile.DefaultClimbFpm;
    private bool Kap140 => sim.Profile.Autopilot == AutopilotKind.Kap140;
    private readonly Dictionary<LessonCommand, (double Value, double Time)> _lastSent = [];
    private readonly Dictionary<string, double> _lastPress = [];
    private double _now, _lastUpdate;
    private string _mode = "";

    // app (single-axis) controllers
    private bool _softRoll, _softPitch;
    private double _prevBank, _prevPitch, _trimIntegral, _trimEngaged, _pitchTarget, _navIntegral;

    public bool Master { get; set; }

    /// <summary>
    /// The pilot engaged the autopilot while the script had it off (ATP 2, 28/11: Rod hands the 737 over at FL280 with the
    /// autopilot off, the pilot could not hold the altitude by hand and pressed CMD: the app switched it off every 2 s).
    /// In FSX AP.Master = FALSE is a single write and the pilot may engage the autopilot again: from then on the app leaves
    /// the autopilot and the autothrottle to the pilot (the heading bug stays shared) until the script sets AP.Master.
    /// </summary>
    public bool PilotOwned { get; private set; }

    /// <summary>The script writes AP.Master: the autopilot is the script's again.</summary>
    public void ScriptSetsMaster(bool on)
    {
        Master = on;
        if (!PilotOwned) return;
        PilotOwned = false;
        log("AP: the script sets the autopilot again: the pilot's autopilot ends");
    }

    private bool? _kapWasOn;
    public bool HeadingHold { get; set; }
    public double Heading { get; set; }
    public bool AltitudeHold { get; set; }
    public double Altitude { get; set; }
    public double VerticalSpeed { get; set; }
    public bool NavHold { get; set; }
    public bool ApproachHold { get; set; }
    public bool GlideSlopeHold { get; set; }
    public bool WingLeveler { get; set; }
    public bool AttitudeHold { get; set; }
    public bool AirspeedHold { get; set; }
    public double Airspeed { get; set; }
    public bool FlightDirector { get; set; }
    public bool AutothrottleArmed { get; set; }

    /// <summary>True when the starting state came from the FSX lesson flight (then the simulator is not read).</summary>
    public bool Preset { get; private set; }

    /// <summary>Starting state from the [AutoPilot.0] section of the FSX lesson .flt (key = value, case-insensitive).</summary>
    public void LoadFromFlight(IReadOnlyDictionary<string, string> section)
    {
        bool Flag(string key) => section.TryGetValue(key, out var v) && v.Trim().Equals("True", StringComparison.OrdinalIgnoreCase);
        double Number(string key) => section.TryGetValue(key, out var v) &&
            double.TryParse(v.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
        Master = Flag("MasterSwitch");
        WingLeveler = Flag("WingLeveler");
        NavHold = Flag("Nav1Lock");
        HeadingHold = Flag("HeadingLock");
        Heading = Number("HeadingValue");
        AltitudeHold = Flag("AltitudeLock");
        Altitude = Number("AltitudeValue");
        VerticalSpeed = Number("VerticalSpeedValue");
        AttitudeHold = Flag("AttitudeHold");
        AirspeedHold = Flag("AirspeedHold");
        Airspeed = Number("AirspeedValue");
        Preset = true;
        log($"AP start (FSX flight): master {Master} hdg {HeadingHold} {Heading:0} alt {AltitudeHold} {Altitude:0} nav {NavHold} wing leveler {WingLeveler} attitude {AttitudeHold}");
    }

    /// <summary>Takes the starting state from the simulator (when the FSX flight is not available).</summary>
    public void LoadFromSim()
    {
        Master = sim.Read(LessonVar.ApMaster) != 0;
        HeadingHold = sim.Read(LessonVar.ApHeadingLock) != 0;
        Heading = sim.Read(LessonVar.ApHeadingBug);
        AltitudeHold = sim.Read(LessonVar.ApAltitudeLock) != 0;
        Altitude = sim.Read(LessonVar.ApAltitudeTarget);
        NavHold = sim.Read(LessonVar.ApNav1Lock) != 0;
        ApproachHold = sim.Read(LessonVar.ApApproachHold) != 0;
        GlideSlopeHold = sim.Read(LessonVar.ApGlideSlopeHold) != 0;
        WingLeveler = sim.Read(LessonVar.ApWingLeveler) != 0;
        log($"AP start (simulator): master {Master} hdg {HeadingHold} {Heading:0} alt {AltitudeHold} {Altitude:0} nav {NavHold} apr {ApproachHold}");
    }

    private bool WantApr => ApproachHold || GlideSlopeHold;
    // FSX attitude hold keeps pitch AND bank: it is a lateral mode too (wings level here, the bank of the lessons that
    // use it). Instrument 3 (test 18/11): AP on with altitude + attitude hold while Rod flies to the VOR; counted as
    // pitch only, nobody held the wings and the MSFS C172 rolled slowly to the left, past 60 degrees.
    private bool Lateral => HeadingHold || NavHold || WantApr || WingLeveler || AttitudeHold;
    // Wings level without a heading, NAV or approach mode (attitude hold, or the wing leveler): FSX kept the bank at zero
    // and, in the calm air of the lessons, the heading stayed where it was. The KAP140 ROL mode drifts instead
    // (Instrument 3, 19/11: true heading 20 -> 15 in 3 minutes, the VOR passed 1.1 nm abeam instead of overhead and the
    // holding pattern came out offset). So the autopilot holds the heading the airplane had when this mode started
    // (KAP140 HDG, or the app's aileron), not the script's heading bug. Among the FSX lessons only Instrument 3
    // reaches this (attitude hold); the wing leveler alone never runs with the AP on, it follows the same rule.
    private bool WingsLevelOnly => (AttitudeHold || WingLeveler) && !HeadingHold && !NavHold && !WantApr;
    private double? _attitudeHeading;

    /// <summary>FSX's magnetic variation here (see LessonContext.FsxMagneticVariation), or null: MSFS frame.</summary>
    public Func<double>? ScriptVariation { get; set; }

    /// <summary>MSFS magnetic heading for a heading of the script (FSX magnetic): same true course as in FSX.</summary>
    private double ToSimMagnetic(double scriptHeading) =>
        ScriptVariation is null ? scriptHeading
            : Normalize360(scriptHeading + ScriptVariation() - sim.Read(LessonVar.MagneticVariationDegrees));
    private bool Vertical => AltitudeHold || WantApr || AttitudeHold;

    /// <summary>What the autopilot is doing now (also written to the log when it changes).</summary>
    public string Mode => _mode;

    public void Update(double now)
    {
        var dt = _lastUpdate > 0 ? Math.Clamp(now - _lastUpdate, 0.02, 1) : 0.1;
        _lastUpdate = now;
        _now = now;

        var useKap = Master && Lateral && Vertical;
        if (Master && WingsLevelOnly) _attitudeHeading ??= Math.Round(MagneticHeading());
        else _attitudeHeading = null;
        var softRoll = Master && Lateral && !Vertical;
        var softPitch = Master && Vertical && !Lateral;
        var apName = Kap140 ? "KAP140" : sim.Profile.Autopilot == AutopilotKind.Gfc700 ? "GFC700" : "MCP";
        var mode = (useKap ? $"{apName} {(WantApr ? "APR" : NavHold ? "NAV" : HeadingHold ? "HDG" : _attitudeHeading is { } ah ? $"HDG {ah:000} (wings level)" : "ROL")}+{(WantApr ? "GS" : AltitudeHold ? "ALT" : "VS")}"
              : softRoll ? $"app roll ({(NavHold ? "NAV1 needle" : HeadingHold ? "heading" : _attitudeHeading is { } sh ? $"wings level, heading {sh:000}" : "wings level")}), pitch to the pilot"
              : softPitch ? $"app pitch ({(AltitudeHold ? "altitude" : "attitude")}), roll to the pilot"
              : "off");

        // ---------------------------------------------------------- KAP140 on/off
        var kapOn = sim.Read(LessonVar.ApMaster) != 0;
        var switchedOnByThePilot = !useKap && kapOn && _kapWasOn == false
            && !(_lastSent.TryGetValue(LessonCommand.ApMaster, out var sent) && sent.Value == 1 && _now - sent.Time < 5);
        _kapWasOn = kapOn;
        if (switchedOnByThePilot && !PilotOwned)
        {
            PilotOwned = true;
            log("AP: the pilot engaged the autopilot: it flies as the pilot sets it until the script sets AP.Master again");
        }
        if (PilotOwned)
        {
            SetMode(kapOn ? "pilot's autopilot" : "off (pilot)");
            HeadingBugStep();
            return;
        }
        SetMode(mode);   // only here: before, "off" and "pilot's autopilot" alternated in the log at every update (ATP 1, 02/12)
        if (!useKap)
        {
            if (kapOn) Send(LessonCommand.ApMaster, 0);
        }
        else if (!kapOn)
        {
            Send(LessonCommand.ApMaster, 1);
        }

        // ---------------------------------------------------------- app controllers (one axis)
        if (softRoll) RollStep(dt);
        else if (_softRoll) { _softRoll = false; Send(LessonCommand.AileronAxis, 0, force: true); } // ailerons back to neutral
        if (softPitch) PitchStep(dt);
        else _softPitch = false;                                                                    // the trim stays where it is

        HeadingBugStep();
        if (useKap && kapOn) KapStep();
        if (!Kap140) AirlinerStep(kapOn);
    }

    // ---------------------------------------------------------------- 737: flight director, autothrottle, speed

    private bool? _atScript;
    private bool _atPending;

    private void AirlinerStep(bool apOn)
    {
        if (sim.Profile.Autopilot != AutopilotKind.Boeing737Mcp) return;
        if ((sim.Read(LessonVar.ApFlightDirector) != 0) != FlightDirector) Send(LessonCommand.ApFlightDirector, FlightDirector ? 1 : 0);
        // A/T arm: in FSX AP.ArmAutoThrottle is a single write, the pilot may arm or disarm the A/T afterwards. Since the
        // 737 driver can arm it (compat at, 02/12) the app follows only the script's changes, until the switch has followed:
        // it never fights an A/T the pilot armed or disarmed by hand.
        if (_atScript != AutothrottleArmed) { _atScript = AutothrottleArmed; _atPending = true; }
        if (_atPending)
        {
            if ((sim.Read(LessonVar.ApAutothrottleArmed) != 0) == AutothrottleArmed) _atPending = false;
            else Send(LessonCommand.ApAutothrottleArm, AutothrottleArmed ? 1 : 0);
        }
        var wantSpeed = Master && AirspeedHold && Airspeed > 0;
        if (wantSpeed && Math.Abs(sim.Read(LessonVar.ApAirspeedTarget) - Airspeed) > 1) Send(LessonCommand.ApAirspeedTarget, Airspeed);
        if (apOn && (sim.Read(LessonVar.ApAirspeedHold) != 0) != wantSpeed) Send(LessonCommand.ApAirspeedHold, wantSpeed ? 1 : 0);
    }

    // ---------------------------------------------------------------- heading bug (shared with the pilot)

    private double? _commandedBug;
    private double _bugSentAt = double.NegativeInfinity;

    /// <summary>MSFS magnetic heading back to the script's frame (inverse of ToSimMagnetic).</summary>
    private double FromSimMagnetic(double simHeading) =>
        ScriptVariation is null ? simHeading
            : Normalize360(simHeading - ScriptVariation() + sim.Read(LessonVar.MagneticVariationDegrees));

    /// <summary>
    /// In FSX AP.Heading is the heading bug: the script sets it, the pilot turns the knob and the script reads it back.
    /// The bug is written only when the script (or the wings-level mode) asks for a new heading; a bug moved by the pilot
    /// becomes the script's AP.Heading. Student 2 (test 19/11/2026): Rod says "to set the heading bug, turn the knob",
    /// and the bug written again every 0.1 s snapped back to 247 while the pilot turned it.
    /// </summary>
    private void HeadingBugStep()
    {
        // 737 MAX: VOR/LOC armed (NAV1 lock and HDG SEL both on) flies HDG SEL until it captures, and captures only while
        // closing on the course (compat vor by hand; ATP 1 01:09, 02/12: parallel 6 degrees off, never captured). The
        // script sets AP.Heading to the course (161) together with AP.NavHold: the bug keeps Rod's intercept heading (190)
        // until the capture (also while VOR/LOC waits for the end of the turn, Boeing737VorLocWaits), then follows the
        // script again.
        if (sim.Profile.Autopilot == AutopilotKind.Boeing737Mcp && NavHold && !WantApr && _commandedBug is not null
            && !(sim.Read(LessonVar.ApNav1Lock) != 0 && sim.Read(LessonVar.ApHeadingLock) == 0))
            return;
        var wanted = Normalize360(_attitudeHeading ?? ToSimMagnetic(Heading));
        var simBug = sim.Read(LessonVar.ApHeadingBug);
        if (_commandedBug is not { } commanded || Math.Abs(Normalize(wanted - commanded)) > 0.5)
        {
            if (Math.Abs(Normalize(simBug - wanted)) > 0.5)
            {
                Send(LessonCommand.ApHeadingBug, wanted);
                _bugSentAt = _now;
            }
            _commandedBug = wanted;
            return;
        }
        if (_now - _bugSentAt < 2 || Math.Abs(Normalize(simBug - commanded)) <= 0.5) return;   // MSFS not updated yet / unchanged
        if (_attitudeHeading is not null)
        {
            Send(LessonCommand.ApHeadingBug, commanded);   // wings-level mode: the bug is the app's, put it back
            _bugSentAt = _now;
            return;
        }
        Heading = FromSimMagnetic(simBug);
        _commandedBug = Normalize360(ToSimMagnetic(Heading));
        log($"AP: heading bug turned by the pilot to {simBug:000} (script heading {Heading:000})");
    }

    private bool _vorLocWaitLogged;

    /// <summary>
    /// 737 MAX: VOR/LOC is pressed when the airplane has finished the turn to Rod's intercept heading (within 10 degrees of
    /// the bug). ATP 1, 02/12 22:35: pressed in the middle of the 100 degree turn from 090 to 190, it captured at once,
    /// 4.5 degrees east of the course and heading 154 true, and then held that heading, away from the course, until the
    /// pilot took over. Armed on the intercept heading it captures while closing on the course (the test jumps).
    /// </summary>
    private bool Boeing737VorLocWaits(bool wantNav, bool simNav)
    {
        if (sim.Profile.Autopilot != AutopilotKind.Boeing737Mcp || !wantNav || simNav || _commandedBug is not { } bug) return false;
        var off = Math.Abs(Normalize(MagneticHeading() - bug));
        if (off <= 10) { _vorLocWaitLogged = false; return false; }
        if (!_vorLocWaitLogged) log($"737: VOR/LOC waits for the end of the turn (heading {MagneticHeading():000}, bug {bug:000})");
        _vorLocWaitLogged = true;
        return true;
    }

    private void SetMode(string mode)
    {
        if (mode == _mode) return;
        _mode = mode;
        log($"AP mode: {mode}");
    }

    // ---------------------------------------------------------------- KAP140 (both axes)

    private void KapStep()
    {
        var wantHdg = HeadingHold || _attitudeHeading is not null;

        var simNav = sim.Read(LessonVar.ApNav1Lock) != 0;
        var simApr = sim.Read(LessonVar.ApApproachHold) != 0;
        var simHdg = sim.Read(LessonVar.ApHeadingLock) != 0;
        var wantNav = NavHold && !WantApr;
        // G58: the G1000 follows the GPS until the CDI is on VLOC (compat 21/11). 737: its CDI is not that one (the toggle does nothing)
        if ((WantApr || wantNav) && sim.Profile.Autopilot != AutopilotKind.Boeing737Mcp && sim.Read(LessonVar.GpsDrivesNav1) != 0) Send(LessonCommand.GpsDrivesNav1, 0);
        if (WantApr != simApr) Press("APR", 2);
        else if (wantNav != simNav && !WantApr && !Boeing737VorLocWaits(wantNav, simNav)) Press("NAV", 1);
        else if (!WantApr && !wantNav)
        {
            if (wantHdg && !simHdg) Send(LessonCommand.ApHeadingHold, 1);
            if (!wantHdg && simHdg) Send(LessonCommand.ApHeadingHold, 0); // ROL = wings level
        }

        if (WantApr) return;                 // glide slope from APR
        var altLocked = sim.Read(LessonVar.ApAltitudeLock) != 0;
        if (!AltitudeHold)
        {
            // attitude hold: the KAP140 VS mode keeps the vertical speed it had when engaged
            if (altLocked) Send(LessonCommand.ApAltitudeHold, 0);
            return;
        }
        var error = Altitude - sim.Read(LessonVar.IndicatedAltitudeFeet);
        // 737 (ATP 1, 02/12): after a 1,500 fpm descent ALT HOLD settles 50-80 ft off and the app went back to V/S every
        // 10 s (ALT/VS hunting, the A/T hunting with it). The MCP window has the target (FCC_ALTITUDE_SEL): the MAX
        // captures it by itself; the app leaves ALT HOLD alone within 300 ft and captures from 150 ft.
        var boeing = sim.Profile.Autopilot == AutopilotKind.Boeing737Mcp;
        if (boeing && Math.Abs(sim.Read(LessonVar.ApAltitudeTarget) - Altitude) > 50) Send(LessonCommand.ApAltitudeTarget, Altitude);
        if (boeing && altLocked && Math.Abs(error) <= 300) return;
        if (Math.Abs(error) > (boeing ? 150 : CaptureFeet))
        {
            var rate = (VerticalSpeed == 0 ? DefaultClimbFpm : Math.Max(Math.Abs(VerticalSpeed), 100)) * Math.Sign(error);
            if (Math.Abs(sim.Read(LessonVar.ApVerticalSpeedTarget) - rate) > 50) Send(LessonCommand.ApVerticalSpeedTarget, rate);
            if (altLocked || sim.Read(LessonVar.ApVerticalSpeedHold) == 0) Send(LessonCommand.ApVerticalSpeedHold, 1);
        }
        else if (!altLocked)
        {
            Send(LessonCommand.ApAltitudeTarget, Altitude);
            Send(LessonCommand.ApAltitudeHold, 1);
        }
    }

    // ---------------------------------------------------------------- app roll (aileron axis)

    private void RollStep(double dt)
    {
        var bank = sim.Read(LessonVar.BankDegrees);
        if (!_softRoll)
        {
            _softRoll = true;
            _prevBank = bank;
            _navIntegral = 0;
        }
        var rollRate = (bank - _prevBank) / dt;
        _prevBank = bank;

        double bankTarget = 0;
        if (NavHold || WantApr)
        {
            // fly the NAV1 needle: course (localizer or OBS) corrected by the deviation (CDI right = course to the right)
            var cdi = Math.Clamp(sim.Read(LessonVar.Nav1Cdi) / 127.0, -1, 1);
            var course = sim.Read(LessonVar.Nav1HasLocalizer) != 0 ? sim.Read(LessonVar.Nav1LocalizerCourse) : sim.Read(LessonVar.Nav1Obs);
            _navIntegral = Math.Clamp(_navIntegral + cdi * dt * 0.5, -10, 10);
            var wanted = Normalize360(course + Math.Clamp(cdi * 30 + _navIntegral, -30, 30));
            bankTarget = Math.Clamp(Normalize(wanted - MagneticHeading()), -15, 15);
        }
        else if (HeadingHold)
        {
            bankTarget = Math.Clamp(Normalize(ToSimMagnetic(Heading) - MagneticHeading()), -20, 20);
        }
        else if (_attitudeHeading is { } level)
        {
            bankTarget = Math.Clamp(Normalize(level - MagneticHeading()), -5, 5); // wings level, gently back on the heading
        }
        // aileron command, right roll positive
        var command = Math.Clamp(0.020 * (bankTarget - bank) - 0.015 * rollRate, -0.5, 0.5); // stiffer after Student 1 (17/11): bank was within 10 deg
        Send(LessonCommand.AileronAxis, Math.Round(command, 3), quiet: true);
    }

    // ---------------------------------------------------------------- app pitch (elevator trim)

    private void PitchStep(double dt)
    {
        var pitch = sim.Read(LessonVar.PitchDegrees);
        var bank = sim.Read(LessonVar.BankDegrees);
        if (!_softPitch)
        {
            _softPitch = true;
            _trimEngaged = sim.Read(LessonVar.ElevatorTrim);
            _trimIntegral = _trimEngaged;
            _prevPitch = pitch;
            _pitchTarget = pitch;
        }
        var pitchRate = (pitch - _prevPitch) / dt;
        _prevPitch = pitch;

        // Turns need more lift: nose-up trim in proportion to the load factor (45 deg bank about +0.12)
        var bankRad = Math.Min(Math.Abs(bank), 60) * Math.PI / 180;
        var turn = 0.30 * (1 / Math.Cos(bankRad) - 1);
        // Stall protection (FSX's autopilot did not pull a slow airplane into a stall either):
        // below 65 kt or with the stall horn the integral bleeds toward the engagement trim and nothing pulls
        var slow = sim.Read(LessonVar.IndicatedAirspeedKnots) < 65 || sim.Read(LessonVar.StallWarning) != 0;
        var beyondLimits = Math.Abs(bank) > 60;  // no level flight possible: do not wind up chasing it

        double trim;
        if (AltitudeHold)
        {
            var vsTarget = Math.Clamp((Altitude - sim.Read(LessonVar.IndicatedAltitudeFeet)) * 5, -600, 600);
            var vsError = vsTarget - sim.Read(LessonVar.VerticalSpeedFpm);
            if (slow) _trimIntegral -= Math.Sign(_trimIntegral - _trimEngaged) * Math.Min(Math.Abs(_trimIntegral - _trimEngaged), 0.2 * dt);
            else if (!beyondLimits) _trimIntegral += 0.00006 * vsError * dt;
            trim = _trimIntegral + (slow ? 0 : 0.00012 * vsError + turn) - 0.006 * pitchRate;
        }
        else
        {
            var pitchError = _pitchTarget - pitch;
            if (!slow && !beyondLimits) _trimIntegral += 0.005 * pitchError * dt;
            trim = _trimIntegral + (slow ? 0 : 0.01 * pitchError + turn) - 0.006 * pitchRate;
        }
        // authority limits around the trim found when engaged (the FSX autopilot could not fly a C172 beyond its limits either)
        _trimIntegral = Math.Clamp(_trimIntegral, _trimEngaged - 0.25, _trimEngaged + 0.35);
        // (a trim read outside -1..1 would make the lower bound exceed the upper one: Math.Clamp throws)
        var engaged = Math.Clamp(_trimEngaged, -1, 1);
        trim = Math.Clamp(trim, Math.Max(-1, engaged - 0.30), Math.Max(Math.Max(-1, engaged - 0.30), Math.Min(1, engaged + 0.45)));
        Send(LessonCommand.ElevatorTrim, Math.Round(trim, 3), quiet: true);
    }

    private double MagneticHeading() =>
        Normalize360(sim.Read(LessonVar.HeadingTrueDegrees) - sim.Read(LessonVar.MagneticVariationDegrees));

    // ---------------------------------------------------------------- commands

    /// <summary>One press per button every 3 s at most (KAP140 buttons toggle). Other autopilots: the K: event
    /// that sets the mode to what the script wants (code 1 = NAV, 2 = APR).</summary>
    private void Press(string button, double code)
    {
        if (_lastPress.TryGetValue(button, out var t) && _now - t < 3) return;
        _lastPress[button] = _now;
        if (Kap140)
        {
            log($"AP: KAP140 {button} button");
            sim.Command(LessonCommand.Kap140Button, code);
            return;
        }
        var apr = code == 2;
        var on = apr ? WantApr : NavHold && !WantApr;
        log($"AP: {button} {(on ? "on" : "off")}");
        sim.Command(apr ? LessonCommand.ApApproachHold : LessonCommand.ApNavHold, on ? 1 : 0);
    }

    /// <summary>The same command with the same value is not repeated within 2 s (unless forced).</summary>
    private void Send(LessonCommand command, double value, bool force = false, bool quiet = false)
    {
        if (!force && _lastSent.TryGetValue(command, out var last) && last.Value == value && _now - last.Time < 2) return;
        _lastSent[command] = (value, _now);
        if (!quiet) log($"AP: {command} {value:0.##}");
        sim.Command(command, value);
    }

    private static double Normalize(double d) => ((d % 360) + 540) % 360 - 180;
    private static double Normalize360(double d) => ((d % 360) + 360) % 360;
}
