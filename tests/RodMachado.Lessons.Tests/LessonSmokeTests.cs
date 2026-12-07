using RodMachado.Abl;
using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>Runs every C172 lesson script for 10 simulated minutes against a frozen aircraft (needs FSX_ROOT).</summary>
public class LessonSmokeTests
{
    internal sealed class FrozenSim : ILessonSim
    {
        public double Time;
        public List<string> Clips { get; } = [];
        public AircraftProfile Profile { get; init; } = AircraftProfile.C172Classic;
        private readonly Dictionary<LessonVar, double> _v = new()
        {
            [LessonVar.IndicatedAirspeedKnots] = 100, [LessonVar.IndicatedAltitudeFeet] = 4500, [LessonVar.Latitude] = 47.5,
            [LessonVar.Longitude] = -122.3, [LessonVar.EngineRpm] = 2300, [LessonVar.Throttle] = 0.75, [LessonVar.Nav1ToFrom] = 1,
            [LessonVar.MagneticVariationDegrees] = 17,
        };
        public double Read(LessonVar v) => v == LessonVar.SimTimeSeconds ? Time : _v.GetValueOrDefault(v);
        public void Set(LessonVar v, double value) => _v[v] = value;
        public void Command(LessonCommand command, double value) { }
        public void PlayClip(string clip) => Clips.Add(clip);
        public int Stops;
        public void StopClip() => Stops++;
        public void ShowText(string text, int level) { }
        public void Highlight(string gauge, bool on) { }
        public void LessonEnded(int doneFlag) { }
    }

    [Fact]
    public void AllC172LessonsRunWithoutScriptErrors()
    {
        var root = new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(Path.Combine(p, "lessons")));
        if (root is null) return;
        var errors = new List<string>();
        foreach (var file in new[] { "student", "priv", "instr" }
                     .SelectMany(l => Directory.GetFiles(Path.Combine(root, "lessons", l), "*.abl")))
        {
            var sim = new FrozenSim();
            var log = new List<string>();
            var runner = new LessonRunner(AblSource.ReadFile(file), Path.GetFileName(file), new FolderIncludeResolver(root),
                sim, _ => 3.0, log.Add);
            for (var i = 0; i < 6000 && !runner.Finished; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
            errors.AddRange(log.Where(l => l.Contains("ERROR")).Select(l => $"{Path.GetFileName(file)}: {l}"));
            Assert.True(sim.Clips.Count > 0, $"{Path.GetFileName(file)}: Rod never spoke");
        }
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }
}
