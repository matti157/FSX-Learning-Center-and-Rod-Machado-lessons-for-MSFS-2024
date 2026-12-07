using RodMachado.Abl;
using RodMachado.FsxAssets.Activities;
using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>
/// Commercial (Baron G58) and ATP (737 MAX 8) lessons: aircraft profiles, engines by index, the autopilot members of the
/// 737 scripts, and every FSX lesson script run against frozen and random flight data (needs FSX_ROOT for the scripts).
/// </summary>
public class MultiEngineLessonsTests
{
    private sealed class Sim(AircraftProfile profile) : ILessonSim
    {
        public double Time;
        public int Clips;
        public Dictionary<LessonVar, double> V { get; } = new()
        {
            [LessonVar.IndicatedAirspeedKnots] = 150, [LessonVar.IndicatedAltitudeFeet] = 8000, [LessonVar.Latitude] = 47.5,
            [LessonVar.Longitude] = -122.3, [LessonVar.EngineRpm] = 2300, [LessonVar.Engine2Rpm] = 2300, [LessonVar.N1Percent] = 60,
            [LessonVar.Engine2N1Percent] = 60, [LessonVar.Throttle] = 0.75, [LessonVar.Nav1ToFrom] = 1, [LessonVar.MagneticVariationDegrees] = 17,
            [LessonVar.AutobrakeSwitch] = 1,
        };
        public List<(LessonCommand Command, int Engine, double Value)> Commands { get; } = [];
        public AircraftProfile Profile { get; } = profile;
        public double Read(LessonVar v) => v == LessonVar.SimTimeSeconds ? Time : V.GetValueOrDefault(v);
        public void Command(LessonCommand command, double value) => Commands.Add((command, 0, value));
        public void CommandEngine(LessonCommand command, int engine, double value) => Commands.Add((command, engine, value));
        public List<string> ClipNames { get; } = [];
        public void PlayClip(string clip) { Clips++; ClipNames.Add(clip); }
        public List<string> Texts { get; } = [];
        public void ShowText(string text, int level) => Texts.Add(text);
        public void Highlight(string gauge, bool on) { }
        public void LessonEnded(int doneFlag) { }
    }

    private static string? FsxRoot() =>
        new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(Path.Combine(p, "lessons")));

    /// <summary>The solo flights (4/12): published with the lessons, a title from the FSX file name, the aircraft of the level.</summary>
    [Fact]
    public void TheSoloFlightsArePublishedWithTheirAircraft()
    {
        Assert.Equal(LessonCatalog.All.Count + 17, LessonCatalog.Published.Count);
        Assert.All(LessonCatalog.Solo, l => Assert.False(l.Scripted));
        Assert.All(LessonCatalog.All, l => Assert.True(l.Scripted));
        Assert.Equal(10, LessonCatalog.Solo.Count(l => l.Profile == AircraftProfile.C172Classic));
        Assert.Equal(3, LessonCatalog.Solo.Count(l => l.Profile == AircraftProfile.BaronG58));
        Assert.Equal(4, LessonCatalog.Solo.Count(l => l.Profile == AircraftProfile.Boeing737Max8));
        Assert.Equal("Solo Flight: Instrument Holding Direct", LessonCatalog.SoloTitle(LessonCatalog.Find("Solo_Instrument_HoldingDirect")!));
        Assert.Equal("Solo Flight: Commercial Engine Failure", LessonCatalog.SoloTitle(LessonCatalog.Find("solo_commercial_enginefailure")!));
        Assert.Equal("Solo Flight: ATP Full ILS", LessonCatalog.SoloTitle(LessonCatalog.Find("Solo_ATP_FullIls")!));
        Assert.Equal(LessonCatalog.Published.Count, LessonCatalog.Published.Select(l => l.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    /// <summary>
    /// A solo flight runs the empty SoloFlight script: no voice, no text, and the autopilot is the pilot's (an autopilot on
    /// at the start stays on: the app autopilot of the lessons would switch off one the script never asked for).
    /// </summary>
    [Fact]
    public void ASoloFlightRunsNoScriptAndLeavesTheAutopilotAlone()
    {
        var sim = new Sim(AircraftProfile.Boeing737Max8);
        sim.V[LessonVar.ApMaster] = 1;
        sim.V[LessonVar.ApHeadingLock] = 1;
        var log = new List<string>();
        var runner = new LessonRunner(SoloFlight.Script, SoloFlight.FileName, new NoIncludes(), sim, _ => 3.0, log.Add, scriptFlies: false);
        for (var i = 0; i < 3000; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
        Assert.True(runner.Started);
        Assert.False(runner.Finished);
        Assert.Empty(runner.Phases);
        Assert.Equal(0, sim.Clips);
        Assert.Empty(sim.Texts);
        Assert.DoesNotContain(sim.Commands, c => c.Command is LessonCommand.ApMaster or LessonCommand.ApHeadingHold or LessonCommand.ApAltitudeHold);
        Assert.Equal("1", runner.State);
        Assert.DoesNotContain(log, l => l.Contains("ERROR"));
    }

    private sealed class NoIncludes : IIncludeResolver
    {
        public (string Text, string Name)? Resolve(string path) => throw new InvalidOperationException($"no include expected: {path}");
    }

    /// <summary>Solo Commercial Engine Failure (FSX armed failures): each engine fails once within its window, on the lesson clock.</summary>
    [Fact]
    public void TheSoloEngineFailuresComeWithinTheirWindows()
    {
        var sim = new Sim(AircraftProfile.BaronG58);
        var runner = new LessonRunner(SoloFlight.Script, SoloFlight.FileName, new NoIncludes(), sim, _ => 3.0, _ => { }, scriptFlies: false);
        var failures = new SoloEngineFailures([(0, 60.0, 180.0), (1, 120.0, 240.0)], _ => { }, new Random(7));
        var failedAt = new Dictionary<int, double>();
        for (var i = 0; i < 3000; i++)
        {
            sim.Time += 0.1;
            runner.Tick(sim.Time);
            failures.Tick(runner.Context);
            foreach (var c in sim.Commands.Where(c => c.Command == LessonCommand.EngineFailure && c.Value == 1))
                failedAt.TryAdd(c.Engine, runner.Context.SimElapsed);
        }
        Assert.InRange(failedAt[0], 60, 180.2);
        Assert.InRange(failedAt[1], 120, 240.2);
        Assert.Equal(2, sim.Commands.Count(c => c.Command == LessonCommand.EngineFailure && c.Value == 1));
        runner.RepairEngines();
        Assert.Equal(2, sim.Commands.Count(c => c.Command == LessonCommand.EngineFailure && c.Value == 0));
    }

    [Fact]
    public void ASoloFlightEndsWithoutEvaluation()
    {
        var o = LessonOutcomes.Build("Solo_Private_SteepTurns", [], false, false, true, 0, 600, LessonDifficulty.Normal, []);
        Assert.Equal("solo", o.Result);
        Assert.Equal("Solo flight", o.Title);
        Assert.Equal("crash", LessonOutcomes.Build("Solo_ATP_Landing", [], false, true, false, 0, 60, LessonDifficulty.Normal, []).Result);
        Assert.NotEmpty(LessonDifferences.For("Solo_Instrument_VOR"));
        Assert.Contains(LessonDifferences.For("Solo_Instrument_VOR"), i => i.Notice.Contains("032"));
        Assert.Contains(LessonDifferences.For("Solo_Private_TrafficPattern"), i => i.Notice.Contains("runway 20"));
    }

    [Fact]
    public void ProfilesOfTheCatalog()
    {
        Assert.All(LessonCatalog.C172, l => Assert.Same(AircraftProfile.C172Classic, l.Profile));
        Assert.All(LessonCatalog.Commercial, l => Assert.Same(AircraftProfile.BaronG58, l.Profile));
        Assert.All(LessonCatalog.Atp, l => Assert.Same(AircraftProfile.Boeing737Max8, l.Profile));
        Assert.Equal(17, LessonCatalog.Solo.Count);
        Assert.NotNull(LessonCatalog.Find("ATP_Checkride"));
        Assert.Same(AircraftProfile.BaronG58, AircraftProfile.ForFsxAircraft("Beech Baron 58"));
        Assert.True(AircraftProfile.Boeing737Max8.MatchesTitle("Boeing 737 MAX 8 BBJ"));
        // the aircraft check of the lesson (LessonSession.CheckAircraft): another aircraft gets a note with these names
        Assert.False(AircraftProfile.BaronG58.MatchesTitle("Cessna 172 Skyhawk Classic Asobo"));
        Assert.True(AircraftProfile.BaronG58.MatchesTitle("Beechcraft Baron G58 Asobo"));
        Assert.Equal("Beechcraft Baron G58", AircraftProfile.BaronG58.MsfsName);
        Assert.Equal("Boeing 737 MAX 8", AircraftProfile.Boeing737Max8.MsfsName);
        // FLAPS_SET over the notches: C172 3 = full (16383), 737 index 3 = flaps 5 (3/8)
        Assert.Equal(16383u, AircraftProfile.C172Classic.FlapsSetValue(3));
        Assert.Equal((uint)Math.Round(3.0 / 8 * 16383), AircraftProfile.Boeing737Max8.FlapsSetValue(3));
        Assert.Equal(8192u, AircraftProfile.BaronG58.FlapsSetValue(1));
    }

    [Fact]
    public void SecondEngineIsReadAndCommandedByIndex()
    {
        var sim = new Sim(AircraftProfile.BaronG58);
        sim.V[LessonVar.Engine2Rpm] = 2100;
        sim.V[LessonVar.Throttle2] = 0.9;
        sim.V[LessonVar.Mixture2] = 1;
        var ctx = new LessonContext(sim, _ => 1.0, _ => { });
        var aircraft = new AircraftObject(ctx);
        Assert.Equal(2, aircraft.Get("NumEngines").AsNumber);
        Assert.Equal(2100, aircraft.Call("Engine", [AblValue.Of(1)]).Obj().Get("RPM").AsNumber);
        Assert.Equal(2300, aircraft.Call("Engine", [AblValue.Of(0)]).Obj().Get("RPM").AsNumber);
        var cockpit = aircraft.Get("Cockpit").Obj();
        var second = cockpit.Call("EngineController", [AblValue.Of(1)]).Obj();
        Assert.Equal(0.9, second.Get("Throttle").AsNumber);
        second.Set("Throttle", AblValue.Of(0.4));
        second.Set("Mixture", AblValue.Of(0));
        cockpit.Call("EngineController", [AblValue.Of(0)]).Obj().Set("Throttle", AblValue.Of(0.5));
        Assert.Contains((LessonCommand.Throttle, 1, 0.4), sim.Commands);
        // FSX's mixture cut-off is a real engine failure in MSFS: the mixture lever does not move
        Assert.Contains((LessonCommand.EngineFailure, 1, 1.0), sim.Commands);
        Assert.DoesNotContain((LessonCommand.Mixture, 1, 0.0), sim.Commands);
        Assert.Contains((LessonCommand.Throttle, 0, 0.5), sim.Commands);

        // the C172 still has one engine: index 1 falls back to it
        var c172 = new AircraftObject(new LessonContext(new Sim(AircraftProfile.C172Classic), _ => 1.0, _ => { }));
        Assert.Equal(1, c172.Get("NumEngines").AsNumber);
        Assert.Equal(2300, c172.Call("Engine", [AblValue.Of(1)]).Obj().Get("RPM").AsNumber);
    }

    [Fact]
    public void Boeing737_SpeedAutothrottleAndFlightDirector()
    {
        // ATP 1: AP.Altitude 8000, AP.Airspeed 250, AP.Heading 190, AP.Master, ArmAutoThrottle, Altitude/Heading/AirspeedHold
        var sim = new Sim(AircraftProfile.Boeing737Max8);
        sim.V[LessonVar.ApMaster] = 1;
        sim.V[LessonVar.IndicatedAltitudeFeet] = 8000;
        sim.V[LessonVar.HeadingTrueDegrees] = 190;   // on the heading Rod set: VOR/LOC is not waiting for a turn
        sim.V[LessonVar.MagneticVariationDegrees] = 0;
        var ap = new LessonAutopilot(sim, _ => { })
        {
            Master = true, HeadingHold = true, Heading = 190, AltitudeHold = true, Altitude = 8000,
            AirspeedHold = true, Airspeed = 250, AutothrottleArmed = true, FlightDirector = false,
        };
        ap.Update(0.1);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.ApAutothrottleArm && c.Value == 1);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.ApAirspeedTarget && c.Value == 250);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.ApAirspeedHold && c.Value == 1);
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.ApFlightDirector); // already off
        Assert.StartsWith("MCP HDG+ALT", ap.Mode);

        // NAV with the K: event, not the KAP140 button; the 737 CDI is not the G1000's (the toggle does nothing there)
        sim.V[LessonVar.GpsDrivesNav1] = 1;
        ap.NavHold = true;
        ap.Update(0.2);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.ApNavHold && c.Value == 1);
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.Kap140Button);
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.GpsDrivesNav1);
    }

    /// <summary>
    /// 737 MAX (ATP 1, 02/12): VOR/LOC armed flies HDG SEL until it captures; the course heading the script sets with
    /// AP.NavHold waits for the capture, so the 737 keeps closing on the course.
    /// </summary>
    [Fact]
    public void Boeing737_TheInterceptHeadingStaysUntilVorLocCaptures()
    {
        var sim = new Sim(AircraftProfile.Boeing737Max8);
        foreach (var (v, value) in new[] { (LessonVar.ApMaster, 1.0), (LessonVar.IndicatedAltitudeFeet, 8000) }) sim.V[v] = value;
        var ap = new LessonAutopilot(sim, _ => { }) { Master = true, HeadingHold = true, Heading = 190, AltitudeHold = true, Altitude = 8000 };
        ap.Update(0.1);
        sim.V[LessonVar.ApHeadingBug] = 190; sim.V[LessonVar.ApHeadingLock] = 1;
        ap.Heading = 161; ap.NavHold = true;
        sim.V[LessonVar.ApNav1Lock] = 1;                                  // VOR/LOC armed: HDG SEL still on
        sim.Commands.Clear();
        for (var t = 0.2; t < 5; t += 0.1) ap.Update(t);
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.ApHeadingBug);
        sim.V[LessonVar.ApHeadingLock] = 0;                               // captured
        for (var t = 5.0; t < 6; t += 0.1) ap.Update(t);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.ApHeadingBug && Math.Abs(c.Value - 161) < 0.5);
    }

    [Fact]
    public void Boeing737_VorLocWaitsForTheEndOfTheTurnToTheInterceptHeading()
    {
        // ATP 1, 02/12 22:35: VOR/LOC pressed halfway through the turn from 090 to 190 captured at once and held 154 true,
        // away from the course; it is pressed when the airplane is on Rod's intercept heading, the bug kept meanwhile
        var sim = new Sim(AircraftProfile.Boeing737Max8);
        foreach (var (v, value) in new[] { (LessonVar.ApMaster, 1.0), (LessonVar.IndicatedAltitudeFeet, 12000), (LessonVar.HeadingTrueDegrees, 107),
                     (LessonVar.MagneticVariationDegrees, 15) })
            sim.V[v] = value;
        var ap = new LessonAutopilot(sim, _ => { }) { Master = true, HeadingHold = true, Heading = 190, AltitudeHold = true, Altitude = 12000 };
        ap.Update(0.1);
        var bug = sim.Commands.Last(c => c.Command == LessonCommand.ApHeadingBug).Value;
        sim.V[LessonVar.ApHeadingBug] = bug; sim.V[LessonVar.ApHeadingLock] = 1;
        ap.Heading = 161; ap.NavHold = true;
        sim.Commands.Clear();
        for (var t = 0.2; t < 10; t += 0.1) ap.Update(t);
        Assert.DoesNotContain(sim.Commands, c => c.Command is LessonCommand.ApNavHold or LessonCommand.ApHeadingBug);
        sim.V[LessonVar.HeadingTrueDegrees] = bug + 15 - 4;                // the turn is over
        for (var t = 10.0; t < 11; t += 0.1) ap.Update(t);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.ApNavHold && c.Value == 1);
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.ApHeadingBug);
    }

    /// <summary>
    /// 737 MAX (02/12): the app can arm the A/T now. As in FSX AP.ArmAutoThrottle is a single write: the app follows the
    /// script's changes until the switch has followed, and never disarms an A/T the pilot armed by hand afterwards.
    /// </summary>
    [Fact]
    public void Boeing737_TheAutothrottleArmedByThePilotIsLeftAlone()
    {
        var sim = new Sim(AircraftProfile.Boeing737Max8);
        var ap = new LessonAutopilot(sim, _ => { }) { AutothrottleArmed = false };
        ap.Update(0.1);
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.ApAutothrottleArm);   // already off
        sim.V[LessonVar.ApAutothrottleArmed] = 1;                                                    // the pilot arms it
        for (var t = 0.2; t < 10; t += 0.1) ap.Update(t);
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.ApAutothrottleArm);
        ap.AutothrottleArmed = true;                                                                 // the script arms it: nothing to do
        ap.Update(10.1);
        ap.AutothrottleArmed = false;                                                                // the script disarms it
        ap.Update(10.2);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.ApAutothrottleArm && c.Value == 0);
        sim.V[LessonVar.ApAutothrottleArmed] = 0;
        ap.Update(10.3);
        sim.Commands.Clear();
        sim.V[LessonVar.ApAutothrottleArmed] = 1;                                                    // armed by hand again
        for (var t = 10.4; t < 20; t += 0.1) ap.Update(t);
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.ApAutothrottleArm);
    }

    /// <summary>
    /// 737 MAX: the throttle lever hold of the scripts (ATP 1 Init: fnThrottle_Hold(0.05)) is commanded once, not at every script
    /// frame, and a jet gets no mixture/propeller commands (the FSX scripts write them with every throttle command).
    /// </summary>
    [Fact]
    public void Boeing737_ThrottleHoldIsNotCommandedAtEveryFrame()
    {
        var sim = new Sim(AircraftProfile.Boeing737Max8);
        var ctx = new LessonContext(sim, _ => 1.0, _ => { });
        var controller = new AircraftObject(ctx).Get("Cockpit").Obj().Call("EngineController", [AblValue.Of(0)]).Obj();

        sim.V[LessonVar.Throttle] = 0;                       // lever at the stop: the hold is commanded
        controller.Set("Throttle", AblValue.Of(0.05));
        controller.Set("Mixture", AblValue.Of(1));
        controller.Set("Prop", AblValue.Of(1));
        Assert.Equal([(LessonCommand.Throttle, 0, 0.05)], sim.Commands);

        sim.Commands.Clear();
        sim.V[LessonVar.Throttle] = 0.044;                   // lever read through the gain: close enough, nothing is sent
        controller.Set("Throttle", AblValue.Of(0.05));
        Assert.Empty(sim.Commands);

        sim.V[LessonVar.Throttle] = 0.30;                    // the student moved the lever: the hold fights back
        controller.Set("Throttle", AblValue.Of(0.05));
        Assert.Single(sim.Commands);
        Assert.Equal(0.885, AircraftProfile.Boeing737Max8.ThrottleLeverGain);
        Assert.Equal(1.0, AircraftProfile.C172Classic.ThrottleLeverGain);
    }

    [Fact]
    public void PhysicalThrottleBeatingTheHoldGetsATipAndTheParkingBrake()
    {
        foreach (var profile in new[] { AircraftProfile.Boeing737Max8, AircraftProfile.BaronG58, AircraftProfile.C172Classic })
        {
            var sim = new Sim(profile);
            sim.V[LessonVar.OnGround] = 1; sim.V[LessonVar.ParkingBrake] = 0; sim.V[LessonVar.IndicatedAirspeedKnots] = 0;
            var ctx = new LessonContext(sim, _ => 1.0, _ => { });
            var controller = new AircraftObject(ctx).Get("Cockpit").Obj().Call("EngineController", [AblValue.Of(0)]).Obj();

            sim.V[LessonVar.Throttle] = 1.0;                 // joystick throttle at full, beating the hold
            for (var t = 0; t <= 3; t++) { ctx.SimElapsed = t; controller.Set("Throttle", AblValue.Of(0.05)); }
            Assert.Empty(sim.Texts);                         // not yet: 3 s of mismatch
            ctx.SimElapsed = 4.2; controller.Set("Throttle", AblValue.Of(0.05));
            Assert.Single(sim.Texts);
            Assert.Contains("pull it to idle (parking brake set)", sim.Texts[0]);
            Assert.Contains(sim.Commands, c => c is { Command: LessonCommand.ParkingBrake, Value: 1 });
            ctx.SimElapsed = 10; controller.Set("Throttle", AblValue.Of(0.05));
            Assert.Single(sim.Texts);                        // at most one tip every 20 s

            sim.Texts.Clear();
            sim.V[LessonVar.Throttle] = 0.05;                // the hold wins: no tip
            for (var t = 30; t <= 40; t++) { ctx.SimElapsed = t; controller.Set("Throttle", AblValue.Of(0.05)); }
            Assert.Empty(sim.Texts);

            // an RPM hold ramps the lever 0.25 a loop and the lever follows one loop later: no tip
            for (var t = 41; t <= 50; t++)
            {
                ctx.SimElapsed = t;
                var v = Math.Min(1, (t - 41) * 0.25);
                controller.Set("Throttle", AblValue.Of(v));
                sim.V[LessonVar.Throttle] = v;
            }
            Assert.Empty(sim.Texts);
        }
    }

    [Fact]
    public void ThePilotsThrottleIsLockedWhileTheScriptHoldsIt()
    {
        if (FsxRoot() is not { } root) return;
        var file = Path.Combine(root, "lessons", "atp", "lesson 1.abl");
        var sim = new Sim(AircraftProfile.Boeing737Max8);
        var runner = new LessonRunner(AblSource.ReadFile(file), Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, _ => { });
        List<double> Locks() => sim.Commands.Where(c => c.Command == LessonCommand.PilotThrottleLock).Select(c => c.Value).ToList();
        for (var i = 0; i < 300; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
        // ATP 1 holds the throttle at 5 % from the start (fnThrottle_Hold(0.05)) until "Advance throttles to 40% N1"
        Assert.Equal([1.0], Locks());
        Assert.True(runner.PilotThrottleLocked);
        runner.Script.Write("nThrottleHold", AblValue.Zero);          // fnThrottle_Manual
        sim.Time += 0.1; runner.Tick(sim.Time);
        Assert.Equal([1.0, 0.0], Locks());
        runner.Script.Write("nThrottleHold", AblValue.Of(1));        // fnThrottle_Hold again
        sim.Time += 0.1; runner.Tick(sim.Time);
        runner.ReleasePilotThrottle();                                // lesson closed
        Assert.Equal([1.0, 0.0, 1.0, 0.0], Locks());
        runner.ReleasePilotThrottle();
        Assert.Equal(4, Locks().Count);
    }

    [Fact]
    public void BaronG58_PutsTheCdiOnVlocBeforeNav()
    {
        // compat 21/11: with the CDI on the GPS the GFC 700 does not engage NAV/APR; on VLOC the K: events do
        var sim = new Sim(AircraftProfile.BaronG58);
        sim.V[LessonVar.ApMaster] = 1;
        sim.V[LessonVar.GpsDrivesNav1] = 1;
        var ap = new LessonAutopilot(sim, _ => { })
        {
            Master = true, HeadingHold = true, AltitudeHold = true, Altitude = 4000, NavHold = true,
        };
        ap.Update(0.1);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.GpsDrivesNav1 && c.Value == 0);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.ApNavHold && c.Value == 1);
        Assert.StartsWith("GFC700", ap.Mode);
    }

    [Fact]
    public void C172_KeepsTheKap140Behaviour()
    {
        var sim = new Sim(AircraftProfile.C172Classic);
        sim.V[LessonVar.ApMaster] = 1;
        var ap = new LessonAutopilot(sim, _ => { })
        {
            Master = true, HeadingHold = true, AltitudeHold = true, Altitude = 8000, NavHold = true, AirspeedHold = true, Airspeed = 100,
        };
        ap.Update(0.1);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.Kap140Button && c.Value == 1);
        Assert.DoesNotContain(sim.Commands, c => c.Command is LessonCommand.ApAirspeedHold or LessonCommand.ApAirspeedTarget
            or LessonCommand.ApAutothrottleArm or LessonCommand.ApNavHold);
        Assert.StartsWith("KAP140", ap.Mode);
    }

    [Fact]
    public void AutobrakeIsSetWhenTheSwitchIsNotOff()
    {
        var sim = new Sim(AircraftProfile.Boeing737Max8);
        var ap = new AircraftObject(new LessonContext(sim, _ => 1.0, _ => { })).Get("Autopilot").Obj();
        sim.V[LessonVar.AutobrakeSwitch] = 0;   // RTO
        Assert.True(ap.Get("AutoBrake").IsTrue);
        sim.V[LessonVar.AutobrakeSwitch] = 1;   // OFF
        Assert.False(ap.Get("AutoBrake").IsTrue);
        sim.V[LessonVar.AutobrakeSwitch] = 4;   // 3
        Assert.True(ap.Get("AutoBrake").IsTrue);
        ap.Set("ArmAutoThrottle", AblValue.Of(true));
        ap.Set("FlightDirectorOn", AblValue.Of(true));
        ap.Set("Airspeed", AblValue.Of(250));
        Assert.Equal(250, ap.Get("Airspeed").AsNumber);
    }

    [Fact]
    public void EveryHintBelongsToALessonOfTheDifferencesTab()
    {
        var used = new HashSet<string>(LessonDifferences.UsedKeys, StringComparer.OrdinalIgnoreCase);
        foreach (var key in LessonHints.AllKeys) Assert.True(used.Contains(key), $"hint not listed in any lesson: {key}");
        foreach (var key in used) Assert.NotNull(LessonHints.Describe(key));
        Assert.All(LessonDifferences.LessonsWithNotices, id => Assert.NotNull(LessonCatalog.Find(id)));
        Assert.Contains(LessonDifferences.For("ATP_Lesson01"), i => i.Notice.Contains("Lower the nose"));
        Assert.Contains(LessonDifferences.For("Commercial_Lesson01"), i => i.Notice.Contains("G1000 NXi"));
        Assert.Contains(LessonDifferences.For("Commercial_Lesson02"), i => i.Notice.Contains("130"));
    }

    [Fact]
    public void CommercialAndAtpLessonsRunWithoutScriptErrors()
    {
        if (FsxRoot() is not { } root) return;
        var errors = new List<string>();
        foreach (var lesson in LessonCatalog.Commercial.Concat(LessonCatalog.Atp))
        {
            var file = Path.Combine(root, "lessons", LessonCatalog.ScriptPath(lesson));
            if (!File.Exists(file)) continue;
            var sim = new Sim(lesson.Profile);
            var log = new List<string>();
            var runner = new LessonRunner(AblSource.ReadFile(file), Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, log.Add);
            for (var i = 0; i < 6000 && !runner.Finished; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
            errors.AddRange(log.Where(l => l.Contains("ERROR")).Select(l => $"{lesson.Id}: {l}"));
            Assert.True(sim.Clips > 0, $"{lesson.Id}: Rod never spoke");
        }
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public void TheTestJumpOfCommercial1GoesOnToTheGps()
    {
        if (FsxRoot() is not { } root) return;
        var lesson = LessonCatalog.Find("Commercial_Lesson01")!;
        var file = Path.Combine(root, "lessons", LessonCatalog.ScriptPath(lesson));
        var jump = LessonTestJump.For(lesson.Id)!;
        var sim = new Sim(lesson.Profile);
        var log = new List<string>();
        var (script, patches) = RodMachado.FsxAssets.Patches.AblPatcher.Apply("comm/lesson 1.abl", AblSource.ReadFile(file));
        Assert.Contains(patches, p => p.Patch.Id == "comm-1-descent-by-distance" && p.Applied);
        var runner = new LessonRunner(script, Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, log.Add);
        void Run(double seconds) { for (var t = 0.0; t < seconds; t += 0.1) { sim.Time += 0.1; runner.Tick(sim.Time); } }
        // the briefing at the start, then the jump: level at 4,000 ft, cruise speed, 25" and 2500 RPM, cowl flaps open
        Run(30);
        foreach (var (v, value) in new[] { (LessonVar.IndicatedAltitudeFeet, 4000.0), (LessonVar.IndicatedAirspeedKnots, 182), (LessonVar.ManifoldPressureInHg, 25),
                     (LessonVar.Engine2ManifoldPressureInHg, 25), (LessonVar.EngineRpm, 2500), (LessonVar.Engine2Rpm, 2500), (LessonVar.CowlFlaps, 1), (LessonVar.CowlFlaps2, 1) })
            sim.V[v] = value;
        sim.ClipNames.Clear();
        runner.JumpTo(jump);
        // MSFS moves the aircraft 37 km a moment later: not a flight reset (26/11 00:32, the lesson ended as a crash)
        (sim.V[LessonVar.Latitude], sim.V[LessonVar.Longitude]) = LessonTestJump.Destination(47.497, -122.758, jump.BearingTrue, jump.DistanceNm);
        Run(40);
        Assert.False(runner.Crashed);
        Assert.False(runner.PilotThrottleLocked);   // CaseInit held the throttle at idle: the pilot flies the jump
        Assert.Contains("C1-85", string.Join(" ", sim.ClipNames));   // 22" and 2300 RPM
        sim.V[LessonVar.ManifoldPressureInHg] = sim.V[LessonVar.Engine2ManifoldPressureInHg] = 22;
        Run(20);
        sim.V[LessonVar.EngineRpm] = sim.V[LessonVar.Engine2Rpm] = 2300;
        Run(30);
        Assert.Contains("C1-86", string.Join(" ", sim.ClipNames));   // close the cowl flaps
        sim.V[LessonVar.CowlFlaps] = sim.V[LessonVar.CowlFlaps2] = 0;
        Run(60);
        Assert.Contains("C1-91", string.Join(" ", sim.ClipNames));   // direct course to Bremerton on the GPS
        Assert.Equal("CaseFinal1_4", runner.Script.Constants.First(c => c.Value.AsString == runner.State && c.Name.StartsWith("Case")).Name);
        // GPS set (Ctrl+[): 150 s later Rod would start the descent anywhere; patched, only within 15 nm of Bremerton
        runner.UserEvent(1);
        Run(200);
        Assert.DoesNotContain("C1-92", string.Join(" ", sim.ClipNames));
        // towards the runway at 182 kt (a jump of the position would be a flight reset)
        var distance = jump.DistanceNm;
        void FlyTo(double nm)
        {
            for (; distance > nm; distance -= 182 / 36000.0)
            {
                (sim.V[LessonVar.Latitude], sim.V[LessonVar.Longitude]) = LessonTestJump.Destination(47.497, -122.758, jump.BearingTrue, distance);
                sim.Time += 0.1;
                runner.Tick(sim.Time);
            }
        }
        FlyTo(15.5);
        Assert.DoesNotContain("C1-92", string.Join(" ", sim.ClipNames));
        FlyTo(14.4);
        Run(3);
        Assert.Contains("C1-92", string.Join(" ", sim.ClipNames));   // lower the nose for the high-speed descent
        Assert.DoesNotContain(log, l => l.Contains("ERROR"));
        Assert.False(runner.Finished);
        // the place of the jump: 30 nm on the extended centerline of runway 20 of Bremerton
        var (lat, lon) = LessonTestJump.Destination(47.4995, -122.7560, jump.BearingTrue, jump.DistanceNm);
        Assert.InRange(lat, 47.91, 47.93);
        Assert.InRange(lon, -122.36, -122.34);
    }

    private static (LessonRunner Runner, Sim Sim, List<string> Log) Start(string root, string lessonId, string patchFile)
    {
        var lesson = LessonCatalog.Find(lessonId)!;
        var file = RodMachado.FsxAssets.FsxInstallation.ResolveCaseInsensitive(Path.Combine(root, "lessons"), LessonCatalog.ScriptPath(lesson))!;
        var sim = new Sim(lesson.Profile);
        var log = new List<string>();
        var (script, _) = RodMachado.FsxAssets.Patches.AblPatcher.Apply(patchFile, AblSource.ReadFile(file));
        return (new LessonRunner(script, Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, log.Add), sim, log);
    }

    private static void Run(LessonRunner runner, Sim sim, double seconds)
    {
        for (var t = 0.0; t < seconds; t += 0.1) { sim.Time += 0.1; runner.Tick(sim.Time); }
    }

    private static string StateName(LessonRunner runner) =>
        runner.Script.Constants.First(c => c.Value.AsString == runner.State && c.Name.StartsWith("Case")).Name;

    private static LessonTestJump To(string state, params (string, double)[] globals) => new(state, "test", 0, 0, 0, 0, 0, globals);

    [Fact]
    public void TheInstrumentCheckrideEndsAfterAFailureInSection1()
    {
        if (FsxRoot() is not { } root) return;
        var (runner, sim, log) = Start(root, "Instrument_Checkride", "instr/Rating Checkride.abl");
        Run(runner, sim, 5);
        runner.JumpTo(To("CaseApp4", ("bFailedElement", 1), ("bParkk", 1)));
        Run(runner, sim, 120);
        Assert.Contains("INSTCR-FAIL", string.Join(" ", sim.ClipNames), StringComparison.OrdinalIgnoreCase);
        Assert.True(runner.Finished, $"still in {StateName(runner)}");   // FSX: stuck in CaseApp5
        Assert.DoesNotContain(log, l => l.Contains("ERROR"));
    }

    [Fact]
    public void TheInstrumentCheckrideGoesOnAfterAGoodSection1()
    {
        if (FsxRoot() is not { } root) return;
        var (runner, sim, _) = Start(root, "Instrument_Checkride", "instr/Rating Checkride.abl");
        Run(runner, sim, 5);
        runner.JumpTo(To("CaseApp4", ("bFailedElement", 0)));
        Run(runner, sim, 60);
        Assert.False(runner.Finished);
        Assert.Contains("instcr-10", string.Join(" ", sim.ClipNames), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Private2FliesAgainAt5000()
    {
        if (FsxRoot() is not { } root) return;
        var (runner, sim, _) = Start(root, "Private_Lesson02", "priv/lesson 2.abl");
        Run(runner, sim, 5);
        sim.V[LessonVar.IndicatedAltitudeFeet] = 5000;
        runner.JumpTo(To("CaseTurn2_4"));
        Run(runner, sim, 5);
        Assert.Equal(5000, runner.Context.Autopilot.Altitude);   // FSX: 3000, and the retry waits for 4,900-5,100
    }

    [Fact]
    public void Atp3DoesNotCheckTheSpeedWhileRodFlies()
    {
        if (FsxRoot() is not { } root) return;
        var (runner, sim, log) = Start(root, "ATP_Lesson03", "atp/lesson 3.abl");
        foreach (var (v, value) in new[] { (LessonVar.IndicatedAltitudeFeet, 18000.0), (LessonVar.IndicatedAirspeedKnots, 270), (LessonVar.HeadingTrueDegrees, 360) })
            sim.V[v] = value;
        var (rodFlies, pilotFlies) = (0.0, 0.0);
        var autothrottleWhileRodTalks = false;   // the thrust held by Rod
        for (var t = 0.0; t < 400 && !runner.Finished; t += 0.1)
        {
            sim.Time += 0.1; runner.Tick(sim.Time);
            if (pilotFlies == 0 && sim.Time > 20)
                autothrottleWhileRodTalks |= runner.PilotThrottleLocked && sim.V[LessonVar.Throttle] is > 0.74 and < 0.76;
            var bSpeed = runner.Script.Read("bSpeedCheck")?.IsTrue ?? false;
            if (pilotFlies == 0 && log.Any(l => l.Contains("Case1stSeg"))) pilotFlies = sim.Time;   // "you have control": autopilot off, manual throttle
            if (pilotFlies == 0 && bSpeed) rodFlies = sim.Time;
        }
        Assert.Equal(0, rodFlies);   // never checked while Rod talks (FSX: 300 +-15 from the first second)
        Assert.True(pilotFlies > 40, $"Rod handed over at {pilotFlies:0} s");
        Assert.True(runner.Script.Read("bSpeedCheck")!.Value.IsTrue);   // checked once the pilot has the airplane
        Assert.Equal(-25, runner.Script.Read("nSpeedToleranceMin")!.Value.AsNumber);
        Assert.True(autothrottleWhileRodTalks);   // Rod holds the levers for about 300 knots (1/12: 336 knots with the levers at 83%)
        Assert.False(runner.PilotThrottleLocked);   // Case1stSeg gives the thrust back
    }

    [Fact]
    public void TheSecondJumpOfAtp2CrossesPaineAt8000AndGoesOnToTheIls()
    {
        // 2/12: crossing Paine at 9,500 ft ended the lesson; the second jump starts 4 nm before the VOR at 8,000
        if (FsxRoot() is not { } root) return;
        var jump = LessonTestJump.Second("ATP_Lesson02")!;
        Assert.Equal("CaseDesc3_1", jump.State);
        var (runner, sim, log) = Start(root, "ATP_Lesson02", "atp/lesson 2.abl");
        Run(runner, sim, 5);
        foreach (var (v, value) in new[] { (LessonVar.IndicatedAltitudeFeet, 8000.0), (LessonVar.IndicatedAirspeedKnots, 250), (LessonVar.Nav1ToFrom, 1),
                     (LessonVar.Nav1Dme, 4.2), (LessonVar.OnGround, 0) })
            sim.V[v] = value;
        sim.ClipNames.Clear();
        runner.JumpTo(jump);
        // 2/12 23:32: the first frames after the jump, altimeter still unwinding from FL280 and NAV1 being tuned (TO/FROM off,
        // DME 0): read as "crossing the VOR more than 500 feet above", the lesson ended
        sim.V[LessonVar.IndicatedAltitudeFeet] = 14113; sim.V[LessonVar.Nav1ToFrom] = 0; sim.V[LessonVar.Nav1Dme] = 0; sim.V[LessonVar.Nav1HasNav] = 0;
        Run(runner, sim, 3);
        sim.V[LessonVar.IndicatedAltitudeFeet] = 8000; sim.V[LessonVar.Nav1ToFrom] = 1; sim.V[LessonVar.Nav1Dme] = 4.2; sim.V[LessonVar.Nav1HasNav] = 1;
        Run(runner, sim, 10);
        Assert.DoesNotContain("a2-51", string.Join(" ", sim.ClipNames));
        Assert.DoesNotContain("a2-50", string.Join(" ", sim.ClipNames));
        sim.V[LessonVar.Nav1ToFrom] = 2; sim.V[LessonVar.Nav1Dme] = 1.3;   // over the VOR, outbound
        Run(runner, sim, 30);
        Assert.Contains("a2-50", string.Join(" ", sim.ClipNames));         // "you're over the VOR now, good job"
        Assert.Contains("a2-55", string.Join(" ", sim.ClipNames));         // CaseTurn1: the ILS into Seattle
        Assert.False(runner.Finished);
        Assert.DoesNotContain(log, l => l.Contains("ERROR"));
    }

    [Fact]
    public void TheSecondJumpOfAtp3CrossesSeattleAt6000AndTurnsToThe326Course()
    {
        // 3/12: a shortcut to just before the Seattle VOR at 6,000 feet
        if (FsxRoot() is not { } root) return;
        var jump = LessonTestJump.Second("ATP_Lesson03")!;
        Assert.Equal("Case1stSeg_5", jump.State);
        Assert.Equal(116.80, jump.Nav1Mhz);
        var (runner, sim, log) = Start(root, "ATP_Lesson03", "atp/lesson 3.abl");
        Run(runner, sim, 5);
        foreach (var (v, value) in new[] { (LessonVar.IndicatedAltitudeFeet, 6000.0), (LessonVar.IndicatedAirspeedKnots, 250), (LessonVar.Nav1ToFrom, 1),
                     (LessonVar.Nav1Dme, 3.9), (LessonVar.Nav1HasNav, 1), (LessonVar.OnGround, 0) })
            sim.V[v] = value;
        sim.ClipNames.Clear();
        runner.JumpTo(jump);
        Run(runner, sim, 15);
        Assert.Empty(sim.ClipNames);
        sim.V[LessonVar.Nav1ToFrom] = 2; sim.V[LessonVar.Nav1Dme] = 0.5;   // over the VOR
        Run(runner, sim, 20);
        var clips = string.Join(" ", sim.ClipNames);
        Assert.Contains("a3-16", clips);                                   // "OK, good job"
        Assert.DoesNotContain("a3-17", clips);                             // "not quite within the parameters of the clearance"
        Assert.Contains("a3-19", clips);                                   // CaseTurn1: left to the 326 course
        // 3/12 00:46: 2,200 ft is checked at NOLLA, not over the VOR ("Descend to 2200 feet" for 40 s ended the lesson)
        Run(runner, sim, 40);
        Assert.DoesNotContain("WarnAltitudeTooHi", string.Join(" ", sim.ClipNames));
        Assert.False(runner.Finished);
        Assert.DoesNotContain(log, l => l.Contains("ERROR"));
    }

    [Fact]
    public void TheThirdJumpOfAtp3TurnsTo085AndWaitsForTheLocalizer()
    {
        // 3/12: a shortcut to just before the turn to 085 (the localizer lost in the turn, 00:52)
        if (FsxRoot() is not { } root) return;
        var jump = LessonTestJump.Number(3, "ATP_Lesson03")!;
        Assert.Equal("CaseTurn2_3", jump.State);
        Assert.Equal(110.90, jump.Nav1Mhz);
        var (runner, sim, log) = Start(root, "ATP_Lesson03", "atp/lesson 3.abl");
        Run(runner, sim, 5);
        foreach (var (v, value) in new[] { (LessonVar.IndicatedAltitudeFeet, 2200.0), (LessonVar.IndicatedAirspeedKnots, 200), (LessonVar.HeadingTrueDegrees, 280),
                     (LessonVar.Nav1Frequency, 110.9), (LessonVar.Nav1Obs, 130), (LessonVar.Nav1HasNav, 1), (LessonVar.Nav1RadialError, -12.6),
                     (LessonVar.Nav1ToFrom, 1), (LessonVar.Nav1Dme, 18.4), (LessonVar.OnGround, 0), (LessonVar.LandingLights, 1) })
            sim.V[v] = value;
        sim.ClipNames.Clear();
        runner.JumpTo(jump);
        Run(runner, sim, 15);
        Assert.DoesNotContain("a3-28", string.Join(" ", sim.ClipNames));
        Run(runner, sim, 20);
        Assert.Contains("a3-28", string.Join(" ", sim.ClipNames));         // "reverse your course and find the localizer"
        sim.V[LessonVar.HeadingTrueDegrees] = 100;                          // heading 085, the localizer lost in the turn
        sim.V[LessonVar.Nav1HasNav] = 0; sim.V[LessonVar.Nav1RadialError] = 0;
        Run(runner, sim, 20);
        Assert.DoesNotContain("a3-30", string.Join(" ", sim.ClipNames));   // no "movement on the CDI" without signal
        sim.V[LessonVar.Nav1HasNav] = 1; sim.V[LessonVar.Nav1RadialError] = -3;   // the needle comes alive
        Run(runner, sim, 5);
        Assert.Contains("a3-30", string.Join(" ", sim.ClipNames));
        Assert.False(runner.Finished);
        Assert.DoesNotContain(log, l => l.Contains("ERROR"));
    }

    [Fact]
    public void TheAtp1JumpSetsTheRunwayOfCaseTakeoff()
    {
        // 2/12: after the jump the landing on the 16L centreline was "off the runway" (nPoint left at 0 by Init)
        if (FsxRoot() is not { } root) return;
        var (runner, sim, _) = Start(root, "ATP_Lesson01", "atp/lesson 1.abl");
        Run(runner, sim, 2);
        runner.JumpTo(LessonTestJump.For("ATP_Lesson01")!);
        var points = (AblArray)runner.Script.Read("nPoint")!.Value.Object!;
        var source = File.ReadAllText(Path.Combine(root, "lessons", "atp", "lesson 1.abl"));
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(source, @"nPoint\[(\d),(LAT|LON)\]\s*=\s*(-?\d+\.\d+)"))
            Assert.Equal(double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture),
                points[[int.Parse(m.Groups[1].Value), m.Groups[2].Value == "LAT" ? 0 : 1]].AsNumber, 6);
    }

    [Theory]
    [InlineData("Student_Lesson03", "student/Lesson 3.abl", "S3-61")]   // the last descent (clips from FS2002)
    [InlineData("Student_Lesson05", "student/Lesson 5.abl", "S5-14")]   // the climb after the takeoff, then S5-15
    [InlineData("Private_Lesson02", "priv/lesson 2.abl", "P2-25")]      // judging of the second turn, then "fly again"
    [InlineData("ATP_Lesson03", "atp/lesson 3.abl", "a3-11")]           // past Olympia: track to Seattle
    public void TheTestJumpsReachTheirPlace(string lessonId, string patchFile, string clip)
    {
        if (FsxRoot() is not { } root) return;
        var jump = LessonTestJump.For(lessonId)!;
        var (runner, sim, log) = Start(root, lessonId, patchFile);
        Run(runner, sim, 5);
        // the airplane as the jump leaves it: in the air at the jump's altitude and speed, climbing attitude after the takeoff,
        // past the VOR (FROM)
        foreach (var (v, value) in new[] { (LessonVar.IndicatedAltitudeFeet, jump.AltFeet), (LessonVar.IndicatedAirspeedKnots, jump.Knots / (1 + 0.02 * jump.AltFeet / 1000)),
                     (LessonVar.AltitudeAglFeet, 150), (LessonVar.PitchDegrees, 10), (LessonVar.Nav1ToFrom, 2), (LessonVar.OnGround, 0) })
            sim.V[v] = value;
        sim.ClipNames.Clear();
        runner.JumpTo(jump);
        Run(runner, sim, 40);
        Assert.False(runner.Crashed);
        Assert.Contains(clip, string.Join(" ", sim.ClipNames), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(log, l => l.Contains("ERROR"));
    }

    [Fact]
    public void TheSecondTestJumpOfCommercial1GoesOnToTheFinal()
    {
        if (FsxRoot() is not { } root) return;
        var lesson = LessonCatalog.Find("Commercial_Lesson01")!;
        var file = Path.Combine(root, "lessons", LessonCatalog.ScriptPath(lesson));
        var jump = LessonTestJump.Second(lesson.Id)!;
        Assert.Equal("CaseFinal2_5", jump.State);
        Assert.True(jump.GearDown);
        var sim = new Sim(lesson.Profile);
        var log = new List<string>();
        var (script, _) = RodMachado.FsxAssets.Patches.AblPatcher.Apply("comm/lesson 1.abl", AblSource.ReadFile(file));
        var runner = new LessonRunner(script, Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, log.Add);
        void Run(double seconds) { for (var t = 0.0; t < seconds; t += 0.1) { sim.Time += 0.1; runner.Tick(sim.Time); } }
        string State() => runner.Script.Constants.First(c => c.Value.AsString == runner.State && c.Name.StartsWith("Case")).Name;
        Run(30);
        // the jump: 1,400 ft, gear down, 15", slowing through 135 kt
        foreach (var (v, value) in new[] { (LessonVar.IndicatedAltitudeFeet, 1400.0), (LessonVar.IndicatedAirspeedKnots, 130), (LessonVar.GearHandle, 1),
                     (LessonVar.ManifoldPressureInHg, 15), (LessonVar.Engine2ManifoldPressureInHg, 15), (LessonVar.EngineRpm, 2500), (LessonVar.Engine2Rpm, 2500) })
            sim.V[v] = value;
        (sim.V[LessonVar.Latitude], sim.V[LessonVar.Longitude]) = LessonTestJump.Destination(47.497, -122.758, jump.BearingTrue, jump.DistanceNm);
        sim.ClipNames.Clear();
        runner.JumpTo(jump);
        Run(30);
        Assert.False(runner.Crashed);
        Assert.False(runner.PilotThrottleLocked);
        Assert.True(sim.ClipNames.Count >= 2, string.Join(" ", sim.ClipNames));   // flaps to approach, then line up with runway 19
        Assert.NotEqual("CaseFinal2_5", State());
        Assert.DoesNotContain(log, l => l.Contains("ERROR"));
        // the place of the jump: 4.5 nm on the extended centerline of runway 20 of Bremerton
        var (lat, lon) = LessonTestJump.Destination(47.4995, -122.7560, jump.BearingTrue, jump.DistanceNm);
        Assert.InRange(lat, 47.55, 47.57);
        Assert.InRange(lon, -122.70, -122.69);
    }

    [Fact]
    public void TheTestJumpOfInstrument1AsksForThe340CourseOutbound()
    {
        if (FsxRoot() is not { } root) return;
        var lesson = LessonCatalog.Find("Instrument_Lesson01")!;
        var file = Path.Combine(root, "lessons", LessonCatalog.ScriptPath(lesson));
        var jump = LessonTestJump.For(lesson.Id)!;
        Assert.Equal("CaseTOD1", jump.State);
        Assert.Equal(340, jump.Obs1);
        Assert.Null(LessonTestJump.Second(lesson.Id));
        var sim = new Sim(lesson.Profile);
        var log = new List<string>();
        var (script, _) = RodMachado.FsxAssets.Patches.AblPatcher.Apply("instr/lesson 1.abl", AblSource.ReadFile(file));
        var runner = new LessonRunner(script, Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, log.Add);
        void Run(double seconds) { for (var t = 0.0; t < seconds; t += 0.1) { sim.Time += 0.1; runner.Tick(sim.Time); } }
        string State() => runner.Script.Constants.First(c => c.Value.AsString == runner.State && c.Name.StartsWith("Case")).Name;
        Run(30);
        foreach (var (v, value) in new[] { (LessonVar.IndicatedAltitudeFeet, 3000.0), (LessonVar.IndicatedAirspeedKnots, 100), (LessonVar.Nav1Obs, 340) })
            sim.V[v] = value;
        sim.ClipNames.Clear();
        runner.JumpTo(jump);
        Run(10);
        Assert.False(runner.Crashed);
        Assert.Contains("I1-22", string.Join(" ", sim.ClipNames));   // intercept and track the 340 course outbound
        Assert.Equal("CaseTOD1_1", State());
        Assert.DoesNotContain(log, l => l.Contains("ERROR"));
        // the place of the jump: just north of Paine (47.9198 -122.2778), east of the 340 radial (360 true)
        var (lat, lon) = LessonTestJump.Destination(47.98886, -122.55710, jump.BearingTrue, jump.DistanceNm);
        Assert.InRange(lat, 47.93, 47.95);
        Assert.InRange(lon, -122.28, -122.265);
    }

    [Fact]
    public void TheTestJumpOfCommercial2ReachesTheBaseTurn()
    {
        if (FsxRoot() is not { } root) return;
        var lesson = LessonCatalog.Find("Commercial_Lesson02")!;
        var file = Path.Combine(root, "lessons", LessonCatalog.ScriptPath(lesson));
        var jump = LessonTestJump.For(lesson.Id)!;
        var sim = new Sim(lesson.Profile);
        var log = new List<string>();
        var (script, _) = RodMachado.FsxAssets.Patches.AblPatcher.Apply("comm/lesson 2.abl", AblSource.ReadFile(file));
        var runner = new LessonRunner(script, Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, log.Add);
        void Run(double seconds) { for (var t = 0.0; t < seconds; t += 0.1) { sim.Time += 0.1; runner.Tick(sim.Time); } }
        var (startLat, startLon) = (47.51475, -120.488156);   // StartCorrections: the threshold of runway 7 of 8S2
        (sim.V[LessonVar.Latitude], sim.V[LessonVar.Longitude]) = (startLat, startLon);
        sim.V[LessonVar.OnGround] = 1;
        sim.V[LessonVar.EngineRpm] = sim.V[LessonVar.Engine2Rpm] = 800;
        Run(20);
        // jump during the briefing (27/11 00:30): MSFS still shows the aircraft on the runway for a moment
        runner.JumpTo(jump);
        Run(0.7);
        // the aircraft as the jump leaves it: downwind at 3,500 ft and 130 kt, gear down, approach flaps
        foreach (var (v, value) in new[] { (LessonVar.IndicatedAltitudeFeet, 3500.0), (LessonVar.IndicatedAirspeedKnots, 130), (LessonVar.HeadingTrueDegrees, jump.HeadingTrue),
                     (LessonVar.GearHandle, 1), (LessonVar.FlapsHandleIndex, 1), (LessonVar.ManifoldPressureInHg, 17), (LessonVar.Engine2ManifoldPressureInHg, 17) })
            sim.V[v] = value;
        sim.V[LessonVar.OnGround] = 0;
        sim.ClipNames.Clear();
        var (lat, lon) = LessonTestJump.Destination(startLat, startLon, jump.BearingTrue, jump.DistanceNm);
        Assert.InRange((lat - startLat) * 60, 1.45, 1.55);   // 1.5 nm north of the runway (left traffic for runway 7)
        // westbound at 130 kt: the threshold goes 20 degrees behind the wing some 25 s later
        var seconds = 0.0;
        for (; seconds < 60 && !string.Join(" ", sim.ClipNames).Contains("C2-34"); seconds += 0.1)
        {
            (lat, lon) = LessonTestJump.Destination(lat, lon, 270, 130 / 36000.0);
            (sim.V[LessonVar.Latitude], sim.V[LessonVar.Longitude]) = (lat, lon);
            sim.Time += 0.1;
            runner.Tick(sim.Time);
        }
        Assert.InRange(seconds, 15, 40);                     // "Turn to heading 160" (base)
        Assert.DoesNotContain(log, l => l.Contains("CRASHED"));
        Assert.False(runner.Crashed);
        Assert.False(runner.Finished);
        Assert.False(runner.PilotThrottleLocked);
        Assert.DoesNotContain(log, l => l.Contains("ERROR"));
    }

    [Fact]
    public void FsxMixtureCutOffIsARealEngineFailureRepairedAtTheEnd()
    {
        var sim = new Sim(AircraftProfile.BaronG58);
        var log = new List<string>();
        var ctx = new LessonContext(sim, _ => 1.0, log.Add);
        var cockpit = new AircraftObject(ctx).Get("Cockpit").Obj();
        // throttle.abl fnThrottle_Shutdown: fnThrottle_SetEngines(0, 0, 0) on both engines, every loop while the RPM is not 0
        for (var loop = 0; loop < 3; loop++)
            foreach (var n in new[] { 0, 1 })
            {
                var engine = cockpit.Call("EngineController", [AblValue.Of(n)]).Obj();
                engine.Set("Throttle", AblValue.Of(0));
                engine.Set("Mixture", AblValue.Of(0));
            }
        Assert.Equal([0, 1], ctx.FailedEngines);
        Assert.Equal(6, sim.Commands.Count(c => c.Command == LessonCommand.EngineFailure && c.Value == 1));
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.Mixture);
        Assert.Equal(2, log.Count(l => l.Contains("failed (FSX mixture cut-off")));
        // the mixture back (fnThrottle_Hold) repairs the engine; the end of the lesson repairs the rest
        cockpit.Call("EngineController", [AblValue.Of(0)]).Obj().Set("Mixture", AblValue.Of(1));
        Assert.Contains((LessonCommand.EngineFailure, 0, 0.0), sim.Commands);
        ctx.RepairEngines();
        Assert.Contains((LessonCommand.EngineFailure, 1, 0.0), sim.Commands);
        Assert.Empty(ctx.FailedEngines);
        // back to the menu: nothing to repair, nothing sent
        cockpit.Call("EngineController", [AblValue.Of(1)]).Obj().Set("Mixture", AblValue.Of(0));
        ctx.ForgetEngineFailures();
        var sent = sim.Commands.Count;
        ctx.RepairEngines();
        Assert.Equal(sent, sim.Commands.Count);
    }

    [Fact]
    public void Commercial3FailsBothEnginesOfTheBaron()
    {
        if (FsxRoot() is not { } root) return;
        var lesson = LessonCatalog.Find("Commercial_Lesson03")!;
        var file = Path.Combine(root, "lessons", LessonCatalog.ScriptPath(lesson));
        if (!File.Exists(file)) return;
        var sim = new Sim(lesson.Profile);
        var runner = new LessonRunner(AblSource.ReadFile(file), Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, _ => { });
        for (var i = 0; i < 3000 && runner.Context.FailedEngines.Count < 2; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
        Assert.Equal([0, 1], runner.Context.FailedEngines);
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.Mixture && c.Value <= 0.05);
        runner.RepairEngines();
        Assert.Contains((LessonCommand.EngineFailure, 1, 0.0), sim.Commands);
    }

    /// <summary>
    /// Stress test (phase 7 check 2): every scripted lesson, C172 included, flown 4 times against random flight data
    /// changing every 5 s. Any script error (unknown member, bad index, runtime exception) fails the test.
    /// </summary>
    [Fact]
    public void EveryLessonSurvivesRandomFlightData()
    {
        if (FsxRoot() is not { } root) return;
        var rnd = new Random(1);
        var errors = new SortedSet<string>();
        foreach (var lesson in LessonCatalog.All)
        {
            var file = Path.Combine(root, "lessons", LessonCatalog.ScriptPath(lesson));
            if (!File.Exists(file)) continue;
            for (var run = 0; run < 4; run++)
            {
                var sim = new Sim(lesson.Profile);
                var log = new List<string>();
                var runner = new LessonRunner(AblSource.ReadFile(file), Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, log.Add);
                try
                {
                    for (var i = 0; i < 6000 && !runner.Finished; i++)
                    {
                        sim.Time += 0.1;
                        if (i % 50 == 0) Shake(sim, rnd);
                        runner.Tick(sim.Time);
                    }
                }
                catch (Exception e) { errors.Add($"{lesson.Id}: {e.GetType().Name} {e.Message}"); }
                foreach (var l in log.Where(l => l.Contains("ERROR"))) errors.Add($"{lesson.Id}: {System.Text.RegularExpressions.Regex.Replace(l, @"\d+(\.\d+)?", "#")}");
            }
        }
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public void TheTestJumpOfAtp2ReachesTheRadioSettings()
    {
        if (FsxRoot() is not { } root) return;
        var lesson = LessonCatalog.Find("ATP_Lesson02")!;
        var file = Path.Combine(root, "lessons", LessonCatalog.ScriptPath(lesson));
        var jump = LessonTestJump.For(lesson.Id)!;
        var sim = new Sim(lesson.Profile);
        var log = new List<string>();
        var (script, _) = RodMachado.FsxAssets.Patches.AblPatcher.Apply("atp/lesson 2.abl", AblSource.ReadFile(file));
        var runner = new LessonRunner(script, Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, log.Add);
        var (startLat, startLon) = (47.696451, -119.471544);   // the FLT: FL280, 75 DME from GEG
        foreach (var (v, value) in new[] { (LessonVar.Latitude, startLat), (LessonVar.Longitude, startLon), (LessonVar.IndicatedAltitudeFeet, 28000.0),
                     (LessonVar.AltitudeAglFeet, 25800), (LessonVar.IndicatedAirspeedKnots, 285), (LessonVar.HeadingTrueDegrees, 272),
                     (LessonVar.MagneticVariationDegrees, 17), (LessonVar.Nav1Dme, 75), (LessonVar.Nav2Dme, 75), (LessonVar.Nav1HasDme, 1),
                     (LessonVar.Nav1HasNav, 1), (LessonVar.Nav1Frequency, 115.5) })
            sim.V[v] = value;
        for (var t = 0.0; t < 20; t += 0.1) { sim.Time += 0.1; runner.Tick(sim.Time); }
        runner.JumpTo(jump);
        Assert.False(runner.Context.Autopilot.Master);           // the pilot flies, as after Case1stSeg
        var (lat, lon) = LessonTestJump.Destination(startLat, startLon, jump.BearingTrue, jump.DistanceNm);
        sim.V[LessonVar.IndicatedAirspeedKnots] = 250;
        var dme = 108.0;
        sim.Texts.Clear();
        var seconds = 0.0;
        for (; seconds < 120 && !sim.Texts.Contains("Change NAV1 to 110.6."); seconds += 0.1)
        {
            (lat, lon) = LessonTestJump.Destination(lat, lon, 272, 378 / 36000.0);
            dme += 378 / 36000.0;
            (sim.V[LessonVar.Latitude], sim.V[LessonVar.Longitude], sim.V[LessonVar.Nav1Dme], sim.V[LessonVar.Nav2Dme]) = (lat, lon, dme, dme);
            sim.Time += 0.1;
            runner.Tick(sim.Time);
        }
        Assert.InRange(seconds, 40, 100);                         // 115 DME, then a2-14 (11 s)
        Assert.False(runner.Finished);
        Assert.False(runner.Crashed);
        Assert.DoesNotContain(log, l => l.Contains("ERROR") || l.Contains("distracted"));
    }

    /// <summary>ATP 2 (28/11): Paine (PAE 110.6) not received at 60 DME in MSFS: the script reads its FSX distance and course.</summary>
    [Fact]
    public void PaineBeyondItsMsfsRangeGivesTheFsxDistanceAndCourse()
    {
        var sim = new Sim(AircraftProfile.Boeing737Max8);
        foreach (var (v, value) in new[] { (LessonVar.Nav1Frequency, 110.6), (LessonVar.Nav1HasNav, 0.0), (LessonVar.Nav1Obs, 255),
                     (LessonVar.Latitude, 47.7701142), (LessonVar.Longitude, -121.3477987) })
            sim.V[v] = value;
        var nav1 = new AircraftObject(new LessonContext(sim, _ => 1.0, _ => { })).Call("VORRadio", [AblValue.Of(1)]).Obj();
        Assert.InRange(nav1.Get("DMEDistance").AsNumber, 38.3, 38.8);
        Assert.InRange(nav1.Get("CourseDeviation").AsNumber, 8.3, 9.3);   // MSFS showed 8.7 when PAE came in
        sim.V[LessonVar.Latitude] = 47.80; sim.V[LessonVar.Longitude] = -119.8;                    // beyond the FSX 60 nm
        Assert.Equal(0, nav1.Get("DMEDistance").AsNumber);
        sim.V[LessonVar.Nav1HasNav] = 1; sim.V[LessonVar.Nav1Dme] = 38.7;                          // received: MSFS values
        Assert.Equal(38.7, nav1.Get("DMEDistance").AsNumber);
    }

    /// <summary>
    /// ATP 3 (3/12 01:02): turning to 085 MSFS lost the Boeing Field localizer (IBFI 110.9) and read 0, "centred": the
    /// script asked to intercept at 11 degrees off and ended the lesson. Without signal the last deviation stays.
    /// </summary>
    [Fact]
    public void ALostLocalizerKeepsItsLastDeviationNotZero()
    {
        var sim = new Sim(AircraftProfile.Boeing737Max8);
        foreach (var (v, value) in new[] { (LessonVar.Nav1Frequency, 110.9), (LessonVar.Nav1HasNav, 1.0), (LessonVar.Nav1RadialError, -16.5),
                     (LessonVar.Latitude, 47.77), (LessonVar.Longitude, -122.54) })
            sim.V[v] = value;
        var nav1 = new AircraftObject(new LessonContext(sim, _ => 1.0, _ => { })).Call("VORRadio", [AblValue.Of(1)]).Obj();
        Assert.Equal(-16.5, nav1.Get("CourseDeviation").AsNumber);
        sim.V[LessonVar.Nav1HasNav] = 0; sim.V[LessonVar.Nav1RadialError] = 0;   // the turn: signal lost
        Assert.Equal(-16.5, nav1.Get("CourseDeviation").AsNumber);
        sim.V[LessonVar.Nav1HasNav] = 1; sim.V[LessonVar.Nav1RadialError] = -11.3;   // back
        Assert.Equal(-11.3, nav1.Get("CourseDeviation").AsNumber);
        sim.V[LessonVar.Nav1Frequency] = 116.8; sim.V[LessonVar.Nav1HasNav] = 0; sim.V[LessonVar.Nav1RadialError] = 0;   // a VOR: as MSFS
        Assert.Equal(0, nav1.Get("CourseDeviation").AsNumber);
        Assert.True(VorRadioObject.IsLocalizer(110.9));
        Assert.True(VorRadioObject.IsLocalizer(108.15));
        Assert.False(VorRadioObject.IsLocalizer(110.6));
        Assert.False(VorRadioObject.IsLocalizer(113.4));
    }

    /// <summary>ATP 2 (29/11): MSFS lost Spokane (NAV2 115.5) before 129.5 DME, where the descent starts: its FSX distance.</summary>
    [Fact]
    public void SpokaneOnNav2BeyondItsMsfsRangeGivesTheFsxDistance()
    {
        var sim = new Sim(AircraftProfile.Boeing737Max8);
        var (lat, lon) = LessonTestJump.Destination(47.56494451314211, -117.62688875198364, 274, 130);
        foreach (var (v, value) in new[] { (LessonVar.Nav2Frequency, 115.5), (LessonVar.Nav2HasNav, 0.0), (LessonVar.Nav2Obs, 255),
                     (LessonVar.Latitude, lat), (LessonVar.Longitude, lon) })
            sim.V[v] = value;
        var nav2 = new AircraftObject(new LessonContext(sim, _ => 1.0, _ => { })).Call("VORRadio", [AblValue.Of(2)]).Obj();
        Assert.InRange(nav2.Get("DMEDistance").AsNumber, 129.8, 130.2);
        sim.V[LessonVar.Nav2HasNav] = 1; sim.V[LessonVar.Nav2Dme] = 120;                            // received: MSFS values
        Assert.Equal(120, nav2.Get("DMEDistance").AsNumber);
    }

    /// <summary>ATP 1 (22/11): MSFS reset the 737 to the start at 215 kt without a crash event: the lesson must stop.</summary>
    [Fact]
    public void AFlightResetWithoutCrashEventIsACrash()
    {
        if (FsxRoot() is not { } root) return;
        var lesson = LessonCatalog.Find("ATP_Lesson01")!;
        var file = Path.Combine(root, "lessons", LessonCatalog.ScriptPath(lesson));
        var sim = new Sim(lesson.Profile);
        sim.V[LessonVar.Latitude] = 47.4317; sim.V[LessonVar.Longitude] = -122.3080; sim.V[LessonVar.IndicatedAirspeedKnots] = 0;
        var log = new List<string>();
        var runner = new LessonRunner(AblSource.ReadFile(file), Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, log.Add);
        // takeoff roll: 4 kt/s along the runway (north), then a reset to the start at 0 kt
        for (var i = 0; i < 600; i++)
        {
            sim.Time += 0.1;
            if (sim.Time > 30)
            {
                var ias = Math.Min(215, (sim.Time - 30) * 4);
                sim.V[LessonVar.IndicatedAirspeedKnots] = ias;
                sim.V[LessonVar.Latitude] += ias * 0.5144 * 0.1 / 111_195;
            }
            runner.Tick(sim.Time);
        }
        Assert.False(runner.Crashed);
        sim.V[LessonVar.Latitude] = 47.4317; sim.V[LessonVar.IndicatedAirspeedKnots] = 0;
        sim.V[LessonVar.TaxiLight] = 1 - sim.V.GetValueOrDefault(LessonVar.TaxiLight);   // the reset flips the lights
        for (var i = 0; i < 20; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
        Assert.True(runner.Crashed);
        Assert.Contains(log, l => l.Contains("flight reset, treated as a crash"));
        Assert.DoesNotContain(log, l => l.Contains("Ctrl+["));
    }

    private static void Shake(Sim sim, Random rnd)
    {
        foreach (var v in Enum.GetValues<LessonVar>())
        {
            if (v is LessonVar.SimTimeSeconds or LessonVar.MagneticVariationDegrees || rnd.NextDouble() < 0.5) continue;
            sim.V[v] = v switch
            {
                // small steps: a big jump is an MSFS flight reset now (treated as a crash, the lesson stops)
                LessonVar.Latitude => Math.Clamp(sim.V.GetValueOrDefault(v, 47.5) + (rnd.NextDouble() - 0.5) * 0.002, 47, 48),
                LessonVar.Longitude => Math.Clamp(sim.V.GetValueOrDefault(v, -122.5) + (rnd.NextDouble() - 0.5) * 0.002, -123, -122),
                LessonVar.Throttle or LessonVar.Throttle2 or LessonVar.Mixture or LessonVar.Mixture2 or LessonVar.Propeller
                    or LessonVar.Propeller2 or LessonVar.CowlFlaps or LessonVar.CowlFlaps2 or LessonVar.ElevatorTrim => rnd.NextDouble(),
                LessonVar.FlapsHandleIndex => rnd.Next(0, sim.Profile.FlapNotches),
                LessonVar.OnGround or LessonVar.StallWarning or LessonVar.GearHandle or LessonVar.LandingLights or LessonVar.ParkingBrake => rnd.Next(2),
                LessonVar.IndicatedAltitudeFeet => rnd.NextDouble() * 30000,
                LessonVar.IndicatedAirspeedKnots => 6 + rnd.NextDouble() * 294,
                LessonVar.EngineRpm or LessonVar.Engine2Rpm => 500 + rnd.NextDouble() * 2300,
                LessonVar.N1Percent or LessonVar.Engine2N1Percent => 20 + rnd.NextDouble() * 80,
                LessonVar.AutobrakeSwitch => rnd.Next(0, 6),
                _ => rnd.Next(4) == 0 ? 0 : rnd.NextDouble() * 360,
            };
        }
    }
}

internal static class AblValueTestExtensions
{
    public static AblObjectBase Obj(this AblValue v) => (AblObjectBase)v.Object!;

}
