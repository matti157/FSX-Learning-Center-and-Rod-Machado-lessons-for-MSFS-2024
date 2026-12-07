using RodMachado.Abl;
using RodMachado.FsxAssets.Patches;
using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>Every known patch applies to the real FSX scripts and the patched lessons still run (needs FSX_ROOT).</summary>
[Collection("LessonHints static state")]
public class PatchedLessonsTests
{
    private sealed class FrozenSim(AircraftProfile profile) : ILessonSim
    {
        public double Time;
        public AircraftProfile Profile { get; } = profile;
        private readonly Dictionary<LessonVar, double> _v = new()
        {
            [LessonVar.IndicatedAirspeedKnots] = 100, [LessonVar.IndicatedAltitudeFeet] = 2200, [LessonVar.EngineRpm] = 2300,
            [LessonVar.Latitude] = 47.6, [LessonVar.Longitude] = -122.4, [LessonVar.Nav1ToFrom] = 1,
        };
        public void Set(LessonVar v, double value) => _v[v] = value;
        public double Read(LessonVar v) => v == LessonVar.SimTimeSeconds ? Time : _v.GetValueOrDefault(v);
        public void Command(LessonCommand command, double value) { }
        public void PlayClip(string clip) { }
        public void ShowText(string text, int level) { }
        public void Highlight(string gauge, bool on) { }
        public void LessonEnded(int doneFlag) { }
    }

    [Fact]
    public void AllPatchesApplyAndThePatchedLessonsRun()
    {
        var root = new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(Path.Combine(p, "lessons")));
        if (root is null) return;
        var errors = new List<string>();
        foreach (var file in KnownPatches.All.Select(p => p.File).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var path = Directory.GetFiles(Path.Combine(root, "lessons", Path.GetDirectoryName(file)!))
                .First(f => string.Equals(Path.GetFileName(f), Path.GetFileName(file), StringComparison.OrdinalIgnoreCase));
            var (text, results) = AblPatcher.Apply(file, AblSource.ReadFile(path));
            errors.AddRange(results.Where(r => !r.Applied).Select(r => $"{r.Patch.Id}: not applied"));
            var lesson = RodMachado.FsxAssets.Activities.LessonCatalog.All.FirstOrDefault(l =>
                RodMachado.FsxAssets.Activities.LessonCatalog.ScriptPath(l).Equals(file, StringComparison.OrdinalIgnoreCase));
            var sim = new FrozenSim(lesson?.Profile ?? AircraftProfile.C172Classic);
            var log = new List<string>();
            var runner = new LessonRunner(text, Path.GetFileName(path), new FolderIncludeResolver(root), sim, _ => 3.0, log.Add);
            for (var i = 0; i < 3000 && !runner.Finished; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
            errors.AddRange(log.Where(l => l.Contains("ERROR")).Select(l => $"{file}: {l}"));
        }
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    /// <summary>
    /// A student who never answers the warnings gets the error and then "took too long": the lesson must end, in every
    /// scripted lesson (C172, Commercial, ATP). Before the timeout-guard patch 12 lessons stayed in CaseMovinOn/CaseTimeOut
    /// forever (ATP 1 log of 22/11). Three students: frozen at 100 kt / 2,200 ft, frozen at 150 kt / 8,000 ft (jets), random
    /// speed and altitude every 10 s. A lesson that never gives up (it waits for an action) is not a failure. Needs FSX_ROOT.
    /// </summary>
    [Fact]
    public void EveryLessonEndsWhenTheErrorIsIgnored()
    {
        var root = new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(Path.Combine(p, "lessons")));
        if (root is null) return;
        var rnd = new Random(7);
        var gaveUp = 0;
        var stuck = new List<string>();
        foreach (var lesson in RodMachado.FsxAssets.Activities.LessonCatalog.All)
        {
            var rel = RodMachado.FsxAssets.Activities.LessonCatalog.ScriptPath(lesson);
            var path = Directory.GetFiles(Path.Combine(root, "lessons", Path.GetDirectoryName(rel)!))
                .First(f => string.Equals(Path.GetFileName(f), Path.GetFileName(rel), StringComparison.OrdinalIgnoreCase));
            var (text, results) = AblPatcher.Apply(rel, AblSource.ReadFile(path));
            Assert.Contains(results, r => r.Applied && r.Patch.Id.StartsWith("timeout-guard-"));
            for (var mode = 0; mode < 3; mode++)
            {
                var sim = new FrozenSim(lesson.Profile);
                sim.Set(LessonVar.IndicatedAirspeedKnots, mode == 0 ? 100 : 150);
                sim.Set(LessonVar.IndicatedAltitudeFeet, mode == 0 ? 2200 : 8000);
                var log = new List<string>();
                var runner = new LessonRunner(text, Path.GetFileName(path), new FolderIncludeResolver(root), sim, _ => 3.0, log.Add);
                for (var i = 0; i < 60000 && !runner.Finished; i++)
                {
                    sim.Time += 0.1;
                    if (mode == 2 && i % 100 == 0)
                    {
                        sim.Set(LessonVar.IndicatedAirspeedKnots, rnd.NextDouble() * 250);
                        sim.Set(LessonVar.IndicatedAltitudeFeet, rnd.NextDouble() * 12000);
                    }
                    runner.Tick(sim.Time);
                }
                // the script gave up on the student (CaseMovinOn runs) and the flight must end
                if (log.Any(l => l.Contains("CaseMovinOn") && !l.Contains("CaseMovinOn2")))
                {
                    gaveUp++;
                    if (!runner.Finished) stuck.Add($"{lesson.Id} (student {mode})");
                }
            }
        }
        Assert.True(gaveUp > 0, "no lesson gave up on the student: the test proves nothing");
        Assert.True(stuck.Count == 0, "never ended after giving up: " + string.Join(", ", stuck));
    }
}
