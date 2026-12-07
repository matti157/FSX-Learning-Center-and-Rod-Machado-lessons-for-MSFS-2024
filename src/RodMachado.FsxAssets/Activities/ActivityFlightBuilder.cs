using System.Globalization;
using RodMachado.FsxAssets.Flights;

namespace RodMachado.FsxAssets.Activities;

/// <summary>
/// Builds an MSFS 2024 activity .FLT: starts from a flight saved in MSFS 2024 (template)
/// and applies the start situation of an FSX lesson .flt plus the sections that turn a
/// free flight into an activity listed under Activities > Custom content.
/// </summary>
public static class ActivityFlightBuilder
{
    public sealed record Texts(string Title, string Description, string MenuGroup, string MenuSubGroup,
                               string PackageName, string BriefingKey, string LoadingKey,
                               IReadOnlyList<string>? ExtraObjectFiles = null, bool ShiftToMsfsKpwt = false,
                               double MoveStartBackNm = 0, (double Lat, double Lon)? StartPosition = null,
                               bool HandsOffTrim = true, double? TakeoffTrimDegrees = null,
                               double ElevatorTrimPercentPerDegree = 2.27,
                               int? DurationMinutes = null, string FirstFlightState = "FREEFLIGHT", int Order = 0,
                               bool ConditionsInsteadOfDuration = false);

    private static readonly string[] SimVarKeys =
    [
        "Latitude", "Longitude", "Altitude", "Pitch", "Bank", "Heading",
        "PVelBodyAxis", "BVelBodyAxis", "HVelBodyAxis", "XVelBodyAxis", "YVelBodyAxis", "ZVelBodyAxis", "SimOnGround",
    ];

    private static readonly string[] AutopilotKeys =
    [
        "MasterSwitch", "WingLeveler", "Nav1Lock", "HeadingLock", "HeadingValue", "AltitudeLock", "AltitudeValue",
        "AttitudeHold", "AirspeedHold", "AirspeedValue", "VerticalSpeedHold", "VerticalSpeedValue",
    ];

    private static readonly string[] AvionicsKeys =
    [
        "Comm1Active", "Comm1Standby", "Comm2Active", "Comm2Standby", "Nav1Active", "Nav1Standby", "OBS1",
        "Nav2Active", "Nav2Standby", "OBS2", "Transponder",
    ];

    /// <summary>
    /// FSX accepts loose coordinates that MSFS 2024 rejects (the whole activity disappears from the list):
    /// decimal minutes followed by seconds (instr Lesson 3: N047° 51.26' 24.2224") or '*' instead of '°'
    /// (student Lesson 5: N047* 29.84'). Rewrites them as N047° 51' 39.8224" (minutes and seconds added up,
    /// as FSX does). Returns null when the value is not a coordinate.
    /// </summary>
    /// <summary>Signed decimal degrees of an FSX coordinate (N/E positive), or null.</summary>
    public static double? ParseCoordinate(string value)
    {
        if (NormalizeCoordinate(value) is not { } normal) return null;
        var m = System.Text.RegularExpressions.Regex.Match(normal, @"^([NSEW])(\d+)\u00B0 (\d+)' ([\d.]+)""$");
        if (!m.Success) return null;
        var degrees = int.Parse(m.Groups[2].Value) + int.Parse(m.Groups[3].Value) / 60.0 +
                      double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) / 3600;
        return m.Groups[1].Value is "S" or "W" ? -degrees : degrees;
    }

    /// <summary>FSX/MSFS .FLT coordinate text: N047\u00B0 29' 25.0000".</summary>
    public static string FormatCoordinate(double value, bool latitude)
    {
        var hemisphere = latitude ? (value < 0 ? "S" : "N") : (value < 0 ? "W" : "E");
        return NormalizeCoordinate(string.Create(CultureInfo.InvariantCulture, $"{hemisphere}{Math.Abs(value):0.0000000000}\u00B0"))!;
    }

    public static string? NormalizeCoordinate(string value)
    {
        var m = System.Text.RegularExpressions.Regex.Match(value.Trim(),
            @"^([NSEW])\s*(\d+(?:\.\d+)?)\s*[\u00B0*\uFFFD]?\s*(?:(\d+(?:\.\d+)?)\s*')?\s*(?:(\d+(?:\.\d+)?)\s*"")?$");
        if (!m.Success) return null;
        double D(int g) => m.Groups[g].Success ? double.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) : 0;
        var total = D(2) + D(3) / 60 + D(4) / 3600;
        var degrees = (int)Math.Floor(total + 1e-12);
        var minutesTotal = (total - degrees) * 60;
        var minutes = (int)Math.Floor(minutesTotal + 1e-9);
        var seconds = Math.Round(Math.Max(0, (minutesTotal - minutes) * 60), 4);
        return string.Create(CultureInfo.InvariantCulture,
            $"{m.Groups[1].Value}{degrees:000}\u00B0 {minutes}' {seconds:0.0000}\"");
    }

    public static FltDocument Build(FltDocument template, FltDocument fsx, Texts texts)
    {
        var flt = FltDocument.Parse(template.ToString());

        // Menu entry
        var main = flt.GetOrAddSection("Main");
        main.Set("Title", texts.Title);
        main.Set("Description", texts.Description);
        main.Set("MissionType", texts.MenuGroup);
        main.Set("MissionSubType", texts.MenuSubGroup);
        // the order in the menu ("only used for ordering missions in the UI", SDK): Rod's order, not the alphabet
        if (texts.Order > 0) main.Set("Difficulty", texts.Order.ToString(System.Globalization.CultureInfo.InvariantCulture));
        main.Set("FlightVersion", "1");
        main.Remove("MissionLocation");
        main.Remove("OriginalFlight");
        main.Remove("FlightType");

        // Rod is the only instructor: no MSFS copilot
        var copilot = flt.GetOrAddSection("Copilot");
        copilot.Set("SpawnCopilot", "FALSE");
        copilot.Set("CopilotWeight", "0");

        // Activity flow (as in third-party lesson activities): no free-flight main program, start flying immediately
        var objects = flt.GetOrAddSection("ObjectFile");
        objects.Remove("NbFiles");
        foreach (var extra in texts.ExtraObjectFiles ?? [])
            objects.Lines.Add($"File.{objects.Lines.Count(l => l.StartsWith("File.", StringComparison.OrdinalIgnoreCase))}={extra}");
        objects.Lines.Insert(0, $"NbFiles={objects.Lines.Count}");
        var wolf = flt.GetOrAddSection("WolfProgram");
        wolf.Lines.Clear();
        wolf.Set("NbFiles", "0");
        flt.Set("FreeFlight", "FirstFlightState", texts.FirstFlightState);

        // Start situation from the FSX lesson
        var simVars = flt.GetOrAddSection("SimVars.0");
        foreach (var key in SimVarKeys) simVars.CopyFrom(fsx.Section("SimVars.0"), key);
        foreach (var key in new[] { "Latitude", "Longitude" })
            if (simVars.Get(key) is { } value && NormalizeCoordinate(value) is { } normalized) simVars.Set(key, normalized);
        if (texts.ShiftToMsfsKpwt && simVars.Get("Latitude") is { } latText && simVars.Get("Longitude") is { } lonText &&
            ParseCoordinate(latText) is { } lat && ParseCoordinate(lonText) is { } lon && Patches.SceneryCorrections.NearKpwt(lat, lon))
        {
            // Bremerton: the MSFS runway is 330 m south-west of the FSX one (see SceneryCorrections)
            simVars.Set("Latitude", FormatCoordinate(lat + Patches.SceneryCorrections.KpwtShiftLat, latitude: true));
            simVars.Set("Longitude", FormatCoordinate(lon + Patches.SceneryCorrections.KpwtShiftLon, latitude: false));
        }

        if (texts.StartPosition is { } place)
        {
            // ground start moved onto an MSFS taxiway (see StartCorrections.Place)
            simVars.Set("Latitude", FormatCoordinate(place.Lat, latitude: true));
            simVars.Set("Longitude", FormatCoordinate(place.Lon, latitude: false));
        }

        if (texts.MoveStartBackNm > 0 && simVars.Get("Latitude") is { } latText2 && simVars.Get("Longitude") is { } lonText2 &&
            ParseCoordinate(latText2) is { } lat2 && ParseCoordinate(lonText2) is { } lon2 &&
            double.TryParse(simVars.Get("Heading"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var heading))
        {
            // timing of the lesson (see StartCorrections)
            var (backLat, backLon) = Patches.StartCorrections.Back(lat2, lon2, heading, texts.MoveStartBackNm);
            simVars.Set("Latitude", FormatCoordinate(backLat, latitude: true));
            simVars.Set("Longitude", FormatCoordinate(backLon, latitude: false));
        }

        ApplyAirStart(flt, simVars, texts.HandsOffTrim);

        var autopilot = flt.GetOrAddSection("AutoPilot.0");
        foreach (var key in AutopilotKeys) autopilot.CopyFrom(FsxAutopilot(fsx), key);
        SyncKap140(flt, autopilot);

        // levers of every engine the template has (the Baron G58 and the 737 have two; the C172 template has only the first)
        foreach (var engineSection in new[] { "Engine Parameters.1.0", "Engine Parameters.2.0" })
        {
            var engine = flt.Section(engineSection);
            foreach (var key in new[] { "ThrottleLeverPct", "PropellerLeverPct", "MixtureLeverPct" })
                engine?.CopyFrom(fsx.Section(engineSection), key);
        }

        var avionics = flt.Section("Avionics.0");
        foreach (var key in AvionicsKeys) avionics?.CopyFrom(fsx.Section("Avionics.0"), key);
        avionics?.CopyFrom(fsx.Section("Avionics.0"), "ADFActive", RoundFrequency);

        // In the air the trim comes from the cruise template (ElevatorTrimAngle wins over ElevatorTrim,
        // and the FSX percentage does not match the MSFS C172 flight model anyway).
        var controls = flt.Section("Controls.0");
        var controlKeys = StartsInTheAir(fsx) ? new[] { "FlapsHandle", "ParkingBrake" } : new[] { "FlapsHandle", "ElevatorTrim", "ParkingBrake" };
        foreach (var key in controlKeys)
            controls?.CopyFrom(fsx.Section("Controls.0"), key);
        // Ground start of an aircraft with its own takeoff trim (737 MAX): the FSX percentage (copied above) means
        // nothing to its flight model and the ground template may be trimmed nose down
        if (!StartsInTheAir(fsx) && texts.TakeoffTrimDegrees is { } takeoffTrim)
            ApplyTrim(flt, takeoffTrim, texts.ElevatorTrimPercentPerDegree, centreYoke: false);

        flt.Section("Gauges.0")?.CopyFrom(fsx.Section("Gauges.0"), "KollsmanSetting");

        var time = flt.Section("DateTimeSeason");
        foreach (var key in new[] { "Season", "Day", "Hours", "Minutes", "Seconds" })
            time?.CopyFrom(fsx.Section("DateTimeSeason"), key);

        // Briefing and loading screen
        var briefing = flt.GetOrAddSection("Briefing", after: "Loading");
        briefing.Lines.Clear();
        briefing.Set("BriefingText", $"@{texts.PackageName},TT:{texts.BriefingKey}");
        briefing.Set("BriefingImage0", "./Images/briefing.jpg");
        // the length of the lesson on the briefing screen, as the Asobo tutorials do (IFRNAV1: "FLIGHT_INFO_TOTAL_FLIGHT_DURATION, 300")
        if (texts.DurationMinutes is int minutes && minutes > 0)
            briefing.Set("BriefingInfo0", $"FLIGHT_INFO_TOTAL_FLIGHT_DURATION, {minutes * 60}");
        // the solo flights have no length (7/12: no duration): without a BriefingInfo MSFS shows its 5 minutes, so the
        // briefing shows the time and the wind instead, two of the infos the Asobo activities use (LiveEvent)
        else if (texts.ConditionsInsteadOfDuration)
        {
            briefing.Set("BriefingInfo0", "FLIGHT_INFO_LOCATION_TIME");
            briefing.Set("BriefingInfo1", "FLIGHT_INFO_LOCATION_WIND");
        }

        var loading = flt.GetOrAddSection("Loading");
        loading.Lines.Clear();
        loading.Set("ImageName0", "./Images/loading.jpg");
        loading.Set("Tips0", $"@{texts.PackageName},TT:{texts.LoadingKey}");

        return flt;
    }

    /// <summary>
    /// MSFS 2024 ignores the FSX body velocities when spawning in the air (the aircraft starts at 0 kt
    /// and stalls). It needs the indicated airspeed in ZVelBodyAxis_IAS (ft/s).
    /// The obsolete [SimVarForSpawningInTheAir] section must NOT be written: it overrides the
    /// [SimVars.0] altitude with the aircraft's default spawn altitude (~600 ft) and misreads IAS.
    /// </summary>
    private static void ApplyAirStart(FltDocument flt, FltSection simVars, bool handsOffTrim)
    {
        flt.RemoveSection("SimVarForSpawningInTheAir.0");
        if (!string.Equals(simVars.Get("SimOnGround"), "False", StringComparison.OrdinalIgnoreCase)) return;
        if (!TryParse(simVars.Get("ZVelBodyAxis"), out var tasFeetPerSecond) || tasFeetPerSecond <= 0) return;
        TryParse(simVars.Get("Altitude"), out var altitudeFeet);

        var iasFeetPerSecond = IndicatedFromTrue(tasFeetPerSecond, altitudeFeet);
        simVars.Set("ZVelBodyAxis_IAS", iasFeetPerSecond.ToString("0.###", CultureInfo.InvariantCulture));

        // The hands-off trim is the C172's: the other aircraft keep the trim of their cruise template
        if (handsOffTrim) ApplyHandsOffTrim(flt);
    }

    /// <summary>
    /// Elevator trim (degrees, nose-up positive) for hands-off level flight of the C172 at ~100 KIAS with the
    /// yoke centred. The KAP140 only flies the aircraft 20-30 s after loading, so until then the trim must
    /// hold it. Navigraph Academy air starts (C172, yoke 50%, 71-80% throttle, ~100-108 KIAS) use
    /// +2.0..+2.7°; our hands-off autotrim measurement averaged ~+1.6° at 80-90% throttle.
    /// The other two values follow the ratios MSFS writes in every save:
    /// ElevatorTrim = 50 + 2.27·angle, HANDLING_ElevatorTrim = 744.7·angle.
    /// </summary>
    public const double HandsOffTrimDegrees = 2.0;

    private static void ApplyHandsOffTrim(FltDocument flt) => ApplyTrim(flt, HandsOffTrimDegrees, 2.27, centreYoke: true);

    /// <summary>
    /// Writes an elevator trim angle the way MSFS saves it: ElevatorTrimAngle (the one MSFS reads), ElevatorTrim =
    /// 50 + k·angle, HANDLING_ElevatorTrim = 328·k·angle (C172: 744.7, G58: 840.2 per degree) and, on the 737 MAX,
    /// WT_FILTERED_PITCH_TRIM_PERCENT like ElevatorTrim.
    /// </summary>
    public static void ApplyTrim(FltDocument flt, double angle, double percentPerDegree, bool centreYoke)
    {
        var inv = CultureInfo.InvariantCulture;
        var percent = (50 + percentPerDegree * angle).ToString("000.00", inv);
        var controls = flt.Section("Controls.0");
        if (controls is not null)
        {
            controls.SetAll("ElevatorTrimAngle", angle.ToString("0.###", inv));
            controls.SetAll("ElevatorTrim", percent);
            if (centreYoke && controls.Has("YokeY")) controls.SetAll("YokeY", "050.00");
            if (centreYoke && controls.Has("YokeX")) controls.SetAll("YokeX", "050.00");
        }
        var vars = flt.Section("LocalVars.0");
        if (vars?.Has("HANDLING_ElevatorTrim") == true)
            vars.SetAll("HANDLING_ElevatorTrim", ((percentPerDegree == 2.27 ? 744.7 : 328.06 * percentPerDegree) * angle).ToString("0.###", inv));
        if (vars?.Has("WT_FILTERED_PITCH_TRIM_PERCENT") == true)
            vars.SetAll("WT_FILTERED_PITCH_TRIM_PERCENT", percent);
    }

    /// <summary>IAS ≈ TAS · √σ, with σ the ISA density ratio at the given altitude (good enough at C172 speeds).</summary>
    public static double IndicatedFromTrue(double trueAirspeed, double altitudeFeet)
    {
        var sigma = Math.Pow(1 - 6.8756e-6 * Math.Max(0, altitudeFeet), 4.2559);
        return trueAirspeed * Math.Sqrt(sigma);
    }

    private static bool TryParse(string? value, out double result) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result);

    // FSX stores ADF as "414.000000", MSFS 2024 as "414".
    private static string RoundFrequency(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)
            ? Math.Round(f).ToString(CultureInfo.InvariantCulture)
            : value;

    // The C172 classic KAP 140 keeps its mode buttons in local variables: mirror the autopilot modes.
    public static bool StartsInTheAir(FltDocument fsx) =>
        string.Equals(fsx.Get("SimVars.0", "SimOnGround"), "False", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The autopilot section of an FSX lesson flight: [AutoPilot.0], or [AutoPilot] in the older flights (Student 3: AP on,
    /// HDG 350, ALT 3000; Student 5: all off). Reading only [AutoPilot.0] left Student 3 with the autopilot off in MSFS and
    /// the lesson stuck in Rod's first climb demonstration (lesson bench, 30/11/2026).
    /// </summary>
    public static FltSection? FsxAutopilot(FltDocument fsx) => fsx.Section("AutoPilot.0") ?? fsx.Section("AutoPilot");

    private static void SyncKap140(FltDocument flt, FltSection autopilot)
    {
        var vars = flt.Section("LocalVars.0");
        if (vars is null) return;
        string Flag(string key) => autopilot.Get(key)?.Equals("True", StringComparison.OrdinalIgnoreCase) == true ? "1" : "0";
        // MSFS saves some LocalVars twice: set every copy, otherwise the later (stale) one wins
        if (vars.Has("AUTOPILOT_KAP140_AP_POSITION")) vars.SetAll("AUTOPILOT_KAP140_AP_POSITION", Flag("MasterSwitch"));
        if (vars.Has("AUTOPILOT_KAP140_HDG_POSITION")) vars.SetAll("AUTOPILOT_KAP140_HDG_POSITION", Flag("HeadingLock"));
        if (vars.Has("AUTOPILOT_KAP140_ALT_POSITION")) vars.SetAll("AUTOPILOT_KAP140_ALT_POSITION", Flag("AltitudeLock"));
    }
}
