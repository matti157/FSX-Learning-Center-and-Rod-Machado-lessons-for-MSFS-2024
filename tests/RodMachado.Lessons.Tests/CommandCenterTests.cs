using RodMachado.Abl;
using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>Phase 2: console of the command center, end-of-lesson outcome, Easy difficulty.</summary>
public class CommandCenterTests
{
    private static LessonConsole ConsoleWith(params (string Text, int Level)[] lines)
    {
        var console = new LessonConsole();
        console.LessonStarted("Student_Lesson07", "Student Pilot Lesson 7", "Student\\Lesson7.htm");
        foreach (var (text, level) in lines) console.Add(text, level);
        return console;
    }

    [Fact]
    public void Since_ReturnsOnlyTheNewMessages_AndEmptyTextsAreSkipped()
    {
        var console = ConsoleWith(("one", 0), ("", 0), ("  ", 1), ("two", 1));
        var all = console.Since(0);
        var last = all[^1];
        Assert.Equal("two", last.Text);
        Assert.Empty(console.Since(last.Seq));
        console.Add("three", 2);
        Assert.Equal(["three"], console.Since(last.Seq).Select(m => m.Text));
    }

    [Fact]
    public void LessonMessages_StartAtTheLastLesson()
    {
        var console = ConsoleWith(("old lesson", 0));
        console.LessonStarted("Private_Lesson01", "Private Pilot Lesson 1", null);
        console.Add("new lesson", 0);
        Assert.Equal(["new lesson"], console.LessonMessages().Where(m => m.Level == 0).Select(m => m.Text));
    }

    [Fact]
    public void ARestartOfTheSameLesson_ClearsTheCommandCenter()
    {
        // 2/12: after a Restart the old messages and the state of the run were still on screen
        var console = new LessonConsole();
        console.LessonStarted("ATP_Lesson01", "ATP Lesson 1", null);
        console.Add("Since you seem to be distracted, we are ending the lesson.", 2);
        console.SetPhases([new ProgressionPhase(0, "Takeoff", [], []), new ProgressionPhase(1, "Descent", [], [])]);
        console.SetProgress(1);
        console.SetStatus("CaseWait", "MCP NAV+ALT", 2, false, "a1-59");
        console.SetOutcome(LessonOutcomes.Build("ATP_Lesson01", console.LessonMessages(), false, true, false, 0, 60, LessonDifficulty.Normal, []));
        var cleared = 0;
        console.RunStarted += () => cleared++;
        var before = console.Snapshot();

        console.LessonStarted("ATP_Lesson01", "ATP Lesson 1", null);
        var after = console.Snapshot();
        Assert.Equal(1, cleared);
        Assert.NotEqual(before.RunSeq, after.RunSeq);
        Assert.Null(after.Outcome);
        Assert.Equal(-1, after.Phase);
        Assert.Equal("", after.AutopilotMode);
        Assert.Equal(0, after.Marker);
        Assert.False(after.RodTalking);
        Assert.Equal(["--- ATP Lesson 1 ---"], console.Since(0).Select(m => m.Text));
    }

    [Fact]
    public void Commands_AreTakenInOrder()
    {
        var console = new LessonConsole();
        console.Enqueue(new ConsoleCommand("key1"));
        console.Enqueue(new ConsoleCommand("difficulty", "Easy"));
        Assert.True(console.TryTake(out var a));
        Assert.True(console.TryTake(out var b));
        Assert.False(console.TryTake(out _));
        Assert.Equal("key1", a.Name);
        Assert.Equal("Easy", b.Value);
    }

    [Fact]
    public void Outcome_CompletedLesson_HasRodsLastWordsAndTheWarningsCounted()
    {
        var console = ConsoleWith(
            ("Rod is flying the airplane.", 0),
            ("Increase speed to 90 knots. Climb to 2000 feet.", 1),
            ("Increase speed to 90 knots.", 1),
            ("Bank angle too steep!", 2),
            ("Nice landing.", 0),
            ("That was a great job.", 0),
            ("Lesson started", LessonConsole.InfoLevel));
        var o = LessonOutcomes.Build("Student_Lesson07", console.LessonMessages(), false, false, false, 0, 600,
            LessonDifficulty.Normal, []);
        Assert.Equal("completed", o.Result);
        Assert.Equal(["Nice landing.", "That was a great job."], o.RodLines);
        Assert.Equal(new WarningCount("Increase speed to 90 knots.", 2), o.Warnings[0]);
        Assert.Contains(o.Warnings, w => w.Text == "Climb to 2000 feet." && w.Count == 1);
        Assert.Contains(o.Warnings, w => w.Text == "Bank angle too steep!" && w.Count == 1);
    }

    [Theory]
    [InlineData(true, false, false, 0, "Student_Lesson02", "crash")]
    [InlineData(false, true, false, 0, "Student_Lesson02", "stopped")]
    [InlineData(false, false, true, 0, "Student_Lesson02", "timeout")]
    [InlineData(false, false, false, 3, "Private_Checkride", "passed")]
    [InlineData(false, false, false, 4, "Instrument_Checkride", "passed")]
    [InlineData(false, false, false, 1, "Instrument_Checkride", "failed")]   // CaseFail ends with End(1) (1/12: shown as passed)
    [InlineData(false, false, false, 0, "Private_Checkride", "failed")]
    public void Outcome_Results(bool crashed, bool stopped, bool timedOut, int doneFlag, string lesson, string expected)
    {
        var o = LessonOutcomes.Build(lesson, [], timedOut, crashed, stopped, doneFlag, 10, LessonDifficulty.Easy, []);
        Assert.Equal(expected, o.Result);
        Assert.Equal("Easy", o.Difficulty);
    }

    [Fact]
    public void Outcome_GoodEffort_IsCompletedWithRemarks()
    {
        var console = ConsoleWith(("That was a good effort, but let's practice it some more.", 0));
        Assert.Equal("remarks", LessonOutcomes.Build("Student_Lesson06a", console.LessonMessages(), false, false, false, 0, 1,
            LessonDifficulty.Normal, []).Result);
    }

    [Fact]
    public void Outcome_TheScriptsOwnCrash_IsACrash()
    {
        // stdcases.abl CaseCrashed: swCrashed as an error message, then CaseEnd like a completed lesson (27/11 00:30)
        var console = ConsoleWith(("Since you've crashed, we are ending the flight.", 2));
        Assert.Equal("crash", LessonOutcomes.Build("Commercial_Lesson02", console.LessonMessages(), false, false, false, 0, 36,
            LessonDifficulty.Normal, []).Result);
    }

    [Fact]
    public void Easy_ScalesTheReadsOnly_NotTheAssignmentsOrComments()
    {
        const string source = """
            nSpeedToleranceMax = 5;
            if ((nIASnow - nSpeedTarget) > nSpeedToleranceMax) then // nSpeedToleranceMax here stays
            if (nLocalizerTolerance == 1) then
            nT = nElapsedTime - nToleranceTimeWarn;
            """;
        var easy = Difficulty.EasyCheckLibrary(source).ReplaceLineEndings("\n").Split('\n');
        Assert.Equal("nSpeedToleranceMax = 5;", easy[0]);
        Assert.Equal("if ((nIASnow - nSpeedTarget) > (nSpeedToleranceMax * 1.25)) then // nSpeedToleranceMax here stays", easy[1]);
        Assert.Equal("if ((nLocalizerTolerance * 1.25) == 1) then", easy[2]);
        Assert.Equal("nT = nElapsedTime - (nToleranceTimeWarn * 1.5);", easy[3]);
    }

    private sealed class OneFile(string name, string text) : IIncludeResolver
    {
        public (string Text, string Name)? Resolve(string path) => (text, name);
    }

    [Fact]
    public void Resolver_ChangesOnlyTheToleranceLibrary_AndOnlyInEasy()
    {
        const string text = "if (x > nSpeedToleranceMax) then";
        Assert.Equal(text, new Difficulty.Resolver(new OneFile("stdChkTolerances.abl", text), LessonDifficulty.Normal).Resolve("x")!.Value.Text);
        Assert.Equal(text, new Difficulty.Resolver(new OneFile("stdLib.abl", text), LessonDifficulty.Easy).Resolve("x")!.Value.Text);
        Assert.Contains("* 1.25", new Difficulty.Resolver(new OneFile("lib\\stdChkTolerances.abl", text), LessonDifficulty.Easy).Resolve("x")!.Value.Text);
    }

    /// <summary>The real FSX library still parses after the change, and every lesson runs in Easy (needs FSX_ROOT).</summary>
    [Fact]
    public void Easy_TheRealToleranceLibraryParsesAndTheLessonsRun()
    {
        var root = new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(Path.Combine(p, "lessons")));
        if (root is null) return;
        var library = new FolderIncludeResolver(root).Resolve("script\\lib\\stdChkTolerances.abl")
                      ?? new FolderIncludeResolver(root).Resolve("lib\\stdChkTolerances.abl");
        Assert.NotNull(library);
        var easy = Difficulty.EasyCheckLibrary(library.Value.Text);
        Assert.Contains("(nSpeedToleranceMax * 1.25)", easy);
        Assert.Contains("* 1.5)", easy);

        var file = Path.Combine(root, "lessons", "student", "Lesson 2.abl");
        if (!File.Exists(file)) file = Directory.GetFiles(Path.Combine(root, "lessons", "student"), "*.abl")[0];
        var log = new List<string>();
        var sim = new LessonSmokeTests.FrozenSim();
        var runner = new LessonRunner(AblSource.ReadFile(file), Path.GetFileName(file),
            new Difficulty.Resolver(new FolderIncludeResolver(root), LessonDifficulty.Easy), sim, _ => 3.0, log.Add);
        for (var i = 0; i < 3000 && !runner.Finished; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
        Assert.DoesNotContain(log, l => l.Contains("ERROR"));
    }

    /// <summary>Easy (4/12): the examiner's own numbers, 25 % wider; the conditions that only move on stay.</summary>
    [Fact]
    public void Easy_WidensTheCheckridesOwnChecks()
    {
        Assert.Equal("if (eMotors[1].N1 > 99) or (eMotors[1].N1 < 89) then",
            Difficulty.EasyErrorCheck("if (eMotors[1].N1 > 98) or (eMotors[1].N1 < 90) then"));
        Assert.Equal("if ((nAltitude < 2881.25) or (nAltitude > 3568.75)) and (ErrorFlag[22] <> 1) then",
            Difficulty.EasyErrorCheck("if ((nAltitude < 2950) or (nAltitude > 3500)) and (ErrorFlag[22] <> 1) then"));
        Assert.Equal("if (nAltitude >= 23150) or (nAltitude <= 21650) then",
            Difficulty.EasyErrorCheck("if (nAltitude >= 23000) or (nAltitude <= 21800) then"));
        Assert.Equal("if (abs(diff360( nYaw, 003)) > 12.5) then", Difficulty.EasyErrorCheck("if (abs(diff360( nYaw, 003)) > 10) then"));
        Assert.Equal("if (diff360(nYaw, 114) >= 12.5) and (ErrorFlag[26] <> 1) then",
            Difficulty.EasyErrorCheck("if (diff360(nYaw, 114) >= 10) and (ErrorFlag[26] <> 1) then"));
        Assert.Equal("if (nIASNow > 180) then", Difficulty.EasyErrorCheck("if (nIASNow > 175) then"));
        Assert.Equal("if (nIASNow < 165) and (ErrorFlag[6] <> 1) then", Difficulty.EasyErrorCheck("if (nIASNow < 170) and (ErrorFlag[6] <> 1) then"));
        Assert.Equal("if (nIASNow < 182.5) or (nIASNow > 357.5) then", Difficulty.EasyErrorCheck("if (nIASNow < 200) or (nIASNow > 340) then"));
        Assert.Equal("if (nVSnow < -5000) and (ErrorFlag[14] <> 1) then", Difficulty.EasyErrorCheck("if (nVSnow < -4000) and (ErrorFlag[14] <> 1) then"));
        Assert.Equal("if (nAltitude <= 27812.5) and (ErrorFlag[13]<> 1) then", Difficulty.EasyErrorCheck("if (nAltitude <= 27850) and (ErrorFlag[13]<> 1) then"));
        Assert.Equal("if (nAltitude >= 27900) or (nTimer > 1500) then", Difficulty.EasyErrorCheck("if (nAltitude >= 27900) or (nTimer > 1500) then"));
    }

    [Fact]
    public void Easy_GivesTheScriptsTimeLimitsHalfAgainAsMuch()
    {
        const string lesson = """
            if (nTimer > 200) then nState = CaseTimeOut; endif;
            if (nTimer > 60) then
                fnSQ_ChangeState(CaseTimeOut);
            endif;
            if (nTimer > 30) then nState = CaseNext; endif;
            if (nTimer > 300) then
                bFactsInTime = TRUE;
            endif;
            if (nTimer > 60) then
                if (nHeadingMin <> 0) then b265Heading = TRUE; endif;
            endif;
            if (nIASNow > 175) then
                ErrorFlag[5] = 1;
            endif;
            """;
        var (easy, changes) = Difficulty.EasyLesson(lesson, checkride: false);
        var lines = easy.Split('\n');
        Assert.Equal(2, changes);
        Assert.Contains("nTimer > 300) then nState = CaseTimeOut", lines[0]);
        Assert.Contains("nTimer > 90)", lines[1]);
        Assert.Contains("nTimer > 30)", lines[4]);
        Assert.Contains("nTimer > 300)", lines[5]);   // not a checkride: a flag is not a failure
        Assert.Contains("nIASNow > 175", lines[11]);
        var (ride, rideChanges) = Difficulty.EasyLesson(lesson, checkride: true);
        lines = ride.Split('\n');
        Assert.Equal(4, rideChanges);
        Assert.Contains("nTimer > 450)", lines[5]);   // the element failed by the timer itself
        Assert.Contains("nTimer > 60)", lines[8]);    // the recorders checked after 60 s: a longer window is not easier
        Assert.Contains("nIASNow > 180", lines[11]);
    }

    [Fact]
    public void Easy_DelaysTheStartOfTheChecks()
    {
        const string queue = "nTFStart[nSQState[nSQCurrent]] = (nElapsedTime + nSQTime[nSQCurrent]);";
        Assert.Equal("nTFStart[nSQState[nSQCurrent]] = (nElapsedTime + (nSQTime[nSQCurrent] * 1.5));",
            new Difficulty.Resolver(new OneFile("script\\lib\\SimQueue.abl", queue), LessonDifficulty.Easy).Resolve("x")!.Value.Text);
        Assert.Equal(queue, new Difficulty.Resolver(new OneFile("script\\lib\\SimQueue.abl", queue), LessonDifficulty.Normal).Resolve("x")!.Value.Text);
        const string check = "nTFStart[nFlag] = nElapsedTime + nDelay;";
        Assert.Equal("nTFStart[nFlag] = nElapsedTime + (nDelay * 1.5);",
            new Difficulty.Resolver(new OneFile("stdChkTolerances.abl", check), LessonDifficulty.Easy).Resolve("x")!.Value.Text);
    }

    [Fact]
    public void Easy_TheHintsGiveTheEasyNumbers()
    {
        const string key = "Turn left and track the 326 degree course, descend to 2,200 feet, and slow to 200 knots.";
        try
        {
            LessonHints.Difficulty = LessonDifficulty.Normal;
            var normal = LessonHints.Describe(key)!;
            Assert.Contains("45 seconds after this message Rod wants you within 2 degrees", normal);
            Assert.Contains("for 40 seconds", normal);
            Assert.DoesNotContain("{", normal);
            LessonHints.Difficulty = LessonDifficulty.Easy;
            var easy = LessonHints.Describe(key)!;
            Assert.Contains("68 seconds after this message Rod wants you within 2.5 degrees", easy);
            Assert.Contains("for 60 seconds", easy);
            Assert.Contains("(Rod accepts 219-275)", LessonHints.Describe("a2-24a")!);
            Assert.Contains("accepts 163 to 201 knots", LessonHints.Describe("C1-22")!);
            foreach (var k in LessonHints.AllKeys) Assert.DoesNotContain("{", LessonHints.Describe(k) ?? "");
        }
        finally { LessonHints.Difficulty = LessonDifficulty.Normal; }
    }

    [Fact]
    public void Easy_ACheckridePassedInEasyIsLoggedAsEasy()
    {
        var easy = LessonOutcomes.Build("ATP_Checkride", [], false, false, false, 6, 100, LessonDifficulty.Easy, []);
        Assert.Equal("passed", easy.Result);
        Assert.Equal("Checkride passed (Easy)", easy.Title);
        Assert.Equal("Checkride passed", LessonOutcomes.Build("ATP_Checkride", [], false, false, false, 6, 100, LessonDifficulty.Normal, []).Title);
        Assert.Equal("Checkride not passed (Easy)", LessonOutcomes.Build("Private_Checkride", [], false, false, false, 1, 100, LessonDifficulty.Easy, []).Title);
        Assert.Equal("Lesson completed", LessonOutcomes.Build("ATP_Lesson01", [], false, false, false, 0, 100, LessonDifficulty.Easy, []).Title);
    }

    /// <summary>Every scripted lesson parses and runs in Easy with its script widened (needs FSX_ROOT).</summary>
    [Fact]
    public void Easy_EveryLessonRunsWithItsScriptWidened()
    {
        var root = new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(Path.Combine(p, "lessons")));
        if (root is null) return;
        var widened = new Dictionary<string, int>();
        foreach (var lesson in RodMachado.FsxAssets.Activities.LessonCatalog.All)
        {
            var rel = RodMachado.FsxAssets.Activities.LessonCatalog.ScriptPath(lesson);
            var path = RodMachado.FsxAssets.FsxInstallation.ResolveCaseInsensitive(Path.Combine(root, "lessons"), rel);
            if (path is null) continue;
            var (source, _) = RodMachado.FsxAssets.Patches.AblPatcher.Apply(rel, AblSource.ReadFile(path));
            var (easy, changes) = Difficulty.EasyLesson(source, lesson.Id.Contains("Checkride"));
            widened[lesson.Id] = changes;
            var log = new List<string>();
            var sim = new LessonSmokeTests.FrozenSim { Profile = lesson.Profile };
            var runner = new LessonRunner(easy, Path.GetFileName(path), new Difficulty.Resolver(new FolderIncludeResolver(root), LessonDifficulty.Easy),
                sim, _ => 3.0, log.Add);
            for (var i = 0; i < 600 && !runner.Finished; i++) { sim.Time += 0.1; runner.Tick(sim.Time); }
            Assert.True(!log.Any(l => l.Contains("ERROR")), $"{lesson.Id}: {log.FirstOrDefault(l => l.Contains("ERROR"))}");
        }
        if (widened.ContainsKey("ATP_Checkride")) Assert.True(widened["ATP_Checkride"] > 30);
        if (widened.ContainsKey("Instrument_Lesson01")) Assert.Equal(12, widened["Instrument_Lesson01"]);
    }
}

public class ClipLengthTests
{
    [Fact]
    public void Durations_FromTheInstallersList_WhenTheWavsAreNotThere()
    {
        var folder = Path.Combine(Path.GetTempPath(), "rml-clips-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "durations.json"), """{"p1-1": 4.25, "S2-10": 1.5}""");
        var lengths = WavDurations.FromFolder(folder);
        Assert.Equal(4.25, lengths("P1-1"));
        Assert.Equal(1.5, lengths("s2-10"));
        Assert.Null(lengths("missing"));
        Directory.Delete(folder, true);
    }
}

public class FlightLogTests
{
    [Fact]
    public void SavedFlight_ListAndLoad_WithThePath()
    {
        var root = Path.Combine(Path.GetTempPath(), "rml-flights-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "flights");
        var log = new FlightLog(folder);
        var console = new LessonConsole();
        console.LessonStarted("Student_Lesson07", "Student Pilot Lesson 7", null);
        console.Add("That was a great job.", 0);
        TrackPoint[] track = [new(47.5, -122.3, 1000, 2, 90, 95, 20), new(47.51, -122.29, 1100, 4, 92, 96, 22), new(47.52, -122.28, 1200, 6, 93, 97, 25)];
        var outcome = LessonOutcomes.Build("Student_Lesson07", console.LessonMessages(), false, false, false, 0, 600, LessonDifficulty.Easy, track);
        var started = new DateTime(2026, 11, 20, 1, 48, 0);
        var id = log.Save(FlightLog.Create("Student_Lesson07", "Student Pilot Lesson 7", started, outcome, console.LessonMessages()));
        Assert.Equal("20261120-014800_Student_Lesson07", id);

        var info = Assert.Single(log.List());
        Assert.Equal(id, info.Id);
        Assert.Equal("completed", info.Result);
        Assert.Equal(3, info.Points);
        var back = log.Load(id)!;
        Assert.Equal(track, back.Track);
        Assert.Equal("Easy", back.Difficulty);
        Assert.Contains(back.Messages, m => m.Text == "That was a great job.");

        Assert.Null(log.Load("../../etc/passwd"));
        Assert.Null(log.PathOf("..\\x"));
        // the line of the logbook, written with the flight
        var line = Assert.Single(log.Logbook.Entries);
        Assert.Equal(id, line.Id);
        Assert.Equal("lesson", line.Kind);
        Directory.Delete(root, true);
    }
}

public class MapDataTests
{
    [Fact]
    public void Merge_KeepsBothAreas_AndTheNewerEntryWins_JsonForThePage()
    {
        var seattle = new MapData
        {
            Navaids = [new MapNavaid("VOR", "SEA", "K1", 116.8, 47.435, -122.31) { Dme = true }],
            Airports = [new MapAirport("KBFI", "Boeing Field", 47.53, -122.30, [new MapRunway("14R", "32L", 47.53, -122.30, 3048, 61, 150.2, 4, false)])],
        };
        var later = new MapData
        {
            Navaids = [new MapNavaid("ILS", "IBFI", "K1", 110.9, 47.51, -122.29) { LocCourseTrue = 150.24, GsPitch = 3, Runway = "14R" }],
            Airports = [new MapAirport("KBFI", "King County Intl", 47.53, -122.30, [])],
        };
        var merged = seattle.Merge(later);
        Assert.Equal(2, merged.Navaids.Count);
        Assert.Equal("King County Intl", Assert.Single(merged.Airports).Name);
        var json = merged.ToJson();
        Assert.Contains("\"locCourseTrue\":150.24", json);
        Assert.DoesNotContain("\"key\"", json);
        Assert.Equal(2, MapData.FromJson(json)!.Navaids.Count);
        Assert.Null(MapData.FromJson("not json"));
    }
}
