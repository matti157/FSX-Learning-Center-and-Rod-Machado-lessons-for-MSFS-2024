using RodMachado.Abl;
using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>The "Progression" tab: phases read from the scripts and Rod's talk skipped up to a later phase.</summary>
public class ProgressionTests
{
    private static string? Root => new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
        .FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(Path.Combine(p, "lessons")));

    private static IEnumerable<string> AllScripts(string root) => new[] { "student", "priv", "instr", "comm", "atp" }
        .SelectMany(l => Directory.GetFiles(Path.Combine(root, "lessons", l), "*.abl"));

    [Fact]
    public void PhasesGroupTheStatesOfAScript()
    {
        const string source = """
            switch (nState)
                #include "script\lib\STDCases.abl";
                case CaseTalk1:
                    fnSQ_Play("a1-1"); //As you’ve read in the ground school material
                    fnSQ_Play("a1-2");
                endcase;
                case CaseTakeoff:
                endcase;
                case CaseTakeOff_1: //takeoff
                    fnSQ_Play("a1-21"); // Now set power
                endcase;
                case CaseClimb1_2:
                endcase;
                case CasePattEntry1:
                endcase;
                case CaseFail:
                endcase;
            endswitch;
            """;
        var phases = LessonProgression.FromSource(source);
        Assert.Equal(["Talk 1", "Takeoff", "Climb 1", "Patt Entry 1"], phases.Select(p => p.Title));
        Assert.Equal(["CaseTakeoff", "CaseTakeOff_1"], phases[1].States);
        Assert.Equal([new ProgressionClip("a1-1", "As you've read in the ground school material"), new ProgressionClip("a1-2", "")], phases[0].Clips);
        Assert.Equal("a1-21", Assert.Single(phases[1].Clips).Clip);
        Assert.Equal("Hold 1 Entry", LessonProgression.Title("Hold1Entry"));
        Assert.Equal("1st Seg", LessonProgression.Title("1stSeg"));
        Assert.Equal("TOD 1", LessonProgression.Title("TOD1"));
    }

    [Fact]
    public void AdvanceAndClearStopRodAsInFsx()
    {
        // FSX: Ctrl+] while Rod talks and fnSQ_ClearAll (AdvanceSoundQueue + PlaySound("")), fnSQ_Interrupt
        var sim = new LessonSmokeTests.FrozenSim();
        var queue = new SoundQueue(sim, _ => 4.0, _ => { });
        queue.Tick(0);
        queue.Play("i2-14");
        queue.Advance();
        queue.Play("");
        Assert.Equal(1, sim.Stops);            // once: PlaySound("") finds nothing playing
        queue.Play("");
        Assert.Equal(1, sim.Stops);
        queue.Tick(5);
        queue.Play("i2-15");
        Assert.Equal("i2-15", queue.Current);  // long after the stop: at once
        queue.StopAll();
        Assert.Equal(2, sim.Stops);
    }

    [Fact]
    public void TheConsoleTellsThePanelToWaitForFlyAndWhichTabToOpen()
    {
        // ready-to-fly click: paused on Rod's briefing; "Fly this lesson": back to the messages (22/11 22:45)
        var console = new LessonConsole();
        console.LessonStarted("Student_Lesson01", "Student Lesson 1", "Student/BriefingStudentlessons01.htm");
        console.SetAwaitingFly(true);
        console.RequestTab("docs");
        var waiting = console.Snapshot();
        Assert.True(waiting.AwaitingFly);
        Assert.Equal("docs", waiting.TabRequest);
        console.SetAwaitingFly(false);
        console.RequestTab("messages");
        var flying = console.Snapshot();
        Assert.False(flying.AwaitingFly);
        Assert.Equal("messages", flying.TabRequest);
        Assert.True(flying.TabSeq > waiting.TabSeq && flying.Version > waiting.Version);
        // a new run of the lesson never starts waiting
        console.SetAwaitingFly(true);
        console.LessonStarted("Student_Lesson01", "Student Lesson 1", "Student/BriefingStudentlessons01.htm");
        Assert.False(console.Snapshot().AwaitingFly);
    }

    [Fact]
    public void TheConsoleKnowsTheClipAndTheLastInstruction()
    {
        var console = new LessonConsole();
        console.Add("Before the lesson", 0);
        Assert.Null(console.Snapshot().LastInstruction);
        console.LessonStarted("ATP_Lesson01", "ATP Lesson 1", null);
        console.Add("Set takeoff flaps to 5 by pressing F7 three times.", 0);
        console.Add("In MSFS: a tip", LessonHints.HintLevel);
        console.Add("Increase pitch to 20 degrees pitch up.", 1);
        console.SetStatus("CaseTalk1", "off", 0, false, "a1-5");
        var snapshot = console.Snapshot();
        Assert.Equal("Set takeoff flaps to 5 by pressing F7 three times.", snapshot.LastInstruction);
        Assert.Equal("a1-5", snapshot.CurrentClip);
        Assert.True(snapshot.RodTalking);
        console.SetStatus("CaseTalk1", "off", 0, false, null);
        Assert.False(console.Snapshot().RodTalking);
    }

    [Fact]
    public void RodFallsSilentAtTheCrash()
    {
        if (Root is not { } root) return;
        var file = Path.Combine(root, "lessons", "student", "Lesson 1.abl");
        var sim = new LessonSmokeTests.FrozenSim();
        var runner = new LessonRunner(AblSource.ReadFile(file), Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 30.0, _ => { });
        for (var i = 0; i < 3000 && runner.Context.Sound.Current is null; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
        Assert.NotNull(runner.Context.Sound.Current);
        sim.Set(LessonVar.Crashed, 1);
        sim.Time += 0.1;
        runner.Tick(sim.Time);
        Assert.True(runner.Crashed);
        Assert.Equal(1, sim.Stops);
    }

    [Fact]
    public void EveryLessonHasPhases()
    {
        if (Root is not { } root) return;
        var scripts = AllScripts(root).ToList();
        Assert.Equal(26, scripts.Count);
        foreach (var file in scripts)
        {
            var phases = LessonProgression.FromSource(AblSource.ReadFile(file));
            Assert.True(phases.Count >= 3, $"{Path.GetFileName(file)}: {phases.Count} phases");
            Assert.StartsWith("Talk", phases[0].Title);
            Assert.All(phases, p => Assert.NotEmpty(p.States));
            Assert.True(phases.Sum(p => p.Clips.Count) > 10, Path.GetFileName(file));
        }
        var atp1 = LessonProgression.FromSource(AblSource.ReadFile(Path.Combine(root, "lessons", "atp", "lesson 1.abl")));
        Assert.Equal(["Talk 1", "Takeoff", "Climb 1", "Climb 2", "Cruise 1", "Turn 1", "Cruise 2", "Turn 2", "Turn 3", "Final 1",
                      "Desc 1", "Desc 2", "Landing", "Postflight"], atp1.Select(p => p.Title));
        Assert.Equal(19, atp1[0].Clips.Count);
        Assert.Equal(3, atp1[1].States.Count);
    }

    [Fact]
    public void ThePhaseFollowsTheScriptInEveryLesson()
    {
        if (Root is not { } root) return;
        foreach (var file in AllScripts(root))
        {
            var level = Path.GetFileName(Path.GetDirectoryName(file)!);
            var sim = new LessonSmokeTests.FrozenSim
            {
                Profile = level == "comm" ? AircraftProfile.BaronG58 : level == "atp" ? AircraftProfile.Boeing737Max8 : AircraftProfile.C172Classic,
            };
            var runner = new LessonRunner(AblSource.ReadFile(file), Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 3.0, _ => { });
            for (var i = 0; i < 600 && runner.Phase < 0; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
            Assert.True(runner.Phase == 0, $"{Path.GetFileName(file)}: phase {runner.Phase} after the start");   // the briefing (Talk...)
        }
    }

    [Fact]
    public void SkipSentenceStopsRodAndTheScriptGoesOn()
    {
        if (Root is not { } root) return;
        var file = Path.Combine(root, "lessons", "student", "Lesson 1.abl");
        var sim = new LessonSmokeTests.FrozenSim();
        var runner = new LessonRunner(AblSource.ReadFile(file), Path.GetFileName(file), new FolderIncludeResolver(root), sim, _ => 30.0, _ => { });
        for (var i = 0; i < 3000 && runner.Context.Sound.Current is null; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
        Assert.Equal("S1-1", runner.Context.Sound.Current);
        runner.Context.Sound.Advance();                   // "Skip sentence"
        Assert.Equal(1, sim.Stops);
        for (var i = 0; i < 40; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
        Assert.Equal(2, sim.Clips.Count);                 // the next sentence after the stop gap, not 30 s later
    }
}
