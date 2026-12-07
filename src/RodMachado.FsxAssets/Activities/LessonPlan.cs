using RodMachado.Lessons;

namespace RodMachado.FsxAssets.Activities;

/// <summary>The editions of MSFS 2024 (fasi finali §7).</summary>
public enum MsfsEdition { Standard, Deluxe, PremiumDeluxe, Aviator }

/// <summary>
/// Which lessons the installer publishes, and with which aircraft, for the user's edition of MSFS 2024 and the aircraft
/// found in it (fasi finali §7, 6/12):
/// <list type="bullet">
/// <item>C172 lessons (Student, Private, Instrument, C172 solo flights): the C172 Classic, or the C172 G1000 when the Classic
/// is missing, with a warning in the setup and in the lessons;</item>
/// <item>Commercial (and its solo flights): the Baron G58, else not installed;</item>
/// <item>ATP (and its solo flights): the 737 MAX 8, else not installed.</item>
/// </list>
/// What each edition has comes from the official store lists (Steam and Xbox, read 6/12/2026): the Standard edition has the
/// "Cessna 172 Skyhawk (GP)" (the G1000) and the "Boeing 737 MAX 8"; the Deluxe edition adds the "Beechcraft Baron G58" and
/// the "Cessna 172 (SP)" (the Classic, steam gauges); Premium Deluxe and Aviator include all the Deluxe aircraft. An
/// aircraft found in the user's packages counts whatever the edition (bought on the Marketplace, or given to the owners of
/// MSFS 2020 Deluxe and Premium Deluxe).
/// </summary>
public static class LessonPlan
{
    /// <summary>A lesson of the plan: the aircraft it is flown with, or null when it is not installed (Note says why).</summary>
    public sealed record Planned(LessonDefinition Lesson, AircraftProfile? Flown, string? Note);

    /// <summary>A line of the summary: a level (and aircraft) of the menu, how many lessons, and what happens to them.</summary>
    public sealed record Row(string Level, int Lessons, string Status, string Text);

    public static IReadOnlyList<MsfsEdition> Editions { get; } = [MsfsEdition.Standard, MsfsEdition.Deluxe, MsfsEdition.PremiumDeluxe, MsfsEdition.Aviator];

    /// <summary>True when the edition comes with the aircraft (AircraftProfile.Id).</summary>
    public static bool Includes(MsfsEdition edition, string aircraftId) => aircraftId switch
    {
        "C172" or "BaronG58" => edition >= MsfsEdition.Deluxe,
        _ => true,
    };

    public static string Name(MsfsEdition edition) => edition switch
    {
        MsfsEdition.PremiumDeluxe => "Premium Deluxe",
        _ => edition.ToString(),
    };

    /// <summary>The value of --edition and of settings.json.</summary>
    public static string Key(MsfsEdition edition) => edition switch
    {
        MsfsEdition.PremiumDeluxe => "premium",
        _ => edition.ToString().ToLowerInvariant(),
    };

    public static MsfsEdition? Parse(string? text) => text?.Trim().ToLowerInvariant().Replace(" ", "").Replace("-", "") switch
    {
        "standard" => MsfsEdition.Standard,
        "deluxe" => MsfsEdition.Deluxe,
        "premium" or "premiumdeluxe" => MsfsEdition.PremiumDeluxe,
        "aviator" => MsfsEdition.Aviator,
        _ => null,
    };

    /// <summary>
    /// The edition the aircraft found suggest: the C172 Classic or the Baron G58 → Deluxe (the higher editions give the
    /// same lessons); none of them → Standard; nothing readable → null.
    /// </summary>
    public static MsfsEdition? Guess(IReadOnlyDictionary<string, bool?> owned)
    {
        if (owned.Values.All(v => v is null)) return null;
        return owned.GetValueOrDefault("C172") == true || owned.GetValueOrDefault("BaronG58") == true ? MsfsEdition.Deluxe : MsfsEdition.Standard;
    }

    /// <summary>True when the user has the aircraft: in the edition, or found among the packages.</summary>
    public static bool Has(MsfsEdition edition, IReadOnlyDictionary<string, bool?> owned, string aircraftId) =>
        Includes(edition, aircraftId) || owned.GetValueOrDefault(aircraftId) == true;

    /// <summary>The published lessons, each with its aircraft or the reason it is left out.</summary>
    /// <param name="g1000Ready">The flights of the C172 G1000 are in this version (ActivityPackageBuilder.HasTemplates).</param>
    public static IReadOnlyList<Planned> For(MsfsEdition edition, IReadOnlyDictionary<string, bool?> owned, bool g1000Ready)
    {
        var classic = Has(edition, owned, "C172");
        var g1000 = Has(edition, owned, "C172G1000");
        var plan = new List<Planned>();
        foreach (var lesson in LessonCatalog.Published)
        {
            if (lesson.Aircraft == "C172")
            {
                if (classic) plan.Add(new(lesson, AircraftProfile.C172Classic, null));
                else if (g1000 && g1000Ready) plan.Add(new(lesson, AircraftProfile.C172G1000, "with the Cessna 172 G1000: your MSFS 2024 has no Cessna 172 Classic"));
                else plan.Add(new(lesson, null, g1000
                    ? "your MSFS 2024 has no Cessna 172 Classic, and the lessons with the G1000 are not in this version yet"
                    : "your MSFS 2024 has no Cessna 172"));
                continue;
            }
            var profile = AircraftProfile.FindById(lesson.Aircraft)!;
            plan.Add(Has(edition, owned, profile.Id)
                ? new(lesson, profile, null)
                : new(lesson, null, $"your MSFS 2024 has no {profile.MsfsName} ({Where(profile.Id)})"));
        }
        return plan;
    }

    private static string Where(string aircraftId) => Includes(MsfsEdition.Standard, aircraftId)
        ? "Standard edition and up"
        : "Deluxe edition and up, or bought on the Marketplace";

    /// <summary>
    /// False when every edition gives the same lessons with the same aircraft: the aircraft found in the user's MSFS 2024
    /// already decide everything (7/12: the setup then shows them instead of a drop-down that changes nothing).
    /// </summary>
    public static bool EditionMatters(IReadOnlyDictionary<string, bool?> owned, bool g1000Ready)
    {
        string Text(MsfsEdition e) => string.Join("|", Summary(For(e, owned, g1000Ready)).Select(r => $"{r.Level}/{r.Status}/{r.Text}"));
        return Editions.Select(Text).Distinct().Count() > 1;
    }

    /// <summary>The names of the lesson aircraft found in the user's MSFS 2024 (setup page).</summary>
    public static IReadOnlyList<string> FoundNames(IReadOnlyDictionary<string, bool?> owned) =>
        AircraftProfile.All.Where(p => owned.GetValueOrDefault(p.Id) == true).Select(p => p.MsfsName).ToList();

    /// <summary>The C172 the plan flies (the G1000 when the Classic is missing), or null when no C172 lesson is installed.</summary>
    public static AircraftProfile? C172Of(IReadOnlyList<Planned> plan) =>
        plan.FirstOrDefault(p => p.Lesson.Aircraft == "C172" && p.Flown is not null)?.Flown;

    /// <summary>
    /// The summary of the setup page and of the installer: one line per level of the menu and aircraft, in the order of
    /// the menu. Status: "ok" (installed), "g1000" (installed with the C172 G1000), "skip" (not installed).
    /// </summary>
    public static IReadOnlyList<Row> Summary(IReadOnlyList<Planned> plan) =>
        plan.GroupBy(p => (p.Lesson.Level, p.Lesson.Aircraft))
            .Select(g =>
            {
                var first = g.First();
                var status = first.Flown is null ? "skip" : first.Flown.Id == AircraftProfile.C172G1000.Id ? "g1000" : "ok";
                var aircraft = first.Flown?.MsfsName ?? (AircraftProfile.Resolve(first.Lesson.Aircraft) ?? AircraftProfile.C172Classic).MsfsName;
                var text = status switch
                {
                    "ok" => aircraft,
                    "g1000" => "Cessna 172 Skyhawk (G1000): your MSFS 2024 has no Cessna 172 Classic. Rod describes the classic "
                               + "instruments: the lessons tell you where they are on the G1000",
                    _ => "Not installed: " + first.Note,
                };
                return new Row(g.Key.Level, g.Count(), status, text);
            })
            .ToList();
}
