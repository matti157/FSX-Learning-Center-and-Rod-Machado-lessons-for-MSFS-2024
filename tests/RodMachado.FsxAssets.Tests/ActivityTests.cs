using System.Text.Json;
using RodMachado.FsxAssets.Activities;
using RodMachado.FsxAssets.Flights;
using RodMachado.FsxAssets.Weather;

namespace RodMachado.FsxAssets.Tests;

// All inputs are synthetic: no Microsoft content in the tests.
public class FltDocumentTests
{
    [Fact]
    public void ParsesAndEditsKeepingOrderAndUnknownLines()
    {
        var doc = FltDocument.Parse("[Main]\r\nTitle=A\r\nFoo=1\r\n\r\n[Panel.2]\r\nX=1\r\nX=2\r\n");

        doc.Set("Main", "Title", "B");
        doc.Set("Main", "New", "3");

        Assert.Equal("B", doc.Get("Main", "Title"));
        Assert.Equal("[Main]\r\nTitle=B\r\nFoo=1\r\nNew=3\r\n\r\n[Panel.2]\r\nX=1\r\nX=2\r\n\r\n", doc.ToString());
    }

    [Fact]
    public void CopyFromOnlyTouchesKeysPresentInTheTarget()
    {
        var target = FltDocument.Parse("[S]\nA=1\n").Section("S")!;
        var source = FltDocument.Parse("[S]\nA=9\nB=9\n").Section("S")!;

        target.CopyFrom(source, "A");
        target.CopyFrom(source, "B");

        Assert.Equal("9", target.Get("A"));
        Assert.False(target.Has("B"));
    }
}

public class ActivityFlightBuilderTests
{
    private const string Template = """
        [Main]
        Title=Template
        MissionType=FreeFlight
        OriginalFlight=Template
        [Copilot]
        SpawnCopilot=TRUE
        CopilotWeight=170
        [ObjectFile]
        File.0=Missions\Asobo\FreeFlights\FreeFlight\FreeFlight
        File.1=Missions\Asobo\FreeFlights\FreeFlight\Generic_Logic_Pause
        [WolfProgram]
        NbFiles=1
        File.0=missions\Asobo\FreeFlights\FreeFlight\FreeFlightMain.wolf
        [FreeFlight]
        FirstFlightState=PREFLIGHT_HOLDSHORT
        [Loading]
        Tips0=asobo,TT:X
        [SimVars.0]
        Latitude=N0
        Altitude=+000100.00
        ZVelBodyAxis=0
        ZVelBodyAxis_IAS=0
        SimOnGround=True
        [AutoPilot.0]
        MasterSwitch=False
        AltitudeValue=0
        [LocalVars.0]
        AUTOPILOT_KAP140_AP_POSITION=0
        AUTOPILOT_KAP140_HDG_POSITION=0
        AUTOPILOT_KAP140_HDG_POSITION=0
        [Controls.0]
        ElevatorTrim=039.80
        ElevatorTrimAngle=-4.49
        """;

    private const string FsxLesson = """
        [Main]
        Title=Lesson 9: Test
        [SimVars.0]
        Latitude=N1
        Altitude=+004500.00
        ZVelBodyAxis=185.28
        SimOnGround=False
        [AutoPilot.0]
        MasterSwitch=True
        HeadingLock=True
        AltitudeValue=4500.000000
        [Controls.0]
        ElevatorTrim=050.48
        """;

    [Fact]
    public void AirStartGetsIndicatedAirspeed()
    {
        var flt = ActivityFlightBuilder.Build(FltDocument.Parse(Template), FltDocument.Parse(FsxLesson),
            new("t", "d", "g", "s", "pkg", "B", "L"));

        // 185.28 ft/s TAS at 4500 ft ≈ 173 ft/s (103 kt) IAS
        var ias = double.Parse(flt.Get("SimVars.0", "ZVelBodyAxis_IAS")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(ias, 172, 175);
        // the obsolete section overrides the spawn altitude: never written
        Assert.DoesNotContain(flt.Sections, s => s.Name.StartsWith("SimVarForSpawningInTheAir"));
        // no freeze: hands-off trim like the Navigraph air starts
        Assert.Null(flt.Section("Freeze.0"));
    }

    [Fact]
    public void TurnsAFreeFlightIntoAnActivityAtTheFsxStartSituation()
    {
        var flt = ActivityFlightBuilder.Build(FltDocument.Parse(Template), FltDocument.Parse(FsxLesson),
            new("Private Lesson 9: Test", "Desc", "Learning Center", "Private Pilot", "pkg", "BRIEFING.K", "LOADING.K"));

        Assert.Equal("Learning Center", flt.Get("Main", "MissionType"));
        Assert.Equal("Private Pilot", flt.Get("Main", "MissionSubType"));
        Assert.Null(flt.Get("Main", "OriginalFlight"));
        Assert.Equal("FALSE", flt.Get("Copilot", "SpawnCopilot"));
        Assert.Equal("2", flt.Get("ObjectFile", "NbFiles"));
        Assert.Equal("0", flt.Get("WolfProgram", "NbFiles"));
        Assert.Null(flt.Get("WolfProgram", "File.0"));
        Assert.Equal("FREEFLIGHT", flt.Get("FreeFlight", "FirstFlightState"));
        Assert.Equal("+004500.00", flt.Get("SimVars.0", "Altitude"));
        Assert.Equal("False", flt.Get("SimVars.0", "SimOnGround"));
        Assert.Equal("True", flt.Get("AutoPilot.0", "MasterSwitch"));
        Assert.Equal("1", flt.Get("LocalVars.0", "AUTOPILOT_KAP140_AP_POSITION"));
        Assert.Equal("@pkg,TT:BRIEFING.K", flt.Get("Briefing", "BriefingText"));
        Assert.Equal("@pkg,TT:LOADING.K", flt.Get("Loading", "Tips0"));
        Assert.Null(flt.Get("Briefing", "BriefingInfo0"));
    }

    [Fact]
    public void TheBriefingShowsTheLengthAndTheFirstFlightStateCanBeChosen()
    {
        // as the Asobo tutorials (23/11): "FLIGHT_INFO_TOTAL_FLIGHT_DURATION, <seconds>", FirstFlightState of our bridge
        var flt = ActivityFlightBuilder.Build(FltDocument.Parse(Template), FltDocument.Parse(FsxLesson),
            new("Student Lesson 1: Test", "Desc", "Learning Center", "Student Pilot", "pkg", "BRIEFING.K", "LOADING.K",
                DurationMinutes: 15, FirstFlightState: "FLIGHT_CRUISE"));
        Assert.Equal("FLIGHT_INFO_TOTAL_FLIGHT_DURATION, 900", flt.Get("Briefing", "BriefingInfo0"));
        Assert.Equal("FLIGHT_CRUISE", flt.Get("FreeFlight", "FirstFlightState"));
    }

    [Fact]
    public void ASoloFlightShowsTimeAndWindInsteadOfALength()
    {
        // 7/12: no duration for the solo flights (without a BriefingInfo MSFS shows 5 minutes)
        var flt = ActivityFlightBuilder.Build(FltDocument.Parse(Template), FltDocument.Parse(FsxLesson),
            new("Solo Flight: Test", "Desc", "Learning Center", "Solo Flights", "pkg", "BRIEFING.K", "LOADING.K",
                ConditionsInsteadOfDuration: true));
        Assert.Equal("FLIGHT_INFO_LOCATION_TIME", flt.Get("Briefing", "BriefingInfo0"));
        Assert.Equal("FLIGHT_INFO_LOCATION_WIND", flt.Get("Briefing", "BriefingInfo1"));
    }

    [Theory]
    [InlineData("<p class=\"SubHead\">ESTIMATED TIME TO COMPLETE</p>\n<P>About 20 minutes</P><p class=\"SubHead\">X</p><p>5000 feet</p>", 20)]
    [InlineData("<p class=\"SubHead\">TEMPO PREVISTO PER IL COMPLETAMENTO</p><p>Circa 30 minuti</p>", 30)]
    [InlineData("<div class=\"LessonSubHead\">How It Works</div><p>15 minutes</p>", 15)]
    [InlineData("<p>No heading here, 12 minutes</p>", null)]
    public void ReadsTheLengthOfTheLessonFromItsBriefing(string page, int? minutes) =>
        Assert.Equal(minutes, BriefingConverter.DurationMinutes(page));
}

public class ActivityTrimAndAutopilotTests
{
    private const string Template = """
        [SimVars.0]
        SimOnGround=True
        [AutoPilot.0]
        MasterSwitch=False
        HeadingLock=False
        [LocalVars.0]
        AUTOPILOT_KAP140_HDG_POSITION=0
        AUTOPILOT_KAP140_HDG_POSITION=0
        [Controls.0]
        ElevatorTrim=039.80
        ElevatorTrimAngle=-4.49
        """;

    private static FltDocument Build(bool onGround) => ActivityFlightBuilder.Build(FltDocument.Parse(Template),
        FltDocument.Parse($"""
            [SimVars.0]
            SimOnGround={(onGround ? "True" : "False")}
            [AutoPilot.0]
            HeadingLock=True
            [Controls.0]
            ElevatorTrim=050.48
            """), new("t", "d", "g", "s", "pkg", "B", "L"));

    [Fact]
    public void AirStartGetsHandsOffTrimWithYokeCentred()
    {
        var template = FltDocument.Parse("""
            [SimVars.0]
            Altitude=+000000.00
            ZVelBodyAxis=0
            SimOnGround=True
            [LocalVars.0]
            HANDLING_ElevatorTrim=-3345.6
            [Controls.0]
            YokeY=062.05
            ElevatorTrim=039.80
            ElevatorTrimAngle=-4.49
            """);
        var flt = ActivityFlightBuilder.Build(template, FltDocument.Parse("""
            [SimVars.0]
            Altitude=+004517.23
            ZVelBodyAxis=185.28
            SimOnGround=False
            [Controls.0]
            ElevatorTrim=050.48
            """), new("t", "d", "g", "s", "pkg", "B", "L"));
        Assert.Equal("2", flt.Get("Controls.0", "ElevatorTrimAngle"));
        Assert.Equal("054.54", flt.Get("Controls.0", "ElevatorTrim"));
        Assert.Equal("050.00", flt.Get("Controls.0", "YokeY"));
        Assert.Equal("1489.4", flt.Get("LocalVars.0", "HANDLING_ElevatorTrim"));
    }

    [Fact]
    public void GroundStartTakesTheFsxTrim() =>
        Assert.Equal("050.48", Build(onGround: true).Get("Controls.0", "ElevatorTrim"));

    [Fact]
    public void EveryDuplicatedKap140VarIsSynced() =>
        Assert.Equal(2, Build(onGround: false).Section("LocalVars.0")!.Lines.Count(l => l == "AUTOPILOT_KAP140_HDG_POSITION=1"));

    [Fact]
    public void CruiseTemplateIsEmbeddedAndTrimmed()
    {
        var cruise = ActivityPackageBuilder.LoadTemplate(ActivityPackageBuilder.CruiseTemplate);
        Assert.Equal("False", cruise.Get("SimVars.0", "SimOnGround"));
        Assert.NotNull(cruise.Get("Controls.0", "ElevatorTrimAngle"));
        Assert.StartsWith("N47\u00b0", cruise.Get("SimVars.0", "Latitude"));
    }

    [Fact]
    public void CruiseStateKeepsTheGroundTemplateStructure()
    {
        var merged = ActivityPackageBuilder.WithAircraftState(
            ActivityPackageBuilder.LoadTemplate(ActivityPackageBuilder.GroundTemplate),
            ActivityPackageBuilder.LoadTemplate(ActivityPackageBuilder.CruiseTemplate));

        Assert.Null(merged.Section("ResourcePath"));
        Assert.DoesNotContain(merged.Section("ObjectFile")!.Lines, l => l.Contains("C172ClassicCruise"));
        Assert.Equal("False", merged.Get("SimVars.0", "SimOnGround"));
        Assert.NotNull(merged.Get("Controls.0", "ElevatorTrimAngle"));
    }
}

public class BriefingConverterTests
{
    [Fact]
    public void KeepsTitleHeadingsParagraphsAndLists()
    {
        const string page = """
            <html><body><table><tr><td><span class="LessonHead1">Lesson 9:</span> <span class="LessonHead2">Test</span></td>
            <td><a href="fs-flight:lesson@x.FLT" class="FlyNowLink">Fly This Lesson Now</a></td></tr></table>
            <div class="article-bodycopy">
              <p>First   paragraph.</p>
              <p class="SubHead">THE WEATHER</p>
              <p>Clear.</p>
              <ul><li>One</li></ul>
            </div></body></html>
            """;

        var briefing = BriefingConverter.Convert(page);

        Assert.Equal("Lesson 9: Test", briefing.Title);
        Assert.Equal("First paragraph.", briefing.Summary);
        Assert.Equal("<p>First paragraph.</p><br />\r\n\r\n<h2>THE WEATHER</h2><br />\r\n\r\n<p>Clear.</p>\r\n\r\n<p>\u2022 One</p>", briefing.Html);
    }

    [Fact]
    public void TheArticleBodyKeepsItsNestedDivs()
    {
        // Rod's articles have the sub-headings in divs: the first </div> is not the end of the article
        const string article = """
            <html><body><div class="article-bodycopy">
              <div class="LessonSubHead">How It Works</div>
              <p>One <img src="images/Figure01.gif" alt=""></p>
              <p>Two</p>
            </div><div class="TopLink">top</div></body></html>
            """;
        Assert.Equal("<h2>How It Works</h2><br />\r\n\r\n<p>One</p>\r\n\r\n<p>Two</p>", BriefingConverter.Convert(article).Html);
    }

    [Fact]
    public void LooseTextAndNumberedListsBecomeParagraphs()
    {
        // MSFS does not break the line after a heading: text outside a paragraph would run into it
        const string page = """
            <html><body><div class="article-bodycopy">
              <p class="SubHead">REQUIRED KNOWLEDGE/SKILLS</p>
              Reading the Ground School.
              <p class="SubHead">STEPS</p>
              <ol><li>Taxi</li><li>Take off</li></ol>
            </div></body></html>
            """;
        Assert.Equal("<h2>REQUIRED KNOWLEDGE/SKILLS</h2><br />\r\n\r\n<p>Reading the Ground School.</p><br />\r\n\r\n"
                     + "<h2>STEPS</h2><br />\r\n\r\n<p>1. Taxi</p>\r\n\r\n<p>2. Take off</p>", BriefingConverter.Convert(page).Html);
    }
}

public sealed class RemovePreviousTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("pkg-remove-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void DeletesOurOwnPackage()
    {
        var writer = new CommunityPackageWriter(Path.Combine(_root, "pkg"));
        Directory.CreateDirectory(writer.PackageFolder);
        writer.WriteMetadata("t", "0.1.0");

        writer.RemovePrevious();

        Assert.False(Directory.Exists(writer.PackageFolder));
    }

    [Fact]
    public void RefusesToDeleteSomeoneElsesPackage()
    {
        var folder = Path.Combine(_root, "pkg");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "manifest.json"), JsonSerializer.Serialize(new { creator = "someone" }));

        Assert.Throws<InvalidOperationException>(() => new CommunityPackageWriter(folder).RemovePrevious());
        Assert.True(Directory.Exists(folder));
    }
}

public class BridgeObjectFileTests
{
    [Fact]
    public void BridgeIsAppendedToTheObjectFiles()
    {
        var template = FltDocument.Parse("""
            [ObjectFile]
            NbFiles=1
            File.0=Missions\Asobo\FreeFlights\FreeFlight\FreeFlight
            [SimVars.0]
            SimOnGround=True
            """);
        var flt = ActivityFlightBuilder.Build(template, FltDocument.Parse("[SimVars.0]\nSimOnGround=True\n"),
            new("t", "d", "g", "s", "pkg", "B", "L", [ActivityPackageBuilder.BridgeObjectFile]));

        Assert.Equal("2", flt.Get("ObjectFile", "NbFiles"));
        Assert.Equal(ActivityPackageBuilder.BridgeObjectFile, flt.Get("ObjectFile", "File.1"));
    }
}

/// <summary>The Baron G58 and 737 MAX 8 templates (saved from the MSFS 2024 EFB) and the activities built from them.</summary>
public class AircraftTemplateTests
{
    public static IEnumerable<object[]> Aircraft() =>
        // the C172 G1000 (§7) once its flights are saved from the author's MSFS; the others always
        RodMachado.Lessons.AircraftProfile.All
            .Where(p => p != RodMachado.Lessons.AircraftProfile.C172G1000 || ActivityPackageBuilder.HasTemplates(p))
            .Select(p => new object[] { p.Id });

    [Fact]
    public void OnlyTheC172G1000MayWaitForItsTemplates() =>
        Assert.All(RodMachado.Lessons.AircraftProfile.All.Where(p => p != RodMachado.Lessons.AircraftProfile.C172G1000),
            p => Assert.True(ActivityPackageBuilder.HasTemplates(p), p.Id));

    [Theory]
    [MemberData(nameof(Aircraft))]
    public void EveryAircraftHasAGroundAndACruiseTemplateOfItsOwnAircraft(string id)
    {
        var profile = RodMachado.Lessons.AircraftProfile.All.Single(p => p.Id == id);
        var (groundName, cruiseName) = ActivityPackageBuilder.TemplateNames(profile);
        var ground = ActivityPackageBuilder.LoadTemplate(groundName);
        var cruise = ActivityPackageBuilder.LoadTemplate(cruiseName);

        Assert.True(profile.MatchesTitle(ground.Get("Sim.0", "Sim") ?? ""), $"{groundName}: {ground.Get("Sim.0", "Sim")}");
        Assert.True(profile.MatchesTitle(cruise.Get("Sim.0", "Sim") ?? ""), $"{cruiseName}: {cruise.Get("Sim.0", "Sim")}");
        // the C172 "ground" template (C172ClassicInFlight) is an in-flight save: its ground starts are moved by the builder
        if (profile.Id != RodMachado.Lessons.AircraftProfile.C172Classic.Id)
            Assert.Equal("True", ground.Get("SimVars.0", "SimOnGround"));
        Assert.Equal("False", cruise.Get("SimVars.0", "SimOnGround"));
        Assert.Equal("True", cruise.Get("AutoPilot.0", "MasterSwitch"));
        // the C172 G1000 cruise (6/12) was saved with the GFC 700 in ROL + ALT: the builder writes the autopilot modes of
        // the FSX flight anyway
        if (profile != RodMachado.Lessons.AircraftProfile.C172G1000)
            Assert.Equal("True", cruise.Get("AutoPilot.0", "HeadingLock"));
        Assert.Equal("True", cruise.Get("AutoPilot.0", "AltitudeLock"));
        Assert.NotNull(ground.Section("Engine Parameters.1.0"));
        Assert.Equal(profile.Engines > 1, ground.Section("Engine Parameters.2.0") is not null);
        // the template is a free flight: the builder turns it into an activity
        Assert.NotNull(ground.Section("ObjectFile"));
    }

    [Fact]
    public void TheCruiseStateKeepsTheTwoEnginesOfTheTwinTemplates()
    {
        foreach (var profile in RodMachado.Lessons.AircraftProfile.All.Where(p => p.Engines > 1))
        {
            var (groundName, cruiseName) = ActivityPackageBuilder.TemplateNames(profile);
            var merged = ActivityPackageBuilder.WithAircraftState(
                ActivityPackageBuilder.LoadTemplate(groundName), ActivityPackageBuilder.LoadTemplate(cruiseName));
            var cruise = ActivityPackageBuilder.LoadTemplate(cruiseName);
            Assert.Equal("False", merged.Get("SimVars.0", "SimOnGround"));
            Assert.Equal(cruise.Get("Engine Parameters.2.0", "ThrottleLeverPct"), merged.Get("Engine Parameters.2.0", "ThrottleLeverPct"));
        }
    }

    [Fact]
    public void OnlyTheC172TakesTheHandsOffTrim()
    {
        const string template = "[SimVars.0]\nSimOnGround=False\n[Controls.0]\nElevatorTrim=061.00\nElevatorTrimAngle=7.5\n";
        const string fsx = "[SimVars.0]\nAltitude=+008100.00\nZVelBodyAxis=256.3\nSimOnGround=False\n[Controls.0]\nElevatorTrim=050.00\n";
        var texts = new ActivityFlightBuilder.Texts("t", "d", "g", "s", "pkg", "B", "L", HandsOffTrim: false);

        var flt = ActivityFlightBuilder.Build(FltDocument.Parse(template), FltDocument.Parse(fsx), texts);

        Assert.Equal("7.5", flt.Get("Controls.0", "ElevatorTrimAngle"));
        Assert.Equal("061.00", flt.Get("Controls.0", "ElevatorTrim"));
    }

    [Fact]
    public void TheLeversOfTheSecondEngineComeFromTheFsxFlight()
    {
        const string template = "[SimVars.0]\nSimOnGround=False\n[Engine Parameters.1.0]\nThrottleLeverPct=0.5\nMixtureLeverPct=1\n[Engine Parameters.2.0]\nThrottleLeverPct=0.5\nMixtureLeverPct=1\n";
        const string fsx = "[SimVars.0]\nSimOnGround=False\n[Engine Parameters.1.0]\nThrottleLeverPct=0.9\n[Engine Parameters.2.0]\nThrottleLeverPct=0.8\n";

        var flt = ActivityFlightBuilder.Build(FltDocument.Parse(template), FltDocument.Parse(fsx),
            new("t", "d", "g", "s", "pkg", "B", "L"));

        Assert.Equal("0.9", flt.Get("Engine Parameters.1.0", "ThrottleLeverPct"));
        Assert.Equal("0.8", flt.Get("Engine Parameters.2.0", "ThrottleLeverPct"));
    }

    /// <summary>
    /// ATP 1 (22/11): the 737 MAX did not rotate with the trim of its ground template (-1.67°, nose down). Ground starts
    /// of the 737 get the profile's takeoff trim; the other aircraft keep theirs (C172 and G58 unchanged).
    /// </summary>
    [Fact]
    public void The737GroundStartGetsTheTakeoffTrim()
    {
        var profile = RodMachado.Lessons.AircraftProfile.Boeing737Max8;
        var ground = ActivityPackageBuilder.LoadTemplate(ActivityPackageBuilder.TemplateNames(profile).Ground);
        Assert.Equal("-1.670023798942565918", ground.Get("Controls.0", "ElevatorTrimAngle"));
        const string fsx = "[SimVars.0]\nSimOnGround=True\n[Controls.0]\nElevatorTrim=049.34\nFlapsHandle=000.00\n";

        var flt = ActivityFlightBuilder.Build(ground, FltDocument.Parse(fsx), new("t", "d", "g", "s", "pkg", "B", "L",
            HandsOffTrim: false, TakeoffTrimDegrees: profile.TakeoffTrimDegrees, ElevatorTrimPercentPerDegree: profile.ElevatorTrimPercentPerDegree));

        Assert.Equal("0.7", flt.Get("Controls.0", "ElevatorTrimAngle"));
        Assert.Equal("052.33", flt.Get("Controls.0", "ElevatorTrim"));
        Assert.Equal("052.33", flt.Get("LocalVars.0", "WT_FILTERED_PITCH_TRIM_PERCENT"));
        Assert.Null(RodMachado.Lessons.AircraftProfile.C172Classic.TakeoffTrimDegrees);
        Assert.Null(RodMachado.Lessons.AircraftProfile.BaronG58.TakeoffTrimDegrees);
    }

    /// <summary>Every lesson of the catalog (C172, Commercial, ATP, solo flights) builds with the templates of its aircraft (needs FSX_ROOT).</summary>
    [Fact]
    public void EveryLessonBuildsWithItsAircraftTemplates()
    {
        var root = new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(r => !string.IsNullOrEmpty(r) && Directory.Exists(r));
        if (root is null) return;
        var lessonsFolder = Path.Combine(root, "lessons");

        foreach (var lesson in LessonCatalog.Published)
        {
            var path = FsxInstallation.ResolveCaseInsensitive(lessonsFolder, lesson.FsxFlight);
            Assert.True(path is not null, $"{lesson.Id}: {lesson.FsxFlight} not found");
            var fsx = FltDocument.Load(path!);
            var (groundName, cruiseName) = ActivityPackageBuilder.TemplateNames(lesson.Profile);
            var ground = ActivityPackageBuilder.LoadTemplate(groundName);
            var cruise = ActivityPackageBuilder.WithAircraftState(ground, ActivityPackageBuilder.LoadTemplate(cruiseName));
            var inAir = ActivityFlightBuilder.StartsInTheAir(fsx);

            var flt = ActivityFlightBuilder.Build(inAir ? cruise : ground, fsx,
                new("t", "d", "g", "s", "pkg", "B", "L", HandsOffTrim: lesson.Profile.Id == RodMachado.Lessons.AircraftProfile.C172Classic.Id,
                    TakeoffTrimDegrees: lesson.Profile.TakeoffTrimDegrees, ElevatorTrimPercentPerDegree: lesson.Profile.ElevatorTrimPercentPerDegree));

            Assert.True(lesson.Profile.MatchesTitle(flt.Get("Sim.0", "Sim") ?? ""), $"{lesson.Id}: aircraft {flt.Get("Sim.0", "Sim")}");
            Assert.Equal(inAir ? "False" : "True", flt.Get("SimVars.0", "SimOnGround"));
            Assert.NotNull(ActivityFlightBuilder.ParseCoordinate(flt.Get("SimVars.0", "Latitude")!));
            if (inAir) Assert.NotNull(flt.Get("SimVars.0", "ZVelBodyAxis_IAS"));
            // the 737 never starts on the ground trimmed nose down again
            if (!inAir && lesson.Profile.TakeoffTrimDegrees is { } trim)
                Assert.Equal(trim.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), flt.Get("Controls.0", "ElevatorTrimAngle"));
        }
    }
}


// Lesson bench 30/11/2026: Student 3's flight has [AutoPilot], not [AutoPilot.0]; synthetic inputs, no Microsoft content.
public class FsxAutopilotSectionTests
{
    [Fact]
    public void ReadsAutoPilotDotZeroFirstThenTheOlderSection()
    {
        var old = FltDocument.Parse("[AutoPilot]\nMasterSwitch=True\nHeadingValue=350\n");
        Assert.Equal("350", ActivityFlightBuilder.FsxAutopilot(old)?.Get("HeadingValue"));
        var both = FltDocument.Parse("[AutoPilot]\nHeadingValue=350\n\n[AutoPilot.0]\nHeadingValue=180\n");
        Assert.Equal("180", ActivityFlightBuilder.FsxAutopilot(both)?.Get("HeadingValue"));
        Assert.Null(ActivityFlightBuilder.FsxAutopilot(FltDocument.Parse("[Main]\nTitle=A\n")));
    }
}

/// <summary>The FSX solo flights (4/12/2026): armed failures, radios changed for MSFS, the global weather of their files.</summary>
public class SoloFlightAssetsTests
{
    private static string? FsxRoot() =>
        new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(r => !string.IsNullOrEmpty(r) && Directory.Exists(Path.Combine(r, "lessons")));

    [Fact]
    public void ReadsTheArmedEngineFailuresOfAFlight()
    {
        var flt = FltDocument.Parse(
            "[SystemFailure0.0]\nID=D8E878B03ED5314E80CD7F7C8E88914D\nSubIndex=0\nArmed=True\nArmedFailureFromTime=60\nArmedFailureToTime=180\n\n" +
            "[SystemFailure1.0]\nID=D8E878B03ED5314E80CD7F7C8E88914D\nSubIndex=1\nArmed=True\nArmedFailureFromTime=120\nArmedFailureToTime=240\n\n" +
            "[SystemFailure2.0]\nID=6415DB341282EE46A3B2CB3B3E95AC4E\nSubIndex=1\nArmed=False\nArmedFailureFromTime=10\nArmedFailureToTime=10\n\n" +
            "[SystemFailure3.0]\nID=D8E878B03ED5314E80CD7F7C8E88914D\nSubIndex=1\nArmed=False\nArmedFailureFromTime=10\nArmedFailureToTime=10\n");
        var failures = ArmedFailures.Engines(flt);
        Assert.Equal([new ArmedFailures.EngineFailure(0, 60, 180), new ArmedFailures.EngineFailure(1, 120, 240)], failures);
        Assert.Empty(ArmedFailures.Engines(FltDocument.Parse("[Main]\nTitle=x\n")));
    }

    [Fact]
    public void TheMcChordVorCourseIsSevenDegreesHigherInTheSoloFlights()
    {
        Assert.Equal("31", RodMachado.FsxAssets.Patches.StartCorrections.Radios("Solo/Solo-Inst-VOR.FLT")["OBS2"]);
        Assert.Equal("31", RodMachado.FsxAssets.Patches.StartCorrections.Radios(@"Solo\Solo-Inst-Scan.flt")["OBS2"]);
        Assert.Empty(RodMachado.FsxAssets.Patches.StartCorrections.Radios("instr/Lesson 1.flt"));
    }

    /// <summary>The GLOB block of a per-station file, synthetic: the 140-byte layout shifted by 12, with or without a cloud.</summary>
    [Fact]
    public void DecodesTheGlobalBlockOfAPerStationFile()
    {
        byte[] Block(bool cloud)
        {
            var d = new byte[400];
            var g = 32;
            System.Text.Encoding.ASCII.GetBytes("GLOB").CopyTo(d, g);
            void F(int o, float v) => BitConverter.GetBytes(v).CopyTo(d, g + o);
            void I(int o, int v) => BitConverter.GetBytes(v).CopyTo(d, g + o);
            I(4, 1); F(8, 609.6f); F(12, 8); F(20, 300.4f); F(36, cloud ? 402.34f : 241401f);
            var tail = 52;
            if (cloud)
            {
                I(48, 9); F(52, 1500); F(56, 3328); I(64, 8); I(76, 1); F(80, -457); I(84, 1);
                tail = 96;
            }
            F(tail, 15); F(tail + 16, 1013.2f);
            return d;
        }
        var clear = FsxWeather.TryParseStations(Block(false))!;
        Assert.Null(clear.Cloud);
        Assert.Equal(8, clear.WindSpeedKnots, 1);
        Assert.Equal(300.4, clear.WindDirectionDegrees, 1);
        Assert.Equal(1013.2, clear.PressureHpa, 1);
        var imc = FsxWeather.TryParseStations(Block(true))!;
        Assert.Equal(FsxCloudType.Cumulus, imc.Cloud!.Type);
        Assert.Equal(8, imc.Cloud.CoverageOktas);
        Assert.Equal(FsxPrecipitation.Rain, imc.Cloud.Precipitation);
        Assert.Equal(15, imc.TemperatureCelsius, 1);
        Assert.Equal(402.3, imc.VisibilityMeters, 1);
        Assert.Null(FsxWeather.TryParseStations(new byte[100]));
    }

    /// <summary>The real solo files (needs FSX_ROOT): Xwind has its 8 knot west wind, Scan its low overcast, the others are clear.</summary>
    [Fact]
    public void TheSoloFlightsGetTheWeatherOfTheirFiles()
    {
        if (FsxRoot() is not { } root) return;
        FsxWeather W(string name) => FsxWeather.TryParseStations(File.ReadAllBytes(Path.Combine(root, "lessons", "Solo", name)))!;
        var xwind = W("Solo-Private-Xwind.WX");
        Assert.Equal(8, xwind.WindSpeedKnots, 1);
        Assert.InRange(xwind.WindDirectionDegrees, 270, 310);
        var scan = W("Solo-Inst-Scan.WX");
        Assert.Equal(8, scan.Cloud!.CoverageOktas);
        Assert.True(scan.VisibilityMeters < 1000);
        foreach (var lesson in LessonCatalog.Solo)
        {
            var wx = FsxInstallation.ResolveCaseInsensitive(Path.Combine(root, "lessons"), Path.ChangeExtension(lesson.FsxFlight, ".WX"));
            Assert.True(wx is not null, lesson.Id);
            Assert.NotNull(FsxWeather.TryParseStations(File.ReadAllBytes(wx!)));
        }
    }

    /// <summary>A solo flight's page has an article, not a length: no minutes from it (it read "the 290 degree course").</summary>
    [Fact]
    public void ASoloFlightGetsNoDurationFromItsPage()
    {
        const string page = """<p class="SubHead">Direct</p><P>Track inbound on the 290 degree course and enter holding.</P>""";
        Assert.Equal(290, BriefingConverter.DurationMinutes(page));
        var solo = LessonCatalog.Find("Solo_Instrument_HoldingDirect")!;
        Assert.Null(ActivityPackageBuilder.Duration(solo, page));
        const string briefing = """<p class="SubHead">ESTIMATED TIME TO COMPLETE</p><P>About 20 minutes</P>""";
        Assert.Equal(20, ActivityPackageBuilder.Duration(LessonCatalog.Find("Student_Lesson06a")!, briefing));
        Assert.Null(ActivityPackageBuilder.Duration(LessonCatalog.Find("Student_Lesson06a")!, null));
    }

    /// <summary>The pictures of an activity (5/12, draft A): sizes, level label, title without "Lesson N:".</summary>
    [Fact]
    public void TheActivityPicturesHaveTheMenuSizesAndLabels()
    {
        Assert.Equal("STUDENT PILOT  ·  LESSON 6A", ActivityImages.LabelFor(LessonCatalog.Find("Student_Lesson06a")!));
        Assert.Equal("INSTRUMENT RATING  ·  CHECKRIDE", ActivityImages.LabelFor(LessonCatalog.Find("Instrument_Checkride")!));
        Assert.Equal("SOLO FLIGHT", ActivityImages.LabelFor(LessonCatalog.Find("Solo_ATP_Landing")!));
        Assert.Equal("Straight and Level Flight", ActivityImages.TitleFor("Student Lesson 1: Straight and Level Flight"));
        Assert.Equal("Volo rettilineo", ActivityImages.TitleFor("Lezione 1: Volo rettilineo"));
        Assert.Equal("Checkride", ActivityImages.TitleFor("Checkride"));

        var chart = new RodMachado.Lessons.MapData();
        chart.Airports.Add(new RodMachado.Lessons.MapAirport("KPWT", "Bremerton", 47.49, -122.76,
            [new RodMachado.Lessons.MapRunway("02", "20", 47.49, -122.76, 1826, 46, 20, 4, false)]));
        chart.Navaids.Add(new RodMachado.Lessons.MapNavaid("NDB", "PWT", "K1", 206, 47.49, -122.77));
        var folder = Path.Combine(Path.GetTempPath(), "rml-art-" + Guid.NewGuid().ToString("N"));
        try
        {
            var art = new ActivityImages.Art("STUDENT PILOT  ·  LESSON 1", "A title long enough to go on two lines of the picture, surely",
                ActivityImages.LevelColor("Student Pilot"), 47.39, -122.85, 210, 190, 5000, false);
            ActivityImages.Write(folder, art, chart, null);
            foreach (var (name, w, h) in new[] { ("briefing.jpg", 3840, 2160), ("loading.jpg", 3840, 2160), ("Activity_Widget.jpg", 816, 626) })
            {
                using var image = SkiaSharp.SKBitmap.Decode(Path.Combine(folder, name));
                Assert.Equal((w, h), (image.Width, image.Height));
            }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    /// <summary>Rod's order in the menu (5/12): numbered groups, and [Main] Difficulty inside each group.</summary>
    [Fact]
    public void TheMenuFollowsRodsOrder()
    {
        Assert.Equal("1. Student Pilot", LessonCatalog.MenuSubGroup(LessonCatalog.Find("Student_Lesson07")!));
        Assert.Equal("5. Airline Transport Pilot", LessonCatalog.MenuSubGroup(LessonCatalog.Find("ATP_Checkride")!));
        Assert.Equal("6. Solo Flights", LessonCatalog.MenuSubGroup(LessonCatalog.Find("Solo_ATP_Landing")!));
        Assert.Equal(1, LessonCatalog.Order(LessonCatalog.Find("Student_Lesson01")!));
        Assert.True(LessonCatalog.Order(LessonCatalog.Find("Student_Lesson06b")!) < LessonCatalog.Order(LessonCatalog.Find("Student_Lesson07")!));
        Assert.True(LessonCatalog.Order(LessonCatalog.Find("Solo_Private_SteepTurns")!) < LessonCatalog.Order(LessonCatalog.Find("Solo_ATP_Takeoff")!));
        Assert.Equal(LessonCatalog.Published.Count, LessonCatalog.Published.Select(LessonCatalog.Order).Distinct().Count());
    }
}
