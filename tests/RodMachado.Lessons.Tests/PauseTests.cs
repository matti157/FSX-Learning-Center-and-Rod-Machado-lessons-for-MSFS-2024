using RodMachado.Abl;
using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>MSFS pause (full, active, menu): the simulator clock stops and the lesson must wait without acting.</summary>
public class PauseTests
{
    private sealed class Sim : ILessonSim
    {
        public double Time;
        public int Commands;
        private readonly Dictionary<LessonVar, double> _v = new()
        {
            [LessonVar.IndicatedAirspeedKnots] = 100, [LessonVar.IndicatedAltitudeFeet] = 2900, [LessonVar.EngineRpm] = 2300,
        };
        public double Read(LessonVar v) => v == LessonVar.SimTimeSeconds ? Time : _v.GetValueOrDefault(v);
        public void Command(LessonCommand command, double value) => Commands++;
        public void PlayClip(string clip) { }
        public void ShowText(string text, int level) { }
        public void Highlight(string gauge, bool on) { }
        public void LessonEnded(int doneFlag) { }
    }

    private sealed class NoIncludes : IIncludeResolver
    {
        public (string Text, string Name)? Resolve(string path) => null;
    }

    [Fact]
    public void PausedSimulator_HoldsTheLessonAndTheAppAutopilot()
    {
        var sim = new Sim();
        var log = new List<string>();
        const string script = "module T;\nvar\n static number n;\ncode\n n = n + 1;\nendmodule.";
        var runner = new LessonRunner(script, "t.abl", new NoIncludes(), sim, _ => 3.0, log.Add);
        runner.Context.Autopilot.LoadFromFlight(new Dictionary<string, string>
            { ["MasterSwitch"] = "True", ["AltitudeLock"] = "True", ["Altitude"] = "3000", ["HeadingLock"] = "False" });

        double real = 0;
        for (var i = 0; i < 50; i++) { real += 0.1; sim.Time += 0.1; runner.Tick(real); }
        Assert.False(runner.Paused);
        var elapsed = runner.Context.SimElapsed;

        // 60 s of pause: clock frozen, real time running
        var commandsBefore = sim.Commands;
        for (var i = 0; i < 600; i++) { real += 0.1; runner.Tick(real); }
        Assert.True(runner.Paused);
        Assert.True(sim.Commands - commandsBefore <= 5, $"{sim.Commands - commandsBefore} commands during the pause");
        Assert.Equal(elapsed, runner.Context.SimElapsed, 3);
        Assert.Contains(log, l => l.Contains("simulator paused"));

        // resume: the MSFS clock jumps forward, the lesson goes on without a restart
        sim.Time += 47.7;
        for (var i = 0; i < 20; i++) { real += 0.1; sim.Time += 0.1; runner.Tick(real); }
        Assert.False(runner.Paused);
        Assert.False(runner.FlightReset);
        Assert.Contains(log, l => l.Contains("resumes"));
    }
}
