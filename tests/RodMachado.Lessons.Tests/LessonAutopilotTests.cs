using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

public class LessonAutopilotTests
{
    private sealed class Sim : ILessonSim
    {
        public Dictionary<LessonVar, double> V { get; } = new() { [LessonVar.IndicatedAltitudeFeet] = 3000, [LessonVar.HeadingTrueDegrees] = 100 };
        public List<(LessonCommand Command, double Value)> Commands { get; } = [];
        public double Read(LessonVar v) => V.GetValueOrDefault(v);
        public void Command(LessonCommand command, double value)
        {
            Commands.Add((command, value));
            if (command == LessonCommand.ApMaster) V[LessonVar.ApMaster] = value;
            if (command == LessonCommand.ApHeadingBug) V[LessonVar.ApHeadingBug] = value;
        }
        public void PlayClip(string clip) { }
        public void ShowText(string text, int level) { }
        public void Highlight(string gauge, bool on) { }
        public void LessonEnded(int doneFlag) { }
    }

    [Fact]
    public void AltitudeOnly_FliesPitchWithTheTrimAndLeavesTheKap140Off()
    {
        // Private 2: "I'll help you out with altitude" while the student banks
        var sim = new Sim();
        sim.V[LessonVar.ApMaster] = 1;
        sim.V[LessonVar.IndicatedAirspeedKnots] = 100;
        var ap = new LessonAutopilot(sim, _ => { }) { Master = true, AltitudeHold = true, Altitude = 3100 };
        ap.Update(0.1);
        ap.Update(0.2);
        Assert.Contains((LessonCommand.ApMaster, 0), sim.Commands);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.ElevatorTrim && c.Value > 0); // below target: nose up
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.AileronAxis);
        Assert.StartsWith("app pitch", ap.Mode);

        // slow (65 kt): no more nose-up trim than at engagement
        sim.V[LessonVar.IndicatedAirspeedKnots] = 60;
        for (var t = 0.3; t < 10; t += 0.1) ap.Update(t);
        Assert.True(sim.Commands.Last(c => c.Command == LessonCommand.ElevatorTrim).Value <= 0.001);
    }

    [Fact]
    public void AltitudeAndAttitude_HoldTheWingsLevelWithTheKap140()
    {
        // Instrument 3: FSX flight with AP on, altitude hold and attitude hold, no heading mode. FSX attitude hold keeps
        // the bank too (not "roll to the pilot": the C172 rolled to 68 degrees), and in calm air the heading stayed put;
        // the KAP140 ROL mode drifted 5 degrees (VOR passed 1.1 nm abeam): KAP140 HDG on the heading at engagement + ALT.
        var sim = new Sim();
        sim.V[LessonVar.HeadingTrueDegrees] = 20;
        sim.V[LessonVar.MagneticVariationDegrees] = 15;  // magnetic 5
        var ap = new LessonAutopilot(sim, _ => { }) { Master = true, AltitudeHold = true, Altitude = 3000, AttitudeHold = true, Heading = 360 };
        ap.Update(0.1);
        sim.V[LessonVar.ApMaster] = 1;
        sim.V[LessonVar.HeadingTrueDegrees] = 18;        // later readings do not move the target
        ap.Update(0.2);
        Assert.Equal("KAP140 HDG 005 (wings level)+ALT", ap.Mode);
        Assert.Contains((LessonCommand.ApMaster, 1), sim.Commands);
        Assert.Contains((LessonCommand.ApHeadingBug, 5), sim.Commands);
        Assert.DoesNotContain((LessonCommand.ApHeadingBug, 0), sim.Commands); // not the script's 360 bug
        Assert.Contains((LessonCommand.ApHeadingHold, 1), sim.Commands);
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.AileronAxis);
    }

    [Fact]
    public void ScriptHeadingsAreFsxMagnetic_TheBugGetsTheSameTrueCourse()
    {
        // Private 3: FSX variation 17.4 E, MSFS 15 E. Rod's heading 360 was 17.4 deg true in FSX: MSFS bug 002.4
        var sim = new Sim();
        sim.V[LessonVar.MagneticVariationDegrees] = 15;
        var ap = new LessonAutopilot(sim, _ => { }) { Master = true, HeadingHold = true, Heading = 0, AltitudeHold = true, Altitude = 3000, ScriptVariation = () => 17.4 };
        ap.Update(0.1);
        ap.Update(0.2);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.ApHeadingBug && Math.Abs(c.Value - 2.4) < 0.01);
    }

    [Fact]
    public void ThePilotTurnsTheHeadingBug_TheScriptReadsItAndItIsNotPutBack()
    {
        // Student 2: Rod sets the bug to 247, then "to set the heading bug, turn the knob": the bug is the pilot's
        var sim = new Sim();
        sim.V[LessonVar.MagneticVariationDegrees] = 15;
        var ap = new LessonAutopilot(sim, _ => { }) { Master = true, HeadingHold = true, Heading = 245, AltitudeHold = true, Altitude = 3000, ScriptVariation = () => 17.4 };
        for (var t = 0.1; t < 3; t += 0.1) ap.Update(t);
        Assert.Single(sim.Commands, c => c.Command == LessonCommand.ApHeadingBug);   // written once: 247.4
        sim.V[LessonVar.ApHeadingBug] = 300;                                         // the pilot turns the knob
        for (var t = 3.0; t < 6; t += 0.1) ap.Update(t);
        Assert.Single(sim.Commands, c => c.Command == LessonCommand.ApHeadingBug);   // not put back
        Assert.Equal(297.6, ap.Heading, 1);                                          // AP.Heading in the script's frame
        ap.Heading = 90;                                                             // the script sets a new heading
        ap.Update(6.1);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.ApHeadingBug && Math.Abs(c.Value - 92.4) < 0.01);
    }

    [Fact]
    public void WingLevelerAlone_HoldsTheEngagementHeading()
    {
        // wing leveler + altitude, no heading mode (no FSX lesson flies it, same rule as attitude hold): not the drifting KAP140 ROL
        var sim = new Sim();
        sim.V[LessonVar.HeadingTrueDegrees] = 100; sim.V[LessonVar.MagneticVariationDegrees] = 15;
        var ap = new LessonAutopilot(sim, _ => { }) { Master = true, WingLeveler = true, AltitudeHold = true, Altitude = 3000 };
        ap.Update(0.1); ap.Update(0.2);
        Assert.Equal("KAP140 HDG 085 (wings level)+ALT", ap.Mode);
    }

    [Fact]
    public void HeadingOnly_FliesTheAileronsAndLeavesPitchToThePilot()
    {
        // Student 1: AltitudeHold FALSE, the student pitches up while Rod keeps the heading
        var sim = new Sim();
        sim.V[LessonVar.MagneticVariationDegrees] = 15; // magnetic heading 85
        var ap = new LessonAutopilot(sim, _ => { }) { Master = true, HeadingHold = true, Heading = 100 };
        ap.Update(0.1);
        ap.Update(0.2);
        Assert.Contains(sim.Commands, c => c.Command == LessonCommand.AileronAxis && c.Value > 0); // turn right
        Assert.DoesNotContain(sim.Commands, c => c.Command == LessonCommand.ElevatorTrim);
        ap.HeadingHold = false;
        ap.Master = false;
        ap.Update(0.3);
        Assert.Equal((LessonCommand.AileronAxis, 0), sim.Commands.Last(c => c.Command == LessonCommand.AileronAxis));
    }

    [Fact]
    public void BothAxes_UseTheKap140AndCaptureTheAltitude()
    {
        var sim = new Sim();
        var ap = new LessonAutopilot(sim, _ => { }) { Master = true, HeadingHold = true, Heading = 90, AltitudeHold = true, Altitude = 4000, VerticalSpeed = 700 };
        ap.Update(0.1);                       // KAP140 on
        Assert.Contains((LessonCommand.ApMaster, 1), sim.Commands);
        ap.Update(0.2);                       // modes
        Assert.Contains((LessonCommand.ApVerticalSpeedTarget, 700), sim.Commands);
        Assert.Contains((LessonCommand.ApVerticalSpeedHold, 1), sim.Commands);
        Assert.Contains((LessonCommand.ApHeadingHold, 1), sim.Commands);
        sim.V[LessonVar.IndicatedAltitudeFeet] = 3980;
        ap.Update(0.3);
        Assert.Contains((LessonCommand.ApAltitudeHold, 1), sim.Commands);
    }

    /// <summary>ATP 2 (28/11): the script switched the autopilot off, the pilot engaged it again: it is the pilot's.</summary>
    [Fact]
    public void AnAutopilotEngagedByThePilotIsLeftToThePilot()
    {
        var sim = new Sim();
        var ap = new LessonAutopilot(sim, _ => { }) { HeadingHold = true, Heading = 255, AltitudeHold = true, Altitude = 28000 };
        ap.ScriptSetsMaster(false);
        for (var t = 0.1; t < 1; t += 0.1) ap.Update(t);
        Assert.Equal("off", ap.Mode);
        sim.V[LessonVar.ApMaster] = 1;                                // the pilot presses CMD
        for (var t = 1.0; t < 10; t += 0.1) ap.Update(t);
        Assert.True(ap.PilotOwned);
        Assert.DoesNotContain((LessonCommand.ApMaster, 0), sim.Commands);
        Assert.Equal("pilot's autopilot", ap.Mode);
        ap.ScriptSetsMaster(false);                                   // the script writes AP.Master again
        ap.Update(10.1);
        Assert.False(ap.PilotOwned);
        Assert.Contains((LessonCommand.ApMaster, 0), sim.Commands);
    }
}
