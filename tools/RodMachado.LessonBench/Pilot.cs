using System.Text.RegularExpressions;
using RodMachado.Abl;
using RodMachado.Lessons;

namespace RodMachado.LessonBench;

/// <summary>
/// The robot student, plus the autopilot of the simulator. A competent, cooperative student: it flies the targets the
/// script has set for its tolerance checks (nAltitudeTarget, nHeadingTarget, nSpeedTarget, nRollTarget, VS, power,
/// flaps, gear...), follows the needle when the localizer check is on, does what Rod's on-screen instructions say
/// (radios, gear, flaps, cowl flaps, lights, power), presses Ctrl+[ / Ctrl+] where the script waits for them, takes off
/// when asked and lands on the runway of the script (or the nearest one). While the script's autopilot is on, the axes it
/// holds are flown as MSFS would (ideally: no MSFS autopilot quirks).
/// </summary>
public sealed partial class Pilot(BenchSim sim, LessonRunner runner, BenchWorld world, Action<string> log)
{
    public readonly PilotInput Input = new();
    private string _lastText = "";
    private double _lastTextTime = double.NegativeInfinity;
    private readonly Queue<(double At, string What, Action Do)> _pending = new();
    private double _lastKey1 = double.NegativeInfinity, _lastKey2 = double.NegativeInfinity;
    private string _keyState = "";
    private int _keysInState;
    private bool _takeoffRoll, _landed, _gearUpDone, _turnedBack;
    private double _landedAt;
    private double _liftoffAt = double.NegativeInfinity;
    private double _takeoffHeading = double.NaN;
    private Approach? _approach;
    private double? _wingsLevelHeading;
    private readonly HashSet<string> _done = [];
    public string Doing { get; private set; } = "";

    /// <summary>The script state's source (for keys the state waits for).</summary>
    public Func<string, string> StateSource { get; init; } = _ => "";

    /// <summary>A tolerance check the script has started with a delay (fnTolerance(TF_x, ON, delay)): it comes soon.</summary>
    private bool Pending(string flag) =>
        runner.Script.Read(flag) is { } f && runner.Script.Read("nTFStart")?.Object is AblArray timers
        && (int)f.AsNumber is var i && i >= 0 && i < timers.Dimensions[0] && timers[[i]].AsNumber > 0;

    private double? G(string name) => runner.Script.Read(name) is { } v && v.Kind != ValueKind.Object ? v.AsNumber : null;
    private bool B(string name) => runner.Script.Read(name)?.IsTrue ?? false;
    private double ScriptVar => runner.Context.ScriptMagneticVariation();
    private LessonAutopilot Ap => runner.Context.Autopilot;

    public void Update(double dt)
    {
        var now = sim.Time;
        Input.Rotate = false;
        Input.SteerHeadingTrue = double.NaN;
        Texts(now);
        while (_pending.Count > 0 && _pending.Peek().At <= now)
        {
            var (_, what, act) = _pending.Dequeue();
            log($"STUDENT {what}");
            act();
        }
        TrackTargets();
        if (!runner.Started) return;
        Keys(now);
        Discrete();

        var apOn = Ap.Master && !Ap.PilotOwned;
        var apr = apOn && (Ap.ApproachHold || Ap.GlideSlopeHold);
        var apLateral = apOn && (Ap.HeadingHold || Ap.NavHold || apr || Ap.WingLeveler || Ap.AttitudeHold);
        var apVertical = apOn && (Ap.AltitudeHold || apr || Ap.AttitudeHold);

        // "Rod is flying": hands off the controls; what the autopilot does not hold follows the trim (C172) or stays level
        var handsOff = HandsOffText.IsMatch(_lastText) && _approach is null;
        if (handsOff != _handsOff) { _handsOff = handsOff; log(handsOff ? "STUDENT hands off (Rod is flying)" : "STUDENT has the controls"); }

        if (sim.OnGround) { Ground(now); return; }
        if (_takeoffRoll) _liftoffAt = now;
        // retractable gear: up after a positive climb, as any pilot (unless landing)
        if (sim.Perf.Retractable && sim.Gear > 0.5 && _approach is null && now - _liftoffAt < 120 && sim.AltFt - sim.Ground > 150 && sim.Vs > 200 && !_gearUpDone)
        { _gearUpDone = true; sim.Gear = 0; log("STUDENT gear up (positive climb)"); }
        _takeoffRoll = false;
        if (_landed && !sim.OnGround) _landed = false;

        UpdateApproach(apVertical);
        ApproachConfig();

        // ---------------------------------------------------------------- lateral
        double headingTrue;
        int? turnSign = null;
        double maxBank = 25;
        if (apLateral)
        {
            if (apr || Ap.NavHold) headingTrue = NeedleHeading(1);
            else if (Ap.HeadingHold) headingTrue = Ap.Heading + ScriptVar;
            else headingTrue = _wingsLevelHeading ??= sim.HeadingTrue;
            if (!(Ap.WingLeveler || Ap.AttitudeHold) || Ap.HeadingHold || Ap.NavHold || apr) _wingsLevelHeading = null;
            Doing = "AP lateral";
        }
        else if (_handsOff)
        {
            headingTrue = _wingsLevelHeading ??= sim.HeadingTrue;
            Doing = "hands off";
        }
        else
        {
            _wingsLevelHeading = null;
            if (_approach is { } a) headingTrue = a.Heading(sim);
            else if (PlanTrack?.Invoke(StateName) == true) headingTrue = NeedleHeading(1);
            else if (B("bLocalizerCheck") || B("bGlideSlopeCheck")) headingTrue = NeedleHeading((int)(G("nVORSelect") ?? 1));
            else if (G("nHeadingTarget") is { } h && (B("bHeadingCheck") || (HeadingTargetSet(h) && !((_intent.Heading is not null || _intent.Track || _intent.DirectTo is not null) && _intent.At > Changed("nHeadingTarget")))))
                headingTrue = h + ScriptVar;
            else if (_intent.Heading is { } ih && !(ApHeadingIsNewer && PlanTrack is not null)) headingTrue = ih + ScriptVar;
            // checkrides: the script sets AP.Heading to the heading it expects even with the autopilot off
            else if (PlanTrack is not null && _apHeadingAt > double.NegativeInfinity) headingTrue = Ap.Heading + ScriptVar;
            else if (_intent.Track) headingTrue = NeedleHeading((int)(G("nVORSelect") ?? 1));
            else if (_intent.DirectTo is { } place && world.Airport(place) is { } apt) headingTrue = Geo.BearingTrue(sim.Lat, sim.Lon, apt.Lat, apt.Lon);
            else headingTrue = _holdHeading ??= sim.HeadingTrue;
            if (headingTrue != _holdHeading) _holdHeading = null;
            if (!B("bRollCheck") && _intent.Bank is { } ib)
            {
                maxBank = Math.Abs(ib);
                turnSign = Math.Sign(ib);
            }
            if (B("bRollCheck") && G("nRollTarget") is { } roll && Math.Abs(roll) >= 10)
            {
                maxBank = Math.Abs(roll);
                turnSign = Math.Sign(roll);
            }
        }
        var err = BenchSim.Norm(headingTrue - sim.HeadingTrue);
        var bank = Math.Clamp(err * 1.5, -maxBank, maxBank);
        if (turnSign is { } s && (B("bRollCheck") || _intent.Bank is not null) && !(B("bHeadingCheck") && Math.Abs(err) < 3 && G("nRollTarget") is var r && Math.Abs(r ?? 0) < 10))
        {
            // a turn flown at the bank the script checks, rolled out on the heading once the turn is under way
            _turned += Math.Abs(BenchSim.Norm(sim.HeadingTrue - _lastHeading));
            if (!(_turned > 30 && Math.Abs(err) < 10 && headingTrue != _holdHeading)) bank = s * maxBank;
        }
        else _turned = 0;
        _lastHeading = sim.HeadingTrue;
        // a 360 (or 720) turn Rod asked for: at the bank, all the way round, then wings level on the entry heading
        if (_maneuver is { } mv && !apLateral && !_handsOff && (mv.Turned > 0 || runner.Context.Sound.Current is null && runner.Context.Sound.RemainingSeconds < 0.5))
        {
            if (mv.Turned == 0 && mv.LastHeading == mv.EntryHeading && !mv.Started) { mv.Started = true; mv.EntryHeading = mv.LastHeading = sim.HeadingTrue; log("STUDENT Rod has finished: turn starts"); }
            mv.Turned += Math.Abs(BenchSim.Norm(sim.HeadingTrue - mv.LastHeading));
            mv.LastHeading = sim.HeadingTrue;
            var lead = Math.Abs(mv.Bank) / 2;   // roll out half the bank before the heading
            if (mv.Turned < mv.Degrees - lead) { bank = mv.Bank; Doing = $"{mv.Degrees:0}-degree turn, {mv.Turned:0} done"; }
            else
            {
                var back = BenchSim.Norm(mv.EntryHeading - sim.HeadingTrue);
                bank = Math.Clamp(back * 1.5, -25, 25);
                if (Math.Abs(back) < 3 && Math.Abs(sim.Bank) < 3) { log($"STUDENT {mv.Degrees:0}-degree turn done"); _maneuver = null; _holdHeading = mv.EntryHeading; }
            }
        }
        Input.BankCmd = bank;

        // ---------------------------------------------------------------- vertical and power
        VerticalAndPower(apOn, apVertical, apr);
    }

    /// <summary>
    /// The power the script allows: null when free, else the throttle window of the active power check (70 % of the
    /// tolerance, to stay inside it), or the lever as it is when the script holds the throttle.
    /// </summary>
    private (double Lo, double Hi, string Why)? PowerWindow()
    {
        if (runner.PilotThrottleLocked || (G("nThrottleHold") ?? 0) != 0) return (sim.Throttle[0], sim.Throttle[0], "Rod holds the throttle");
        (double, double, string) W(double target, double min, double max, Func<double, double> toThrottle, string why) =>
            (Math.Clamp(toThrottle(target + 0.7 * min), 0, 1), Math.Clamp(toThrottle(target + 0.7 * max), 0, 1), why);
        double Tol(string n) => G(n) ?? 0;
        // a power target the script has just set: the check follows in a few seconds, set it now (as told)
        if (AnticipatePower && Pending("TF_MP") && !B("bThrottleCheck") && !B("bN1737Check") && G("nMPTarget") is { } mpSoon && mpSoon > 0 && sim.Profile.Id == "BaronG58")
            return W(mpSoon, Tol("nMPToleranceMin"), Tol("nMPToleranceMax"), x => (x - 10) / (29.92 - sim.AltFt / 1000 - 10), "MP target");
        if (B("bThrottleCheck") && G("nThrottleTarget") is { } t) return W(t, Tol("nThrottleToleranceMin"), Tol("nThrottleToleranceMax"), x => x, "throttle check");
        if (B("bN1737Check") && G("nN1737Target") is { } n1) return W(n1, -2, 2, x => (x - 21) / 76, "N1 check");
        if (B("bMPCheck") && G("nMPTarget") is { } mp) return W(mp, Tol("nMPToleranceMin"), Tol("nMPToleranceMax"), x => (x - 10) / (29.92 - sim.AltFt / 1000 - 10), "MP check");
        if (B("bRPMCheck") && G("nRPMTarget") is { } rpm && sim.Profile.Id == "C172")
            return W(rpm, Tol("nRPMToleranceMin"), Tol("nRPMToleranceMax"), x => (x - 700) / 1950, "RPM check");
        return null;
    }

    private void SetPower(double throttle, (double Lo, double Hi, string Why)? window)
    {
        if (window is { } w) throttle = Math.Clamp(throttle, Math.Min(w.Lo, w.Hi), Math.Max(w.Lo, w.Hi));
        if (window is { Why: "Rod holds the throttle" }) return;
        throttle = Math.Clamp(throttle, 0, 1);
        if (Math.Abs(throttle - sim.Throttle[0]) > 0.005)
            for (var e = 0; e < sim.Profile.Engines; e++) sim.Throttle[e] = throttle;
    }

    private double _levelTrim = 0.075;

    private void VerticalAndPower(bool apOn, bool apVertical, bool apr)
    {
        if (Ap.Mode.StartsWith("app pitch")) _levelTrim = sim.Trim;
        Input.SpeedCmd = double.NaN;
        var window = PowerWindow();
        if ((B("bRPMCheck") || AnticipatePower && Pending("TF_RPM")) && G("nRPMTarget") is { } r2 && r2 > 0 && sim.Profile.Id == "BaronG58")
            for (var e = 0; e < sim.Profile.Engines; e++) sim.Prop[e] = Math.Clamp((r2 - 1900) / 800, 0, 1);
        // the script's target when its check is on (the patches change the checks, not Rod's texts), else the newest
        var speedTarget = G("nSpeedTarget") is { } st && st > 0 && (B("bSpeedCheck") || !(_intent.Speed is not null && _intent.At > Changed("nSpeedTarget"))) ? st : _intent.Speed;
        // the chart's altitudes for this state (copione of the lesson), before the script's own target
        var plan = PlanAltitude?.Invoke(StateName);
        var altTarget = plan is not null ? plan : G("nAltitudeTarget") is { } at && at > 0 && (B("bAltitudeCheck") || !(_intent.Altitude is not null && _intent.At > Changed("nAltitudeTarget"))) ? at : _intent.Altitude;
        if (_intent.Stall && !_handsOff && !apVertical)
        {
            // "raise the nose until you stall": slower and slower, power as it is
            Input.SpeedCmd = sim.Stall ? sim.Ias - 2 : Math.Max(sim.VStall - 4, sim.Ias - 1.5);
            Doing = "stalling";
            return;
        }
        double vs;
        string how;
        var allFailed = Enumerable.Range(0, sim.Profile.Engines).All(e => sim.Failed[e]);
        if (allFailed && !apVertical)
        {
            // no engine: best glide speed, the pitch keeps it; slower only on the last part of the approach
            var near = _approach is { } ga && Geo.DistanceNm(sim.Lat, sim.Lon, ga.AimLat, ga.AimLon) < 1.2;
            Input.SpeedCmd = near ? Math.Max(sim.VStall + 15, Vy - 15) : Vy;
            Doing = "gliding";
            return;
        }
        if (apVertical)
        {
            vs = apr ? GlideslopeVs(1)
               : Ap.AltitudeHold ? ToAltitude(Ap.Altitude, Ap.VerticalSpeed != 0 ? Math.Abs(Ap.VerticalSpeed) : sim.Profile.DefaultClimbFpm)
               : sim.Vs;
            how = "AP vertical";
            var speed = apOn && Ap.AirspeedHold && Ap.Airspeed > 0 ? Ap.Airspeed : speedTarget;
            if (!_handsOff && speed is { } apSpeed) SetPower(sim.PowerFor(apSpeed, vs), window);
        }
        else if (_handsOff)
        {
            // the trim the app's pitch mode last held is level flight (it trims for the altitude)
            vs = sim.Profile.Id == "C172" ? VsForPitch(2 + (sim.Trim - _levelTrim) / sim.Profile.FsxTrimToMsfs * 52) : 0;
            how = "hands off";
        }
        else if (_approach is { } a)
        {
            vs = a.VerticalSpeed(sim);
            var appSpeed = B("bSpeedCheck") && speedTarget is { } chk ? chk : a.Speed(sim);
            if (window is not null && sim.PowerFor(appSpeed, vs) is var need && (need < Math.Min(window.Value.Lo, window.Value.Hi) - 0.02 || need > Math.Max(window.Value.Lo, window.Value.Hi) + 0.02))
            {
                // the power is the script's (an idle approach): pitch for the speed, the path follows
                SetPower(need, window);
                Input.SpeedCmd = appSpeed;
                Doing = "approach, pitch for speed";
                return;
            }
            SetPower(sim.PowerFor(appSpeed, vs) + 0.04 * Math.Clamp(appSpeed - sim.Ias, -10, 10), window);
            how = "approach";
        }
        else if ((B("bVertSpeedCheck") && G("nVertSpeedTarget") is { } vst && (vs = vst) == vst)
                 || (B("bPitchCheck") && G("nPitchTarget") is { } pt && (vs = VsForPitch(pt)) == vs)
                 || (B("bGlideSlopeCheck") && (vs = GlideslopeVs((int)(G("nVORSelect") ?? 1))) == vs))
        {
            how = "vertical check";
            if (speedTarget is { } vcSpeed) SetPower(sim.PowerFor(vcSpeed, vs), window);
        }
        else if (B("bSpeedCheck") && speedTarget is { } sp && !(window is { Why: "Rod holds the throttle" } && B("bAltitudeCheck"))
                 && !(altTarget is { } farAlt && B("bAltitudeCheck") && Math.Abs(farAlt - sim.AltFt) > 300)
                 && (!B("bAltitudeCheck") || sim.Ias <= sp + 3))   // too fast with the altitude checked: hold it and slow down
        {
            // pitch for the speed; the power (inside the window the script allows) for the altitude
            Input.SpeedCmd = sp;
            var wantVs = altTarget is { } alt && (B("bAltitudeCheck") || window is not { Why: "Rod holds the throttle" }) ? ToAltitude(alt, plan is not null ? 900 : DefaultRate(alt)) : 0;
            if (!B("bAltitudeCheck") && window is null && altTarget is null) wantVs = sim.Vs;
            SetPower(sim.PowerFor(sp, wantVs), window);
            Doing = "pitch for speed";
            return;
        }
        else if (_intent.Climb && !B("bAltitudeCheck"))
        {
            Input.SpeedCmd = B("bSpeedCheck") && speedTarget is { } cs ? cs : Vy;
            SetPower(1, window);
            Doing = "climb";
            return;
        }
        else if (altTarget is { } alt)
        {
            vs = ToAltitude(alt, plan is not null ? 900 : G("nVertSpeedTarget") is { } v && Math.Abs(v) >= 300 ? Math.Abs(v) : DefaultRate(alt));
            how = "altitude";
            // a climb that the speed does not allow: full power and best climb speed (the pitch keeps the speed)
            if (vs > 300 && !B("bSpeedCheck") && !B("bPitchCheck") && sim.ClimbRate(sim.Ias, window is null ? sim.PowerOf(1) : sim.Power) < vs - 50 && alt - sim.AltFt > 150)
            {
                Input.SpeedCmd = Vy;
                SetPower(1, window);
                Doing = "climb at Vy";
                return;
            }
            if (speedTarget is { } altSpeed)
            {
                // full power at most: the climb rate the speed allows
                if (window is null && vs > 0) vs = Math.Min(vs, Math.Max(0, sim.ClimbRate(altSpeed, sim.PowerOf(1))));
                // steady power for the target, less (more) while too fast (slow)
                SetPower(sim.PowerFor(altSpeed, vs) - 0.03 * Math.Clamp(sim.Ias - altSpeed, -10, 10), window);
            }
            else if (window is not null) SetPower(sim.Throttle[0], window);
            // slowing down (or speeding up) at the altitude inside the power window: its end
            if (B("bSpeedCheck") && speedTarget is { } w && window is { Why: not "Rod holds the throttle" } win)
                SetPower(sim.Ias > w ? Math.Min(win.Lo, win.Hi) : Math.Max(win.Lo, win.Hi), window);
        }
        else { vs = 0; how = "level"; if (window is not null) SetPower(sim.Throttle[0], window); }
        // no speed asked: a sensible speed (250 kt below 10,000 ft in the jet, the cruise of the others)
        if (speedTarget is null && window is null && !apVertical && !_handsOff)
        {
            var cruise = sim.Profile.Jet ? (sim.AltFt < 10000 ? 250 : 290) : sim.Profile.Engines > 1 ? 180 : 105;
            if (sim.Ias > cruise + 5) SetPower(sim.PowerFor(cruise, vs), null);
        }
        // do not climb slower than a safe speed (or the target) with the present power: below it, the climb rate that
        // leaves energy to accelerate at 0.5 kt/s (as a pilot lowers the nose)
        var minSpeed = Math.Max(sim.VStall + 10, speedTarget is { } s2 && !apOn && B("bSpeedCheck") ? s2 - 5 : 0);
        if (!apVertical && !_handsOff)
        {
            // a pitch the script checks may trade speed (1 kt/s) while above the safe speed
            var trade = how == "vertical check" && sim.Ias > Math.Max(minSpeed, Vy - 5) + 5 ? 5.26 * Math.Max(sim.Tas, 40) : 0;
            var cap = sim.ClimbAvailable(Math.Max(sim.Ias, 1)) + trade - 5.26 * Math.Max(sim.Tas, 40) * Math.Clamp(Math.Max(minSpeed, how == "vertical check" ? Vy - 5 : 0) - sim.Ias, 0, 10) * 0.1;
            if (vs > cap) vs = Math.Max(cap, sim.Ias < minSpeed ? -1500 : 0);
        }
        Input.VsCmd = vs;
        Doing = how;
        if (_idleAtFlare && sim.AltFt - sim.Ground < 40)
        {
            _idleAtFlare = false;
            log("STUDENT power idle over the runway");
            for (var e = 0; e < 2; e++) sim.Throttle[e] = 0;
        }
        // flare: whatever the mode, the last feet above the ground are flown gently
        if (!apVertical && sim.AltFt - sim.Ground < 40 && Input.VsCmd < -250) Input.VsCmd = -200;
        // never stall in a commanded climb or descent: below the safe speed the pitch goes to the speed
        if (!apVertical && !_handsOff && sim.Ias < sim.VStall + 6) { Input.SpeedCmd = sim.VStall + 12; Doing = how + " (stall protection)"; }
    }

    private double? _firstHeadingTarget;
    private bool _headingTargetChanged;

    /// <summary>The script has set a heading target of its own (not the initial value of stdvars).</summary>
    private bool _handsOff, _idleAtFlare;
    private double? _holdHeading;
    private double _turned, _lastHeading;

    private sealed class Maneuver
    {
        public double Bank, Degrees, EntryHeading, LastHeading, Turned;
        public bool Started;
    }
    private Maneuver? _maneuver;

    /// <summary>What Rod's latest instruction asks for (the targets the script has not set itself).</summary>
    private sealed record Intent(double At, double? Bank = null, double? Heading = null, double? Altitude = null, double? Speed = null, bool Stall = false, bool Climb = false, bool Track = false, string? DirectTo = null);
    private Intent _intent = new(double.NegativeInfinity);
    private readonly Dictionary<string, (double Value, double At)> _seen = [];

    /// <summary>When the script last changed a global (its first value counts as "never").</summary>
    private double Changed(string name)
    {
        var v = G(name) ?? double.NaN;
        if (!_seen.TryGetValue(name, out var last)) { _seen[name] = (v, double.NegativeInfinity); return double.NegativeInfinity; }
        if (!v.Equals(last.Value)) { _seen[name] = (v, sim.Time); return sim.Time; }
        return last.At;
    }

    private double _apHeadingSeen = double.NaN, _apHeadingAt = double.NegativeInfinity;
    private bool ApHeadingIsNewer => _apHeadingAt > _intent.At;

    private void TrackTargets() {
        foreach (var n in new[] { "nMPTarget", "nRPMTarget" }) Changed(n);
        if (!Ap.Heading.Equals(_apHeadingSeen)) { if (!double.IsNaN(_apHeadingSeen)) _apHeadingAt = sim.Time; _apHeadingSeen = Ap.Heading; } foreach (var n in new[] { "nHeadingTarget", "nSpeedTarget", "nAltitudeTarget", "nOBS1Target", "nOBS2Target" }) Changed(n); }

    private Intent IntentOf(string t, double at)
    {
        double? bank = null, heading = null, altitude = null, speed = null;
        var stall = false;
        Match m;
        if ((m = Regex.Match(t, @"\b(\d{2})[- ]degree (?:steep )?turn to the (left|right)", RegexOptions.IgnoreCase)).Success
            || (m = Regex.Match(t, @"bank (\d{2}) degrees (left|right)", RegexOptions.IgnoreCase)).Success
            || (m = Regex.Match(t, @"steep turn to the (left|right)", RegexOptions.IgnoreCase)).Success)
        {
            var deg = m.Groups.Count > 2 ? Num(m.Groups[1].Value) : 45;
            bank = (m.Groups[^1].Value.Equals("left", StringComparison.OrdinalIgnoreCase) ? -1 : 1) * deg;
        }
        if ((m = Regex.Match(t, @"heading (\d{3})", RegexOptions.IgnoreCase)).Success
            || (m = Regex.Match(t, @"turn (?:left|right) to (\d{3})(?: degrees)?[.;,]", RegexOptions.IgnoreCase)).Success) heading = Num(m.Groups[1].Value) % 360;
        var track = Regex.IsMatch(t, @"(intercept|track|fly|follow)[^.]*\b(radial|course|localizer|needle|VOR|inbound|outbound)\b", RegexOptions.IgnoreCase)
                    && !Regex.IsMatch(t, @"fly outbound on heading|heading \d{3} for", RegexOptions.IgnoreCase);
        if (track) heading = null;
        string? direct = null;
        if ((m = Regex.Match(t, @"(?:direct (?:course )?to|fly to|continue to|navigate to|proceed (?:direct )?to) (Bremerton|Paine|Boeing|Harvey|Cashmere|Olympia|Seattle|Tacoma)", RegexOptions.IgnoreCase)).Success)
            direct = m.Groups[1].Value;
        if ((m = Regex.Match(t, @"(?:climb(?:ing)?(?: to)?|descend(?: to)?|descent to|maintain|level (?:off|out)(?: the airplane)? at) ([\d,]{3,6})(?: feet| ft)?\b", RegexOptions.IgnoreCase)).Success
            && !Regex.IsMatch(t, "should be|start to level|begin to level|start your level", RegexOptions.IgnoreCase))
            altitude = Num(m.Groups[1].Value.Replace(",", ""));
        if ((m = Regex.Match(t, @"(\d{2,3})[- ]knots?", RegexOptions.IgnoreCase)).Success && !Regex.IsMatch(t, @"at \d{2,3} knots,", RegexOptions.IgnoreCase))
            speed = Num(m.Groups[1].Value);
        if (Regex.IsMatch(t, @"until (you|the airplane) stall", RegexOptions.IgnoreCase)) stall = true;
        var climb = altitude is null && Regex.IsMatch(t, @"raise the nose to climb|\bclimb\b(?! to)", RegexOptions.IgnoreCase);
        return new Intent(at, bank, heading, altitude, speed, stall, climb, track, direct);
    }
    private static readonly Regex HandsOffText = new(@"^\s*(Rod is flying|Flight Simulator will control|The examiner is flying)", RegexOptions.IgnoreCase);

    private bool HeadingTargetSet(double h)
    {
        _firstHeadingTarget ??= h;
        if (h != _firstHeadingTarget) _headingTargetChanged = true;
        return _headingTargetChanged;
    }

    /// <summary>Gear down and landing flaps on the approach, as any pilot would (Rod may ask later or never).</summary>
    private void ApproachConfig()
    {
        if (_approach is null) return;
        var d = Geo.DistanceNm(sim.Lat, sim.Lon, _approach.AimLat, _approach.AimLon);
        // gliding without engines: clean until the runway is made
        if (sim.Power < 0.05 && (d > 1.5 || sim.AltFt - _approach.ElevFt > 700)) return;
        if (d < 6 && sim.Perf.Retractable && sim.Gear < 0.5 && !B("bLandingGear737Check")) { sim.Gear = 1; log("STUDENT gear down for the landing"); }
        var landingFlaps = sim.Profile.Jet ? 7 : sim.Profile.FlapNotches - 1;
        if (d < 4 && sim.Flaps < landingFlaps && !B("bFlapsCheck") && !B("bFlaps737Check")) { sim.Flaps = landingFlaps; log($"STUDENT landing flaps {landingFlaps}"); }
    }

    private double _altTarget = double.NaN, _altFrom;

    private double Vy => sim.Profile.Jet ? 250 : sim.Profile.Engines > 1 ? 105 : 74;

    private double DefaultRate(double target) =>
        target > sim.AltFt ? (sim.Profile.Jet ? 2500 : sim.Profile.Engines > 1 ? 1200 : 700)
                           : (sim.Profile.Jet ? 2000 : sim.Profile.Engines > 1 ? 1000 : 500);

    private double ToAltitude(double target, double rate)
    {
        // aim a few feet beyond the target, as a pilot does (the scripts test "at or below the altitude")
        if (target != _altTarget) { _altTarget = target; _altFrom = Math.Sign(target - sim.AltFt); }
        var error = target - sim.AltFt + _altFrom * 15;   // settle 15 ft past the target, on the far side
        return Math.Clamp(error * 4, -rate, rate);
    }

    private double VsForPitch(double pitch)
    {
        var alpha = Math.Clamp(sim.Perf.AlphaRef * Math.Pow(sim.Perf.VRef / Math.Max(sim.Ias, 30), 2), -2, 16);
        return Math.Tan((pitch - alpha) * Math.PI / 180) * sim.Tas * 101.27;
    }

    /// <summary>Heading that flies the needle of NAV <paramref name="radio"/> (VOR course on the OBS, or the localizer).</summary>
    private double NeedleHeading(int radio)
    {
        var nav1 = radio != 2;
        var freq = sim.Read(nav1 ? LessonVar.Nav1Frequency : LessonVar.Nav2Frequency);
        if (world.Tune(freq, sim.Lat, sim.Lon, adf: false) is not { OutOfRange: null } tuned) return sim.HeadingTrue;
        var n = tuned.Station;
        var bearingMag = BenchSim.Norm360(Geo.BearingTrue(sim.Lat, sim.Lon, n.Lat, n.Lon) - n.Declination);
        if (n.Kind == "ILS")
        {
            var course = BenchSim.Norm360(n.LocCourseTrue - n.Declination);
            var dev = BenchSim.Norm(bearingMag - course);
            return BenchSim.Norm360(course + Math.Clamp(dev * 6, -40, 40) + n.Declination);
        }
        var obs = sim.Read(nav1 ? LessonVar.Nav1Obs : LessonVar.Nav2Obs);
        var e = BenchSim.Norm(bearingMag - obs);
        double wanted;
        // near the station the needle is meaningless: hold the course
        if (tuned.DistanceNm < 0.7) wanted = obs;
        else if (Math.Abs(e) < 90) wanted = obs + Math.Clamp(e * 4, -45, 45);
        else wanted = obs - Math.Clamp(BenchSim.Norm(e - 180) * 4, -45, 45);
        return BenchSim.Norm360(wanted + n.Declination);
    }

    private double GlideslopeVs(int radio)
    {
        var freq = sim.Read(radio != 2 ? LessonVar.Nav1Frequency : LessonVar.Nav2Frequency);
        if (world.Tune(freq, sim.Lat, sim.Lon, adf: false) is not { OutOfRange: null, Station.Kind: "ILS" } t || t.Station.GsPitch <= 0)
            return 0;
        var n = t.Station;
        var distFt = Geo.DistanceNm(sim.Lat, sim.Lon, n.GsLat, n.GsLon) * 6076;
        var pathAlt = n.GsAltFt + Math.Tan(n.GsPitch * Math.PI / 180) * distFt;
        var nominal = -Math.Tan(n.GsPitch * Math.PI / 180) * sim.Tas * 101.27;
        // below the glide slope: level until it comes down to us (as an approach is flown)
        return sim.AltFt < pathAlt - 50 ? 0 : Math.Clamp(nominal + (pathAlt - sim.AltFt) * 3, -2500, 500);
    }

    // ------------------------------------------------------------------ ground

    private void Ground(double now)
    {
        Input.BankCmd = 0;
        Input.VsCmd = 0;
        if (_landed && sim.Ias < 1 && _lastTextTime > _landedAt)
        {
            // stopped after a landing: "taxi to the end of the runway and make a 180", then "take off when ready"
            if (Regex.IsMatch(_lastText, @"180[- ]degree turn", RegexOptions.IgnoreCase) && !_turnedBack)
            {
                _turnedBack = true;
                sim.HeadingTrue = BenchSim.Norm360(sim.HeadingTrue + 180);
                log("STUDENT taxis back and turns 180 degrees (taxi not simulated)");
            }
            if (TakeoffWanted()) { _landed = false; _takeoffRoll = false; _gearUpDone = false; log("STUDENT ready for a new takeoff"); }
        }
        if (_landed || _approach is not null)
        {
            if (!_landed) { _landed = true; _landedAt = sim.Time; _turnedBack = false; log($"STUDENT landed: braking to a stop"); _approach = null; }
            Input.Brakes = true;
            if ((G("nThrottleHold") ?? 0) == 0 && !runner.PilotThrottleLocked)
                for (var e = 0; e < sim.Profile.Engines; e++) sim.Throttle[e] = 0;
            return;
        }
        Input.Brakes = false;
        var wantTakeoff = TakeoffWanted();
        if (wantTakeoff && !_takeoffRoll)
        {
            _takeoffRoll = true;
            var rwy = world.NearestRunway(sim.Lat, sim.Lon);
            _takeoffHeading = sim.HeadingTrue;
            if (rwy is not null)
                foreach (var h in new[] { rwy.HeadingTrue, BenchSim.Norm360(rwy.HeadingTrue + 180) })
                    if (Math.Abs(BenchSim.Norm(h - sim.HeadingTrue)) < 30) _takeoffHeading = h;
            log($"STUDENT takeoff roll, heading {_takeoffHeading:000} true");
            if (TakeoffConfig is { } cfg) { cfg(sim); log("STUDENT takeoff configuration of the lesson (copione)"); }
        }
        if (!_takeoffRoll) return;
        if (sim.ParkingBrake != 0) sim.ParkingBrake = 0;
        SetPower(TakeoffN1 is { } n1 ? (n1 - 21) / 76 : 1, PowerWindow());   // full power, unless the script checks a setting (ATP 1: 40 % N1 first)
        Input.SteerHeadingTrue = _takeoffHeading;
        var vr = G("nVr") is { } v && v > 20 ? v : sim.Perf.Vr;
        Input.Rotate = sim.Ias >= Math.Max(vr, sim.Perf.Vr);
        if (Input.Rotate) Input.VsCmd = 500;
    }

    private static readonly Regex TakeoffWords = new(@"take ?off|full (power|throttle)|apply (full )?power|start (your|the) takeoff|begin (your|the) takeoff|rotate", RegexOptions.IgnoreCase);

    private bool TakeoffWanted()
    {
        var held = (G("nThrottleHold") ?? 0) != 0 && sim.Throttle[0] > 0.7;
        if (held) return true;
        var state = runner.State;
        if (Regex.IsMatch(StateName, "take ?off|roll|depart", RegexOptions.IgnoreCase)) return true;
        if (sim.Time - _lastTextTime < 120 && TakeoffWords.IsMatch(_lastText)) return true;
        return (G("nSpeedTarget") ?? 0) >= sim.Perf.Vr && B("bSpeedCheck");
    }

    public string StateName { get; set; } = "";

    /// <summary>Lesson-specific chart altitudes by state (checkrides: the step-downs of the approach), or null.</summary>
    public Func<string, double?>? PlanAltitude { get; init; }

    /// <summary>Lesson-specific states where the NAV1 needle is flown, or null.</summary>
    public Func<string, bool>? PlanTrack { get; init; }

    /// <summary>Set the power the script is about to check (checkrides: the examiner checks from the first second).</summary>
    public bool AnticipatePower { get; init; }

    /// <summary>Copione: configuration and N1 for the takeoff, or null.</summary>
    public Action<BenchSim>? TakeoffConfig { get; init; }
    public double? TakeoffN1 { get; init; }

    // ------------------------------------------------------------------ approach and landing

    private void UpdateApproach(bool apOn)
    {
        if (_approach is not null) return;
        // not right after a takeoff (the scripts turn the runway check on for the takeoff too)
        if (sim.AltFt - sim.Ground < 300 || sim.Time - _liftoffAt < 90) return;
        var reason = "";
        if (B("bRunwayCheck") && (sim.Power > 0.05 || sim.AltFt - sim.Ground < 1500)) reason = "runway check on";
        else if (Regex.IsMatch(StateName, "land|flare|touch|rollout", RegexOptions.IgnoreCase) && !apOn) reason = $"state {StateName}";
        else if (sim.Time - _lastTextTime < 300 && LandWords.IsMatch(_lastText) && !apOn) reason = $"text \"{_lastText}\"";
        else if (!apOn && sim.AltFt - sim.Ground < 700 && sim.Vs < -200 && world.NearestRunway(sim.Lat, sim.Lon) is { } near
                 && Geo.DistanceNm(sim.Lat, sim.Lon, near.Lat, near.Lon) < 3) reason = "descending near a runway";
        if (reason == "") return;
        var a = Approach.Plan(sim, world, runner, _intent.DirectTo is { } d ? world.Airport(d)?.Icao : null);
        if (a is null) return;
        // only a runway ahead, within 25 nm
        if (Geo.DistanceNm(sim.Lat, sim.Lon, a.AimLat, a.AimLon) > 25) return;
        _approach = a;
        log($"STUDENT approach to {a.Name} ({reason})");
    }

    private static readonly Regex LandWords = new(@"\bland\b|\blanding\b(?! gear| light)|touch ?down|flare|on the runway|final approach", RegexOptions.IgnoreCase);

    // ------------------------------------------------------------------ keys, switches, Rod's texts

    private bool _flewAgain;

    private void Keys(double now)
    {
        var src = StateSource(StateName);
        var wants1 = StateName.Equals("CaseWaitForUserKey1", StringComparison.OrdinalIgnoreCase) || src.Contains("bUserKey1", StringComparison.OrdinalIgnoreCase)
                     || (now - _lastTextTime < 60 && Regex.IsMatch(_lastText, @"CTRL\+\[|CTRL\+LEFT BRACKET", RegexOptions.IgnoreCase));
        var wants2 = StateName.Equals("CaseWaitForUserKey2", StringComparison.OrdinalIgnoreCase) || src.Contains("bUserKey2", StringComparison.OrdinalIgnoreCase)
                     || (now - _lastTextTime < 60 && Regex.IsMatch(_lastText, @"CTRL\+\]|CTRL\+RIGHT BRACKET", RegexOptions.IgnoreCase));
        // the runner reads the switches only 30 s after the start; then one press, again after 20 s if still waiting
        if (runner.Context.SimElapsed < 35) return;
        // "fly again" (the retry states of Private 2 and the like): once, to try the retry, then the lesson ends
        var retry = src.Contains("Retry", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(_lastText, "fly again|restart it", RegexOptions.IgnoreCase);
        if (retry && _flewAgain) return;
        if (retry && wants1 && now - _lastKey1 > 20) _flewAgain = true;
        if (StateName != _keyState) { _keyState = StateName; _keysInState = 0; }
        if (_keysInState >= 2) return;   // twice per state at most
        if ((wants1 && now - _lastKey1 > 20 && now - _lastTextTime > 3) || (wants2 && now - _lastKey2 > 20 && now - _lastTextTime > 3)) _keysInState++;
        if (wants1 && now - _lastKey1 > 20 && now - _lastTextTime > 3) { _lastKey1 = now; sim.TaxiLight = 1 - sim.TaxiLight; log("STUDENT Ctrl+[ (taxi light switch)"); }
        if (wants2 && now - _lastKey2 > 20 && now - _lastTextTime > 3) { _lastKey2 = now; sim.PitotHeat = 1 - sim.PitotHeat; log("STUDENT Ctrl+] (pitot heat switch)"); }
    }

    private void Discrete()
    {
        void Set(string what, Func<bool> differs, Action act)
        {
            if (!differs()) return;
            if (_done.Add(what + "@" + Math.Round(sim.Time / 5))) log($"STUDENT {what}");
            act();
        }
        if (B("bFlapsCheck") && G("nFlapsTarget") is { } f) Set($"flaps {f}", () => sim.Flaps != f, () => sim.Flaps = f);
        if (B("bFlaps737Check") && G("nFlaps737Target") is { } f7) Set($"flaps {f7}", () => sim.Flaps != f7, () => sim.Flaps = f7);
        if (B("bLandingGear737Check") && G("bLandingGear737Target") is { } g) Set($"gear {g}", () => sim.Gear != g, () => sim.Gear = g);
        if (B("bParkingBrakeCheck") && G("bParkingBrakeTarget") is { } pb) Set($"parking brake {pb}", () => (sim.ParkingBrake != 0) != (pb != 0), () => sim.ParkingBrake = pb != 0 ? 1 : 0);
        if (B("bLandingLightsCheck") && G("bLandingLightsTarget") is { } ll) Set($"landing lights {ll}", () => (sim.LandingLights != 0) != (ll != 0), () => sim.LandingLights = ll != 0 ? 1 : 0);
        if (B("bCowlFlapsCheck") && G("nCowlFlapsTarget") is { } cf)
            Set($"cowl flaps {cf}", () => Math.Abs(sim.Cowl[0] - cf) > 0.05, () => { sim.Cowl[0] = cf; sim.Cowl[1] = cf; });
        if (B("bPropCheck") && G("nPropTarget") is { } pr)
            Set($"prop {pr}", () => Math.Abs(sim.Prop[0] - pr) > 0.05, () => { sim.Prop[0] = pr; sim.Prop[1] = pr; });
        // the OBS the script expects (its target, also when only set: the student reads it on the chart)
        if (G("nOBS1Target") is { } o1 && (B("bOBS1Check") || Changed("nOBS1Target") > double.NegativeInfinity) && o1 > 0)
            Set($"OBS1 {o1}", () => sim.Nav1Obs != o1, () => sim.Nav1Obs = o1);
        if (G("nOBS2Target") is { } o2 && (B("bOBS2Check") || Changed("nOBS2Target") > double.NegativeInfinity) && o2 > 0)
            Set($"OBS2 {o2}", () => sim.Nav2Obs != o2, () => sim.Nav2Obs = o2);
    }

    private int _textIndex;

    private void Texts(double now)
    {
        for (; _textIndex < sim.Texts.Count; _textIndex++)
        {
            var (time, text, level) = sim.Texts[_textIndex];
            if (level != 0 || text == _lastText) continue;
            _lastText = text;
            _lastTextTime = time;
            // "At 1,100 feet, turn left to heading 100" / "At 75 knots, extend the flaps": later, when it is true
            var at = Regex.Match(text, @"^\s*At ([\d,]+) (feet|ft|knots)(?: AGL)?, (.+)$", RegexOptions.IgnoreCase);
            if (at.Success && !Regex.IsMatch(text, "should be", RegexOptions.IgnoreCase))
            {
                var value = Num(at.Groups[1].Value.Replace(",", ""));
                var feet = !at.Groups[2].Value.StartsWith("k", StringComparison.OrdinalIgnoreCase);
                var climbing = feet ? value > sim.AltFt : value > sim.Ias;
                _conditional = (feet
                    ? () => climbing ? sim.AltFt >= value - 30 : sim.AltFt <= value + 30
                    : () => climbing ? sim.Ias >= value - 2 : sim.Ias <= value + 2, at.Groups[3].Value);
                log($"STUDENT will do \"{at.Groups[3].Value}\" at {value} {(feet ? "ft" : "kt")}");
                continue;
            }
            _conditional = null;
            Understand(text, time, now);
        }
        if (_conditional is { } c && c.When())
        {
            _conditional = null;
            Understand(c.Text, now, now);
        }
    }

    private (Func<bool> When, string Text)? _conditional;

    private void Understand(string text, double time, double now)
    {
        var intent = IntentOf(text, time);
        // what the new text does not say is kept from the previous one (Rod gives one thing at a time), until Rod flies
        if (!HandsOffText.IsMatch(text))
        {
            var lateral = intent.Heading is not null || intent.Track || intent.DirectTo is not null || intent.Bank is not null;
            if (!lateral) intent = intent with { Heading = _intent.Heading, Track = _intent.Track, DirectTo = _intent.DirectTo, Bank = _intent.Bank };
            if (intent.Altitude is null && !intent.Climb) intent = intent with { Altitude = _intent.Altitude, Climb = _intent.Climb };
            if (intent.Speed is null) intent = intent with { Speed = _intent.Speed };
        }
        _intent = intent;
        if (intent != new Intent(time)) log($"STUDENT understands: {intent}");
        if (HandsOffText.IsMatch(text)) _maneuver = null;
        var turn = Regex.Match(text, @"(360|720)[- ]degree (steep )?turn to the (left|right)", RegexOptions.IgnoreCase);
        if (turn.Success)
        {
            var deg = intent.Bank is { } b0 ? Math.Abs(b0) : turn.Groups[2].Success ? 45 : 30;
            _maneuver = new Maneuver
            {
                Bank = (turn.Groups[3].Value.Equals("left", StringComparison.OrdinalIgnoreCase) ? -1 : 1) * deg,
                Degrees = Num(turn.Groups[1].Value), EntryHeading = sim.HeadingTrue, LastHeading = sim.HeadingTrue,
            };
            log($"STUDENT starts a {_maneuver.Degrees:0}-degree turn at {_maneuver.Bank:0} deg");
        }
        // "line up with Runway 19": the approach to that runway end (FSX numbers: the MSFS end closest in direction)
        var rw = Regex.Match(text, @"(?:line up with|land on|turn (?:left |right )?(?:to |onto )?(?:final )?(?:for )?)\s*runway (\d{1,2})", RegexOptions.IgnoreCase);
        if (rw.Success && !sim.OnGround)
        {
            var heading = Num(rw.Groups[1].Value) * 10 + ScriptVar;
            if (Approach.ToRunwayEnd(sim, world, heading) is { } a)
            {
                _approach = a;
                        log($"STUDENT approach to {a.Name} (text \"{text}\")");
            }
        }
        foreach (var (what, act) in Actions(text)) _pending.Enqueue((now + 3, what, act));
    }

    private static readonly int[] Flaps737 = [0, 1, 2, 5, 10, 15, 25, 30, 40];

    private IEnumerable<(string, Action)> Actions(string text)
    {
        var t = text;
        Match m;
        if ((m = Regex.Match(t, @"NAV\s?1\s+Standby\s+to\s+(\d{3}\.\d+)", RegexOptions.IgnoreCase)).Success)
        { var f = Num(m.Groups[1].Value); yield return ($"NAV1 standby {f}", () => sim.Nav1Standby = f); }
        else if ((m = Regex.Match(t, @"NAV\s?1[^.]*?(\d{3}\.\d+)", RegexOptions.IgnoreCase)).Success)
        { var f = Num(m.Groups[1].Value); yield return ($"NAV1 {f}", () => sim.Nav1Freq = f); }
        if ((m = Regex.Match(t, @"NAV\s?2[^.]*?(\d{3}\.\d+)", RegexOptions.IgnoreCase)).Success)
        { var f = Num(m.Groups[1].Value); yield return ($"NAV2 {f}", () => sim.Nav2Freq = f); }
        if ((m = Regex.Match(t, @"OBS[^.\d]*(\d{3})", RegexOptions.IgnoreCase)).Success)
        { var o = Num(m.Groups[1].Value); yield return ($"OBS1 {o}", () => sim.Nav1Obs = o); }
        if ((m = Regex.Match(t, @"(squawk|transponder)[^.\d]*(\d{4})", RegexOptions.IgnoreCase)).Success)
        { var x = Num(m.Groups[2].Value); yield return ($"transponder {x}", () => sim.Xpdr = x); }
        if (Regex.IsMatch(t, @"(lower|extend)( your| the)? (landing )?gear|gear[- ]down|'G' to lower", RegexOptions.IgnoreCase))
            yield return ("gear down", () => sim.Gear = 1);
        if (Regex.IsMatch(t, @"(raise|retract)( your| the)? (landing )?gear|gear up", RegexOptions.IgnoreCase))
            yield return ("gear up", () => sim.Gear = 0);
        if (Regex.IsMatch(t, @"retract (the )?flaps fully|flaps (up|fully)", RegexOptions.IgnoreCase)) yield return ("flaps up", () => sim.Flaps = 0);
        else if ((m = Regex.Match(t, @"flaps (?:to |down to )?(\d+)", RegexOptions.IgnoreCase)).Success)
        {
            var deg = Num(m.Groups[1].Value);
            double idx = sim.Profile.Jet ? Array.FindIndex(Flaps737, x => x >= deg) : sim.Profile.Id == "BaronG58" ? (deg >= 25 ? 2 : 1) : Math.Clamp(Math.Round(deg / 10), 0, 3);
            if (idx < 0) idx = 8;
            yield return ($"flaps {idx} ({deg} deg)", () => sim.Flaps = idx);
        }
        else if (Regex.IsMatch(t, @"flaps (to )?(full|down)|full flaps", RegexOptions.IgnoreCase)) yield return ("flaps full", () => sim.Flaps = sim.Profile.FlapNotches - 1);
        else if (Regex.IsMatch(t, @"flaps to approach", RegexOptions.IgnoreCase)) yield return ("flaps approach", () => sim.Flaps = 1);
        if (Regex.IsMatch(t, @"close cowl flaps", RegexOptions.IgnoreCase)) yield return ("cowl flaps closed", () => { sim.Cowl[0] = 0; sim.Cowl[1] = 0; });
        if (Regex.IsMatch(t, @"open cowl flaps", RegexOptions.IgnoreCase)) yield return ("cowl flaps open", () => { sim.Cowl[0] = 1; sim.Cowl[1] = 1; });
        if (Regex.IsMatch(t, @"landing lights? off", RegexOptions.IgnoreCase)) yield return ("landing lights off", () => sim.LandingLights = 0);
        else if (Regex.IsMatch(t, @"landing lights? on", RegexOptions.IgnoreCase)) yield return ("landing lights on", () => sim.LandingLights = 1);
        if (Regex.IsMatch(t, @"autobrakes? to (\d)", RegexOptions.IgnoreCase))
        { var a = Num(Regex.Match(t, @"autobrakes? to (\d)", RegexOptions.IgnoreCase).Groups[1].Value); yield return ($"autobrake {a}", () => sim.Autobrake = a + 1); }
        if (Regex.IsMatch(t, @"autobrakes? (to )?RTO", RegexOptions.IgnoreCase)) yield return ("autobrake RTO", () => sim.Autobrake = 0);
        if (Regex.IsMatch(t, @"release the parking brake|parking brake off", RegexOptions.IgnoreCase)) yield return ("parking brake off", () => sim.ParkingBrake = 0);
        else if (Regex.IsMatch(t, @"set the parking brake", RegexOptions.IgnoreCase)) yield return ("parking brake on", () => sim.ParkingBrake = 1);
        if (!runner.PilotThrottleLocked)
        {
            if (Regex.IsMatch(t, @"(throttle|power)[^.]*idle|idle power", RegexOptions.IgnoreCase))
            {
                if (Regex.IsMatch(t, @"above the runway|over the (runway|threshold)|cross the threshold|when you|to flare", RegexOptions.IgnoreCase))
                    _idleAtFlare = true;   // later: over the runway
                else yield return ("power idle", () => { for (var e = 0; e < 2; e++) sim.Throttle[e] = 0; });
            }
            if ((m = Regex.Match(t, @"(\d{2,3})\s?% N1", RegexOptions.IgnoreCase)).Success)
            { var n1 = Num(m.Groups[1].Value); yield return ($"N1 {n1}", () => { for (var e = 0; e < 2; e++) sim.Throttle[e] = Math.Clamp((n1 - 21) / 76, 0, 1); }); }
        }
    }

    private static double Num(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>A straight-in approach to a runway: 3 degree path to an aim point 300 m past the threshold.</summary>
public sealed class Approach
{
    public required string Name { get; init; }
    public double ThrLat, ThrLon, AimLat, AimLon, CourseTrue, ElevFt;

    public static Approach? Plan(BenchSim sim, BenchWorld world, LessonRunner runner, string? airport = null)
    {
        // the runway of the script (nPoint 0-3, the runway check) when it lies near, else the nearest MSFS runway
        double cLat = 0, cLon = 0, course = double.NaN, lengthNm = 0.5;
        string name = "";
        if (runner.Script.Read("nPoint")?.Object is AblArray p && p.Dimensions.Length == 2 && p.Dimensions[0] >= 4)
        {
            var pts = Enumerable.Range(0, 4).Select(i => (Lat: p[[i, 0]].AsNumber, Lon: p[[i, 1]].AsNumber)).ToList();
            if (pts.All(q => q.Lat != 0))
            {
                cLat = pts.Average(q => q.Lat); cLon = pts.Average(q => q.Lon);
                // the long side of the polygon
                var sides = Enumerable.Range(0, 4).Select(i => (A: pts[i], B: pts[(i + 1) % 4])).OrderByDescending(s => Geo.DistanceNm(s.A.Lat, s.A.Lon, s.B.Lat, s.B.Lon)).First();
                course = Geo.BearingTrue(sides.A.Lat, sides.A.Lon, sides.B.Lat, sides.B.Lon);
                lengthNm = Geo.DistanceNm(sides.A.Lat, sides.A.Lon, sides.B.Lat, sides.B.Lon);
                name = "the runway of the script (nPoint)";
                if (Geo.DistanceNm(sim.Lat, sim.Lon, cLat, cLon) > 30) course = double.NaN;
                // the MSFS runway under the polygon, when there is one (the polygon can be a pattern area)
                else if (world.NearestRunway(cLat, cLon) is { } under && Geo.DistanceNm(cLat, cLon, under.Lat, under.Lon) < 1)
                {
                    cLat = under.Lat; cLon = under.Lon; course = under.HeadingTrue; lengthNm = under.LengthM / 1852;
                    name = $"{under.Airport} {under.Name} (under the script's polygon)";
                }
            }
        }
        // the runway of the ILS on NAV1: aligned with the localizer, its centerline through the antenna
        if (double.IsNaN(course) && airport is null && world.Tune(sim.Read(LessonVar.Nav1Frequency), sim.Lat, sim.Lon, adf: false) is { OutOfRange: null, Station: { Kind: "ILS" } ils })
        {
            Runway? best = null;
            var bestCross = double.MaxValue;
            foreach (var r in world.Runways)
            {
                if (Geo.DistanceNm(r.Lat, r.Lon, ils.Lat, ils.Lon) > 3) continue;
                var diff = Math.Abs(BenchSim.Norm(r.HeadingTrue - ils.LocCourseTrue));
                if (diff > 5 && diff < 175) continue;
                var b = Geo.BearingTrue(r.Lat, r.Lon, ils.Lat, ils.Lon);
                var cross = Math.Abs(Geo.DistanceNm(r.Lat, r.Lon, ils.Lat, ils.Lon) * Math.Sin((b - r.HeadingTrue) * Math.PI / 180));
                if (cross < bestCross) { bestCross = cross; best = r; }
            }
            if (best is not null)
            {
                cLat = best.Lat; cLon = best.Lon; course = ils.LocCourseTrue; lengthNm = best.LengthM / 1852;
                name = $"{best.Airport} {best.Name} (ILS {ils.Ident})";
            }
        }
        if (double.IsNaN(course))
        {
            var r = airport is not null
                ? world.Runways.Where(x => x.Airport == airport).OrderByDescending(x => x.LengthM).FirstOrDefault() ?? world.NearestRunway(sim.Lat, sim.Lon)
                : world.NearestRunway(sim.Lat, sim.Lon);
            if (r is null) return null;
            cLat = r.Lat; cLon = r.Lon; course = r.HeadingTrue; lengthNm = r.LengthM / 1852; name = $"{r.Airport} {r.Name}";
        }
        // land in the direction closest to where we are coming from (or our heading)
        var fromUs = Geo.BearingTrue(sim.Lat, sim.Lon, cLat, cLon);
        var reference = Geo.DistanceNm(sim.Lat, sim.Lon, cLat, cLon) < 2 ? sim.HeadingTrue : fromUs;
        if (Math.Abs(BenchSim.Norm(course - reference)) > 90) course = BenchSim.Norm360(course + 180);
        var a = new Approach { Name = name, CourseTrue = course, ElevFt = world.GroundElevation(cLat, cLon) };
        (a.ThrLat, a.ThrLon) = Offset(cLat, cLon, course, -lengthNm / 2);
        (a.AimLat, a.AimLon) = Offset(a.ThrLat, a.ThrLon, course, 0.16);
        return a;
    }

    /// <summary>The end of the nearest MSFS runway whose direction is closest to <paramref name="headingTrue"/>.</summary>
    public static Approach? ToRunwayEnd(BenchSim sim, BenchWorld world, double headingTrue)
    {
        var near = world.NearestRunway(sim.Lat, sim.Lon);
        if (near is null || Geo.DistanceNm(sim.Lat, sim.Lon, near.Lat, near.Lon) > 15) return null;
        var best = world.Runways.Where(r => r.Airport == near.Airport)
            .SelectMany(r => new[] { (R: r, C: r.HeadingTrue), (R: r, C: BenchSim.Norm360(r.HeadingTrue + 180)) })
            .OrderBy(x => Math.Abs(BenchSim.Norm(x.C - headingTrue))).First();
        if (Math.Abs(BenchSim.Norm(best.C - headingTrue)) > 30) return null;
        var lengthNm = best.R.LengthM / 1852;
        var a = new Approach { Name = $"{best.R.Airport} {best.R.Name} heading {best.C:000}", CourseTrue = best.C, ElevFt = world.GroundElevation(best.R.Lat, best.R.Lon) };
        (a.ThrLat, a.ThrLon) = Offset(best.R.Lat, best.R.Lon, best.C, -lengthNm / 2);
        (a.AimLat, a.AimLon) = Offset(a.ThrLat, a.ThrLon, best.C, 0.16);
        return a;
    }

    private static (double, double) Offset(double lat, double lon, double course, double nm) =>
        (lat + nm * Math.Cos(course * Math.PI / 180) / 60, lon + nm * Math.Sin(course * Math.PI / 180) / 60 / Math.Cos(lat * Math.PI / 180));

    /// <summary>Distance to the aim point along the course (nm, negative past it) and cross-track (nm, right positive).</summary>
    private (double Along, double Cross) Geometry(BenchSim sim)
    {
        var d = Geo.DistanceNm(sim.Lat, sim.Lon, AimLat, AimLon);
        var b = Geo.BearingTrue(AimLat, AimLon, sim.Lat, sim.Lon);   // from the aim point to us
        var rel = BenchSim.Norm(b - BenchSim.Norm360(CourseTrue + 180));
        return (d * Math.Cos(rel * Math.PI / 180), -d * Math.Sin(rel * Math.PI / 180));
    }

    public double Heading(BenchSim sim)
    {
        var (along, cross) = Geometry(sim);
        if (along > 6)   // fly to a point 6 nm out on the centerline first
        {
            var (iLat, iLon) = Offset(AimLat, AimLon, CourseTrue, -Math.Min(along, 6));
            var direct = Geo.BearingTrue(sim.Lat, sim.Lon, iLat, iLon);
            if (Math.Abs(cross) > 0.5) return direct;
        }
        return BenchSim.Norm360(CourseTrue - Math.Clamp(cross * 300, -40, 40));
    }

    public double VerticalSpeed(BenchSim sim)
    {
        var (along, _) = Geometry(sim);
        var pathAlt = ElevFt + Math.Max(along, 0) * 6076 * Math.Tan(3 * Math.PI / 180);
        var agl = sim.AltFt - ElevFt;
        if (agl < 30) return -150;                                   // flare
        var nominal = -Math.Tan(3 * Math.PI / 180) * sim.Tas * 101.27;
        if (sim.AltFt < pathAlt - 100) return 0;                     // below the path: level
        return Math.Clamp(nominal + (pathAlt - sim.AltFt) * 2, Math.Min(2.2 * nominal, -700), 0);
    }

    public double Speed(BenchSim sim) => (sim.Perf.Vstall - sim.Perf.StallPerNotch * sim.Flaps) * 1.35 + 5;
}
