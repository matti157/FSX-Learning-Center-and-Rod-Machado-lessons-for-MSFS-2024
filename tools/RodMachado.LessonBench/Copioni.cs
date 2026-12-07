namespace RodMachado.LessonBench;

/// <summary>
/// What a student knows from the chart and the briefing page and the robot cannot read from Rod's texts: per lesson, by
/// script state. Written from the FSX scripts (where the checks are), only where the generic robot is not enough.
/// </summary>
public static class Copioni
{
    private static readonly Dictionary<string, Dictionary<string, double>> Plan = new(StringComparer.OrdinalIgnoreCase)
    {
        // VOR approach to KSEA on the 338 course (Rating Checkride.abl): FACTS D17 5000, MILLT D11 3000, the NDB D4.3 1600,
        // MDA 840 to the VOR, missed approach: climb to 2100 on the 339 course
        ["Instrument_Checkride"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["CaseDesc1"] = 5000, ["CaseDesc1_1"] = 3000, ["CaseDesc1_2"] = 3000, ["CaseDesc2"] = 1600,
            ["CaseDesc2_1"] = 860, ["CaseDesc2_2"] = 860, ["CaseApp1"] = 2100, ["CaseApp2"] = 2100,
        },
    };

    private static readonly Dictionary<string, HashSet<string>> TrackStates = new(StringComparer.OrdinalIgnoreCase)
    {
        // the 338 course inbound to SEA, then the published missed approach on the 339 course outbound
        ["Instrument_Checkride"] = new(StringComparer.OrdinalIgnoreCase) { "CaseDesc1", "CaseDesc1_2", "CaseDesc2", "CaseDesc2_1", "CaseDesc2_2", "CaseApp1", "CaseApp2" },
    };

    /// <summary>States where the student flies the NAV1 needle (course on the OBS) whatever the texts say.</summary>
    public static Func<string, bool>? Track(string lessonId) =>
        TrackStates.TryGetValue(lessonId, out var t) ? t.Contains : null;

    /// <summary>The takeoff configuration the checkride expects (ATP checkride: "configure for takeoff").</summary>
    public static Action<BenchSim>? TakeoffConfig(string lessonId) => lessonId switch
    {
        // landing lights on, flaps 5 (index 3), autobrake RTO, 95 % N1
        "ATP_Checkride" => s => { s.LandingLights = 1; s.Flaps = 3; s.Autobrake = 0; },
        _ => null,
    };

    /// <summary>Takeoff power as N1 percent, when the lesson asks for a setting rather than full power.</summary>
    public static double? TakeoffN1(string lessonId) => lessonId == "ATP_Checkride" ? 95 : null;

    public static Func<string, double?>? Altitudes(string lessonId) =>
        Plan.TryGetValue(lessonId, out var p) ? state => p.TryGetValue(state, out var a) ? a : null : null;
}
