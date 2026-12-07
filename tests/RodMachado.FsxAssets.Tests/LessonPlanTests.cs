using RodMachado.FsxAssets.Activities;
using RodMachado.Lessons;

namespace RodMachado.FsxAssets.Tests;

/// <summary>The edition of MSFS 2024 and the lessons it gets (fasi finali §7).</summary>
public class LessonPlanTests
{
    private static Dictionary<string, bool?> Owned(bool? classic, bool? g1000, bool? baron, bool? b737) =>
        new() { ["C172"] = classic, ["C172G1000"] = g1000, ["BaronG58"] = baron, ["B737Max8"] = b737 };

    [Fact]
    public void TheStandardEditionFliesTheC172G1000AndHasNoCommercialLessons()
    {
        var plan = LessonPlan.For(MsfsEdition.Standard, Owned(false, true, false, true), g1000Ready: true);
        Assert.All(plan.Where(p => p.Lesson.Aircraft == "C172"), p => Assert.Equal(AircraftProfile.C172G1000, p.Flown));
        Assert.All(plan.Where(p => p.Lesson.Aircraft == "BaronG58"), p =>
        {
            Assert.Null(p.Flown);
            Assert.Contains("Baron G58", p.Note);
        });
        Assert.All(plan.Where(p => p.Lesson.Aircraft == "B737Max8"), p => Assert.Equal(AircraftProfile.Boeing737Max8, p.Flown));
        Assert.Equal(AircraftProfile.C172G1000, LessonPlan.C172Of(plan));
        var summary = LessonPlan.Summary(plan);
        Assert.Equal("g1000", summary.First().Status);
        Assert.Contains(summary, r => r.Level == "Commercial Pilot" && r.Status == "skip");

        // without the G1000 flights in this version, the C172 lessons are left out (never a lesson that cannot start)
        var notReady = LessonPlan.For(MsfsEdition.Standard, Owned(false, true, false, true), g1000Ready: false);
        Assert.All(notReady.Where(p => p.Lesson.Aircraft == "C172"), p => Assert.Null(p.Flown));
        Assert.Null(LessonPlan.C172Of(notReady));
    }

    [Fact]
    public void AnAirplaneFoundCountsWhateverTheEditionAndTheEditionCountsWhateverIsFound()
    {
        // Standard with the Classic and the Baron bought on the Marketplace: everything, with the Classic
        var bought = LessonPlan.For(MsfsEdition.Standard, Owned(true, true, true, true), g1000Ready: false);
        Assert.All(bought, p => Assert.NotNull(p.Flown));
        Assert.Equal(AircraftProfile.C172Classic, LessonPlan.C172Of(bought));
        // Deluxe chosen and nothing readable: everything (as before §7)
        var deluxe = LessonPlan.For(MsfsEdition.Deluxe, Owned(null, null, null, null), g1000Ready: false);
        Assert.All(deluxe, p => Assert.NotNull(p.Flown));
        Assert.Equal(LessonCatalog.Published.Count, deluxe.Count);
        Assert.All(LessonPlan.Editions.Skip(1), e => Assert.Equal(
            LessonPlan.Summary(deluxe), LessonPlan.Summary(LessonPlan.For(e, Owned(null, null, null, null), false))));
    }

    [Fact]
    public void TheEditionIsGuessedFromTheAirplanesAndReadBack()
    {
        Assert.Equal(MsfsEdition.Deluxe, LessonPlan.Guess(Owned(true, true, true, true)));
        Assert.Equal(MsfsEdition.Standard, LessonPlan.Guess(Owned(false, true, false, true)));
        Assert.Null(LessonPlan.Guess(Owned(null, null, null, null)));
        Assert.All(LessonPlan.Editions, e => Assert.Equal(e, LessonPlan.Parse(LessonPlan.Key(e))));
        Assert.Equal(MsfsEdition.PremiumDeluxe, LessonPlan.Parse("Premium Deluxe"));
        Assert.Null(LessonPlan.Parse("gold"));
    }

    [Fact]
    public void TheG1000LessonsSayItFirstInTheDifferences()
    {
        Assert.Equal("Cessna 172 G1000", LessonDifferences.GeneralFor(AircraftProfile.C172G1000)[0].When);
        Assert.DoesNotContain(LessonDifferences.GeneralFor(AircraftProfile.C172Classic), i => i.When == "Cessna 172 G1000");
        Assert.True(AircraftProfile.C172G1000.IsC172);
        Assert.Equal(AutopilotKind.Gfc700, AircraftProfile.C172G1000.Autopilot);
    }

    [Fact]
    public void TheEditionMattersOnlyWhenTheAircraftFoundDoNotDecide()
    {
        // 7/12: all the lesson aircraft found → every edition gives the same lessons, the setup shows the aircraft
        Assert.False(LessonPlan.EditionMatters(Owned(true, true, true, true), true));
        Assert.Equal(["Cessna 172 Skyhawk (Classic)", "Beechcraft Baron G58", "Boeing 737 MAX 8", "Cessna 172 Skyhawk (G1000)"],
            LessonPlan.FoundNames(Owned(true, true, true, true)));
        // the Classic and the Baron missing: Standard and Deluxe differ, the drop-down stays
        Assert.True(LessonPlan.EditionMatters(Owned(false, true, false, true), true));
        Assert.Equal(["Boeing 737 MAX 8", "Cessna 172 Skyhawk (G1000)"], LessonPlan.FoundNames(Owned(false, true, false, true)));
        // packages not readable: only the edition can tell
        Assert.True(LessonPlan.EditionMatters(Owned(null, null, null, null), true));
        Assert.Empty(LessonPlan.FoundNames(Owned(null, null, null, null)));
    }
}
