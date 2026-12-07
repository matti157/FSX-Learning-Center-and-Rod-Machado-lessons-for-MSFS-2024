using RodMachado.Lessons;

namespace RodMachado.LessonBench;

/// <summary>
/// Rough performance of the three aircraft (only enough for the lesson logic, not a flight model). Power required for
/// level flight is the classic U curve, Preq = Pmin (3/4 Vmp/V + 1/4 (V/Vmp)^3); the climb rate is Kc (P - Preq).
/// C172 calibrated on the FSX lessons (power = (rpm/2700)^2.5): 2400 rpm about 103 kt level (Rod's cruise, 100 ±10),
/// 60 kt level at 2,000 rpm (Student 4: "2,000 rpm to maintain 4,000 feet at 60 knots"), full power about 118 kt,
/// 750 fpm at 74 kt.
/// </summary>
public sealed record Perf(
    double Vmp,           // minimum power speed, kt (clean)
    double Pmin,          // power required at Vmp (0..1)
    double Kc,            // fpm per unit of excess power
    double Vmo,           // speed limit (drag rises beyond)
    double Vstall,        // clean stall, kt
    double StallPerNotch, // stall speed reduction per flap notch
    double Vr,            // rotation
    double FlapDrag,      // Preq factor per flap notch
    double GearDrag,      // Preq factor with the gear down (retractable only)
    double GroundAccel,   // kt/s at full power on the ground
    double AlphaRef, double VRef,   // angle of attack at VRef (pitch = alpha + flight path)
    bool Retractable)
{
    public static Perf For(AircraftProfile p) => p.Id switch
    {
        "BaronG58" => new(110, 0.48, 3270, 210, 75, 4, 85, 0.12, 0.25, 4.5, 2.5, 150, true),
        "B737Max8" => new(210, 0.30, 5350, 340, 135, 4, 150, 0.08, 0.15, 3.0, 2.5, 250, true),
        _ => new(64, 0.467, 1590, 150, 48, 2, 55, 0.12, 0, 3.5, 2.0, 100, false),
    };
}

/// <summary>What the pilot (robot student or autopilot) asks of the aircraft at each step.</summary>
public sealed class PilotInput
{
    public double BankCmd;         // degrees, right positive (air)
    public double VsCmd;           // fpm (air), positive climbs (vertical mode)
    public double SpeedCmd = double.NaN;  // kt: speed mode (pitch for the speed, the climb rate follows the power)
    public bool Rotate;            // on the ground: lift off at Vr
    public double SteerHeadingTrue = double.NaN;  // on the ground
    public bool Brakes;
}

/// <summary>
/// An <see cref="ILessonSim"/> that flies a point-mass aircraft over the FSX world of the lessons. Commands of the lesson
/// runtime (radios, levers, autopilot switches) are stored and read back as MSFS would; the aircraft moves as the
/// <see cref="PilotInput"/> asks (see <see cref="Pilot"/>).
/// </summary>
public sealed class BenchSim : ILessonSim
{
    private readonly BenchWorld _world;
    private readonly Func<double, double, double> _magVar;
    public AircraftProfile Profile { get; }
    public Perf Perf { get; }
    public double Time;              // simulation clock, s
    public double Lat, Lon, AltFt, Ias, Vs, Bank, HeadingTrue;
    public bool OnGround, Crashed, Stall;
    public string CrashReason = "";
    public double Flaps, Gear = 1, ParkingBrake, LandingLights, TaxiLight, PitotHeat, Trim;
    public double[] Throttle = [0, 0], Mixture = [1, 1], Prop = [1, 1], Cowl = [1, 1];
    public bool[] Failed = [false, false];
    public double Nav1Freq, Nav2Freq, Nav1Obs, Nav2Obs, Nav1Standby, AdfFreq, Com1, Xpdr = 1200, Autobrake = 1;
    public readonly Dictionary<LessonVar, double> Ap = [];
    public bool GpsDrivesNav1;
    public readonly List<(double Time, string Text, int Level)> Texts = [];
    public readonly List<(double Time, string Clip)> Clips = [];
    public readonly List<string> Events = [];
    public int DoneFlag = -1;
    public bool PilotThrottleLocked;
    /// <summary>Radio reads of stations out of range in this coverage (ident, distance), for the report.</summary>
    public readonly Dictionary<string, (double FirstTime, double MinDistanceNm, double RangeNm)> OutOfRange = [];

    public BenchSim(BenchWorld world, AircraftProfile profile, Func<double, double, double> magVar)
    {
        _world = world;
        Profile = profile;
        Perf = Perf.For(profile);
        _magVar = magVar;
        if (!Perf.Retractable) Gear = 1;
    }

    public double Ground => _world.GroundElevation(Lat, Lon);
    /// <summary>Where the lesson starts (the test jumps are placed from there, as the instructor does).</summary>
    public double StartLat, StartLon;
    public double Power
    {
        get
        {
            double p = 0;
            for (var e = 0; e < Profile.Engines; e++) p += Running(e) ? PowerOf(Throttle[e]) : 0;
            return p / Profile.Engines;
        }
    }

    /// <summary>Power (0..1) of one engine for a lever: the C172 follows the propeller law on its rpm (P ~ rpm^2.5).</summary>
    public double PowerOf(double throttle) => Profile.Id == "C172" ? Math.Pow((700 + 1950 * Math.Clamp(throttle, 0, 1)) / 2700, 2.5) : Math.Clamp(throttle, 0, 1);

    /// <summary>The lever that gives a power (inverse of <see cref="PowerOf"/>).</summary>
    public double ThrottleFor(double power) => Profile.Id == "C172"
        ? Math.Clamp((2700 * Math.Pow(Math.Clamp(power, 0, 1), 1 / 2.5) - 700) / 1950, 0, 1)
        : Math.Clamp(power, 0, 1);

    private bool Running(int e) => !Failed[e] && (Profile.Jet || Mixture[e] > 0.05);
    public double Tas => Ias * (1 + 0.02 * AltFt / 1000);
    public double MagVar => _magVar(Lat, Lon);
    public double VStall => Perf.Vstall - Perf.StallPerNotch * Flaps;

    /// <summary>Power required for level flight at <paramref name="speed"/> in the present configuration.</summary>
    public double Preq(double speed)
    {
        var vmp = Perf.Vmp - 3 * Flaps;
        var x = Math.Max(speed, 20) / vmp;
        var p = Perf.Pmin * (0.75 / x + 0.25 * x * x * x);
        p *= 1 + Perf.FlapDrag * Flaps + (Perf.Retractable && Gear > 0.5 ? Perf.GearDrag : 0);
        if (speed > Perf.Vmo) p += (speed - Perf.Vmo) * 0.05;
        return p;
    }

    /// <summary>Climb rate the power gives at a speed (negative: descent).</summary>
    public double ClimbRate(double speed, double power) => Perf.Kc * (power - Preq(speed));

    /// <summary>The power that holds <paramref name="speed"/> at <paramref name="vs"/> fpm.</summary>
    /// <summary>The lever (not the power) that holds <paramref name="speed"/> at <paramref name="vs"/> fpm.</summary>
    public double PowerFor(double speed, double vs) => ThrottleFor(Preq(speed) + vs / Perf.Kc);

    /// <summary>Highest climb rate at <paramref name="speed"/> with <paramref name="power"/> (default: the present power).</summary>
    public double ClimbAvailable(double speed, double? power = null) => ClimbRate(speed, power ?? Power);

    /// <summary>Level speed for a power (front side of the curve).</summary>
    public double LevelSpeed(double power)
    {
        double lo = Perf.Vmp - 3 * Flaps, hi = Perf.Vmo + 40;
        if (Preq(lo) > power) return lo;
        for (var i = 0; i < 40; i++) { var mid = (lo + hi) / 2; if (Preq(mid) < power) lo = mid; else hi = mid; }
        return lo;
    }

    public void Step(double dt, PilotInput input)
    {
        Time += dt;
        if (Crashed) { Ias = 0; Vs = 0; return; }
        var ground = Ground;
        if (OnGround)
        {
            var decel = 0.8 + (input.Brakes ? 5 : 0) + (ParkingBrake != 0 ? 8 : 0);
            Ias = Math.Max(0, Ias + (Perf.GroundAccel * Power * (ParkingBrake != 0 ? 0 : 1) - decel) * dt);
            if (!double.IsNaN(input.SteerHeadingTrue) && Ias > 0.5)
            {
                var err = Norm(input.SteerHeadingTrue - HeadingTrue);
                HeadingTrue = Norm360(HeadingTrue + Math.Clamp(err, -15 * dt, 15 * dt));
            }
            Bank = 0;
            Vs = 0;
            AltFt = ground;
            if (input.Rotate && Ias >= Perf.Vr) { OnGround = false; Vs = 300; Events.Add($"{Time:0} liftoff at {Ias:0} kt"); }
        }
        else
        {
            var bankRate = Math.Clamp(input.BankCmd - Bank, -10 * dt, 10 * dt);
            Bank = Math.Clamp(Bank + bankRate, -70, 70);
            Stall = Ias < VStall + 5;
            var bankLoad = 1 / Math.Cos(Math.Min(Math.Abs(Bank), 70) * Math.PI / 180);
            var possible = ClimbRate(Ias, Power) - (bankLoad - 1) * Preq(Ias) * Perf.Kc * 0.5;
            if (!double.IsNaN(input.SpeedCmd))
            {
                // pitch for the speed: the speed goes where the pilot wants, the climb rate is what the power gives
                Ias += Math.Clamp(input.SpeedCmd - Ias, -1.5 * dt, 1.5 * dt);
                Vs += Math.Clamp(possible - Vs, -500 * dt, 500 * dt);
            }
            else
            {
                var vsCmd = input.VsCmd;
                if (Ias < VStall) vsCmd = Math.Min(vsCmd, -800);
                Vs += Math.Clamp(vsCmd - Vs, -800 * dt, 800 * dt);
                // energy: the power not used to climb accelerates the aircraft (526 fpm per kt/s at 100 kt)
                Ias += (possible - Vs) / (5.26 * Math.Max(Tas, 40)) * dt;
            }
            Ias = Math.Max(Ias, 20);
            HeadingTrue = Norm360(HeadingTrue + 1091 * Math.Tan(Bank * Math.PI / 180) / Math.Max(Tas, 40) * dt);
            AltFt += Vs * dt / 60;
            if (AltFt <= ground)
            {
                AltFt = ground;
                var why = Vs < -1000 ? $"touchdown at {Vs:0} fpm" : Math.Abs(Bank) > 20 ? $"touchdown with {Bank:0} deg of bank"
                        : Perf.Retractable && Gear < 0.5 ? "gear up landing" : "";
                OnGround = true;
                Vs = 0;
                Events.Add($"{Time:0} touchdown at {Ias:0} kt {(why == "" ? "" : "(" + why + ")")}");
                if (why != "") { Crashed = true; CrashReason = why; }
            }
        }
        var gs = Tas * dt / 3600;   // nm
        Lat += gs * Math.Cos(HeadingTrue * Math.PI / 180) / 60;
        Lon += gs * Math.Sin(HeadingTrue * Math.PI / 180) / 60 / Math.Cos(Lat * Math.PI / 180);
    }

    // ------------------------------------------------------------------ radios

    private (double Dme, double RadialError, double ToFrom, double Cdi, bool Has, bool Loc, double LocCourse, bool HasGs, double GsError, bool HasDme)
        Nav(double freq, double obs, int radio)
    {
        if (freq <= 0 || _world.Tune(freq, Lat, Lon, adf: false) is not { } tuned) return default;
        var (n, d, missing) = tuned;
        if (missing is not null)
        {
            var key = $"NAV{radio} {missing.Ident} {missing.Freq:0.00}";
            var range = _world.RangeNm(missing);
            // what matters: the script reads a station that FSX received here and MSFS (probably) does not
            if (d <= missing.RangeNm)
                OutOfRange[key] = OutOfRange.TryGetValue(key, out var o) ? (o.FirstTime, Math.Min(o.MinDistanceNm, d), range) : (Time, d, range);
            return default;
        }
        var bearingMag = Norm360(Geo.BearingTrue(Lat, Lon, n.Lat, n.Lon) - n.Declination);
        if (n.Kind == "ILS")
        {
            var course = Norm360(n.LocCourseTrue - n.Declination);
            var dev = Norm(bearingMag - course);
            var cdi = Math.Clamp(dev / 2.5, -1, 1) * 127;
            var hasGs = n.GsPitch > 0;
            var gsDist = Geo.DistanceNm(Lat, Lon, n.GsLat, n.GsLon) * 6076;
            var gsErr = hasGs ? Math.Atan2(AltFt - n.GsAltFt, Math.Max(gsDist, 1)) * 180 / Math.PI - n.GsPitch : 0;
            return (d, dev, 1, cdi, true, true, course, hasGs, gsErr, n.Dme);
        }
        var err = Norm(bearingMag - obs);
        var to = Math.Abs(err) < 90;
        var needle = to ? Math.Clamp(err / 10, -1, 1) * 127 : -Math.Clamp(Norm(err - 180) / 10, -1, 1) * 127;
        return (d, err, to ? 1 : 2, needle, true, false, 0, false, 0, n.Dme);
    }

    // ------------------------------------------------------------------ ILessonSim

    public double Read(LessonVar v)
    {
        switch (v)
        {
            case LessonVar.SimTimeSeconds: return Time;
            case LessonVar.IndicatedAirspeedKnots: return Ias;
            case LessonVar.IndicatedAltitudeFeet: return AltFt;
            case LessonVar.AltitudeAglFeet: return AltFt - Ground;
            case LessonVar.VerticalSpeedFpm: return Vs;
            case LessonVar.PitchDegrees:
                if (OnGround) return 0;
                return Math.Clamp(Perf.AlphaRef * Math.Pow(Perf.VRef / Math.Max(Ias, 30), 2), -2, 16)
                       + Math.Atan2(Vs, Math.Max(Tas, 30) * 101.27) * 180 / Math.PI;
            case LessonVar.BankDegrees: return Bank;
            case LessonVar.HeadingTrueDegrees: case LessonVar.TrackTrueDegrees: return HeadingTrue;
            case LessonVar.MagneticVariationDegrees: return MagVar;
            case LessonVar.Latitude: return Lat;
            case LessonVar.Longitude: return Lon;
            case LessonVar.OnGround: return OnGround ? 1 : 0;
            case LessonVar.StallWarning: return Stall && !OnGround ? 1 : 0;
            case LessonVar.Crashed: return Crashed ? 1 : 0;
            case LessonVar.EngineRpm: case LessonVar.Engine2Rpm: return Rpm(v == LessonVar.EngineRpm ? 0 : 1);
            case LessonVar.ManifoldPressureInHg: case LessonVar.Engine2ManifoldPressureInHg: return Mp(v == LessonVar.ManifoldPressureInHg ? 0 : 1);
            case LessonVar.N1Percent: case LessonVar.Engine2N1Percent: return N1(v == LessonVar.N1Percent ? 0 : 1);
            case LessonVar.Throttle: return Throttle[0];
            case LessonVar.Throttle2: return Throttle[1];
            case LessonVar.Mixture: return Mixture[0];
            case LessonVar.Mixture2: return Mixture[1];
            case LessonVar.Propeller: return Prop[0];
            case LessonVar.Propeller2: return Prop[1];
            case LessonVar.CowlFlaps: return Cowl[0];
            case LessonVar.CowlFlaps2: return Cowl[1];
            case LessonVar.EngineFailed: return Failed[0] ? 1 : 0;
            case LessonVar.Engine2Failed: return Failed[1] ? 1 : 0;
            case LessonVar.FlapsHandleIndex: return Flaps;
            case LessonVar.ElevatorTrim: return Trim;
            case LessonVar.ParkingBrake: return ParkingBrake;
            case LessonVar.GearHandle: return Gear;
            case LessonVar.LandingLights: return LandingLights;
            case LessonVar.TaxiLight: return TaxiLight;
            case LessonVar.PitotHeat: return PitotHeat;
            case LessonVar.Nav1Frequency: return Nav1Freq;
            case LessonVar.Nav2Frequency: return Nav2Freq;
            case LessonVar.Nav1Obs: return Nav1Obs;
            case LessonVar.Nav2Obs: return Nav2Obs;
            case LessonVar.Nav1StandbyFrequency: return Nav1Standby;
            case LessonVar.AdfFrequency: return AdfFreq;
            case LessonVar.Com1Frequency: return Com1;
            case LessonVar.TransponderCode: return Xpdr;
            case LessonVar.AutobrakeSwitch: return Autobrake;
            case LessonVar.GpsDrivesNav1: return GpsDrivesNav1 ? 1 : 0;
            case LessonVar.CameraState: return 2;
            case LessonVar.MarkerBeacon: return OnGround ? 0 : _world.MarkerAt(Lat, Lon, AltFt - Ground);
            case LessonVar.AdfBearing:
                if (AdfFreq <= 0 || _world.Tune(AdfFreq, Lat, Lon, adf: true) is not { OutOfRange: null } ndb) return 0;
                return Norm360(Geo.BearingTrue(Lat, Lon, ndb.Station.Lat, ndb.Station.Lon) - HeadingTrue);
        }
        var nav1 = v is >= LessonVar.Nav1Frequency and <= LessonVar.Nav1LocalizerCourse || v is LessonVar.Nav1HasDme;
        var nav2 = v is >= LessonVar.Nav2Frequency and <= LessonVar.Nav2GlideSlopeError || v is LessonVar.Nav2HasDme or LessonVar.Nav2HasNav;
        if (nav1 || nav2)
        {
            var r = nav1 ? Nav(Nav1Freq, Nav1Obs, 1) : Nav(Nav2Freq, Nav2Obs, 2);
            return v switch
            {
                LessonVar.Nav1Dme or LessonVar.Nav2Dme => r.HasDme ? r.Dme : 0,
                LessonVar.Nav1ToFrom or LessonVar.Nav2ToFrom => r.ToFrom,
                LessonVar.Nav1RadialError or LessonVar.Nav2RadialError => r.RadialError,
                LessonVar.Nav1GlideSlopeError or LessonVar.Nav2GlideSlopeError => r.GsError,
                LessonVar.Nav1Cdi => r.Cdi,
                LessonVar.Nav1HasLocalizer => r.Loc ? 1 : 0,
                LessonVar.Nav1HasNav or LessonVar.Nav2HasNav => r.Has ? 1 : 0,
                LessonVar.Nav1HasGlideSlope => r.HasGs ? 1 : 0,
                LessonVar.Nav1LocalizerCourse => r.LocCourse,
                LessonVar.Nav1HasDme or LessonVar.Nav2HasDme => r.HasDme ? 1 : 0,
                _ => 0,
            };
        }
        return Ap.GetValueOrDefault(v);
    }

    private double Rpm(int e)
    {
        if (e >= Profile.Engines || !Running(e)) return 0;
        if (Profile.Jet) return 0;
        if (Profile.Id == "C172") return 700 + 1950 * Throttle[e];
        return Throttle[e] < 0.1 ? 1100 : 1900 + 800 * Prop[e];
    }

    private double Mp(int e)
    {
        var ambient = 29.92 - AltFt / 1000;
        if (e >= Profile.Engines || !Running(e)) return ambient;
        return 10 + (ambient - 10) * Throttle[e];
    }

    private double N1(int e) => e < Profile.Engines && Running(e) && Profile.Jet ? 21 + 76 * Throttle[e] : 0;

    public void Command(LessonCommand c, double value)
    {
        switch (c)
        {
            case LessonCommand.Nav1Frequency: Nav1Freq = value; break;
            case LessonCommand.Nav2Frequency: Nav2Freq = value; break;
            case LessonCommand.Nav1Obs: Nav1Obs = value; break;
            case LessonCommand.Nav2Obs: Nav2Obs = value; break;
            case LessonCommand.Nav1StandbyFrequency: Nav1Standby = value; break;
            case LessonCommand.AdfFrequency: AdfFreq = value; break;
            case LessonCommand.Com1Frequency: Com1 = value; break;
            case LessonCommand.TransponderCode: Xpdr = value; break;
            case LessonCommand.ElevatorTrim: Trim = value; break;
            case LessonCommand.ParkingBrake: ParkingBrake = value; break;
            case LessonCommand.PilotThrottleLock: PilotThrottleLocked = value != 0; break;
            case LessonCommand.GpsDrivesNav1: GpsDrivesNav1 = value != 0; break;
            case LessonCommand.Throttle: case LessonCommand.Mixture: case LessonCommand.Propeller: case LessonCommand.CowlFlaps:
            case LessonCommand.EngineFailure:
                CommandEngine(c, 0, value); break;
            case LessonCommand.ApMaster: Ap[LessonVar.ApMaster] = value; break;
            case LessonCommand.ApHeadingBug: Ap[LessonVar.ApHeadingBug] = value; break;
            case LessonCommand.ApHeadingHold: Ap[LessonVar.ApHeadingLock] = value; break;
            case LessonCommand.ApAltitudeTarget: Ap[LessonVar.ApAltitudeTarget] = value; break;
            case LessonCommand.ApAltitudeHold: Ap[LessonVar.ApAltitudeLock] = value; if (value != 0) Ap[LessonVar.ApVerticalSpeedHold] = 0; break;
            case LessonCommand.ApVerticalSpeedTarget: Ap[LessonVar.ApVerticalSpeedTarget] = value; break;
            case LessonCommand.ApVerticalSpeedHold: Ap[LessonVar.ApVerticalSpeedHold] = value; if (value != 0) Ap[LessonVar.ApAltitudeLock] = 0; break;
            case LessonCommand.ApWingLeveler: Ap[LessonVar.ApWingLeveler] = value; break;
            case LessonCommand.ApNavHold: Ap[LessonVar.ApNav1Lock] = value; break;
            case LessonCommand.ApApproachHold: Ap[LessonVar.ApApproachHold] = value; Ap[LessonVar.ApGlideSlopeHold] = value; break;
            case LessonCommand.Kap140Button:
                var lv = value == 2 ? LessonVar.ApApproachHold : LessonVar.ApNav1Lock;
                Ap[lv] = Ap.GetValueOrDefault(lv) != 0 ? 0 : 1;
                if (value == 2) Ap[LessonVar.ApGlideSlopeHold] = Ap[lv];
                break;
            case LessonCommand.ApFlightDirector: Ap[LessonVar.ApFlightDirector] = value; break;
            // MSFS (ATP 2, 26/11): the app cannot arm the 737 MAX autothrottle, the pilot can (see the robot)
            case LessonCommand.ApAutothrottleArm: break;
            case LessonCommand.ApAirspeedTarget: Ap[LessonVar.ApAirspeedTarget] = value; break;
            case LessonCommand.ApAirspeedHold: Ap[LessonVar.ApAirspeedHold] = value; break;
            case LessonCommand.SimPause: if (value != 0) Events.Add($"{Time:0} the lesson asked to pause the simulator (ignored)"); break;
        }
    }

    public void CommandEngine(LessonCommand c, int engine, double value)
    {
        for (var e = 0; e < 2; e++)
        {
            if (e != engine && !(engine == 0 && Profile.Engines == 1)) continue;
            switch (c)
            {
                case LessonCommand.Throttle: Throttle[e] = Math.Clamp(value, 0, 1); break;
                case LessonCommand.Mixture: Mixture[e] = value; break;
                case LessonCommand.Propeller: Prop[e] = value; break;
                case LessonCommand.CowlFlaps: Cowl[e] = value; break;
                case LessonCommand.EngineFailure: Failed[e] = value != 0; Events.Add($"{Time:0} engine {e + 1} {(value != 0 ? "failed" : "repaired")}"); break;
            }
        }
    }

    public double ReadEngine(LessonVar v, int engine) => Read(engine <= 0 ? v : EngineVars.Second(v));

    public void PlayClip(string clip) => Clips.Add((Time, clip));
    public void ShowText(string text, int level) { if (!string.IsNullOrWhiteSpace(text)) Texts.Add((Time, text, level)); }
    public void Highlight(string gauge, bool on) { }
    public void LessonEnded(int doneFlag) => DoneFlag = doneFlag;

    public static double Norm(double d) => ((d % 360) + 540) % 360 - 180;
    public static double Norm360(double d) => ((d % 360) + 360) % 360;
}
