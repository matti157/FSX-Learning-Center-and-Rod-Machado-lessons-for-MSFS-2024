namespace RodMachado.Lessons;

/// <summary>Which autopilot the aircraft has: decides how the FSX autopilot model (<see cref="LessonAutopilot"/>) drives it.</summary>
public enum AutopilotKind
{
    /// <summary>Bendix/King KAP140 of the C172 Classic: NAV/APR only with its own buttons (input events), no attitude/airspeed hold.</summary>
    Kap140,
    /// <summary>Garmin GFC 700 of the G1000 NXi (Baron G58): standard K: events.</summary>
    Gfc700,
    /// <summary>Boeing 737 MCP (737 MAX 8): standard K: events, speed hold with the autothrottle, flight director.</summary>
    Boeing737Mcp,
}

/// <summary>
/// The MSFS 2024 aircraft that replaces the aircraft of an FSX lesson, and what the lesson runtime needs to know about it.
/// Values marked "to verify" come from the FSX scripts and the real aircraft, not yet from a <c>compat</c> run with the
/// aircraft loaded (see the project document analisi-commercial-atp-solo.md, section 7).
/// </summary>
/// <param name="Id">Short id used by the lesson catalog ("C172", "BaronG58", "B737Max8").</param>
/// <param name="FsxAircraft">Aircraft name in the FSX lesson flights ([SimVars.0] Aircraft=..., [Sim.0] Sim=...).</param>
/// <param name="TitleKeywords">Words that identify the MSFS aircraft in its TITLE.</param>
/// <param name="Engines">Engines the scripts see (acMe.NumEngines).</param>
/// <param name="Jet">Turbine engines: the flight is live when N1 is up (GENERAL ENG RPM is not an engine-running signal).</param>
/// <param name="Autopilot">Autopilot driver.</param>
/// <param name="FlapNotches">Flap handle positions including UP (FLAPS HANDLE INDEX 0 .. FlapNotches-1).</param>
/// <param name="HasCowlFlaps">Cowl flaps exist (Commercial 1 and the Commercial checkride teach and check them).</param>
/// <param name="FsxTrimToMsfs">FSX script elevator trim -> MSFS ELEVATOR TRIM PCT (see CockpitObject).</param>
/// <param name="DefaultClimbFpm">Vertical speed for an FSX "hold altitude X" without a vertical speed (VS, then ALT).</param>
/// <param name="AutobrakeOffPosition">AUTO BRAKE SWITCH CB value of OFF: AP.AutoBrake is 1 for any other position (FSX: 0 RTO, 1 OFF, 2..5 = 1, 2, 3, MAX).</param>
public sealed record AircraftProfile(
    string Id,
    string FsxAircraft,
    string[] TitleKeywords,
    int Engines,
    bool Jet,
    AutopilotKind Autopilot,
    int FlapNotches,
    bool HasCowlFlaps,
    double FsxTrimToMsfs,
    double DefaultClimbFpm,
    int AutobrakeOffPosition = 1)
{
    /// <summary>
    /// THROTTLEn_SET (0..100 %) moves the lever of the aircraft this fraction of the way, and the lever stops there at full
    /// power (737 MAX 8, compat 21/11: command 79,5 % -> lever 70,4 %, the hardware throttle at the stop also reads ~88 %).
    /// The lever read by the lessons is divided by it, so that "full throttle" of an FSX script reads 1.0 and a held value
    /// is reached after one command instead of being commanded at every script frame.
    /// </summary>
    public double ThrottleLeverGain { get; init; } = 1.0;

    /// <summary>
    /// Elevator trim (ElevatorTrimAngle, degrees, nose-up positive) written into the activity flight of a GROUND start,
    /// or null to keep the trim of the aircraft's ground template. FSX started its lessons with its own trim
    /// (ATP 1: ElevatorTrim=49.34, about neutral), and the MSFS flight models need their own takeoff trim:
    /// the 737 MAX ground template was saved with -1.67° (nose down) and in ATP 1 (22/11, 02:41) the aircraft did not
    /// rotate at 170-215 kt with the yoke fully back (pitch stuck at 2.6-3.1°).
    /// </summary>
    public double? TakeoffTrimDegrees { get; init; }

    /// <summary>
    /// How MSFS writes the trim angle in a saved flight: ElevatorTrim (percent) = 50 + this · ElevatorTrimAngle.
    /// Measured from the templates: C172 2.27, Baron G58 2.565 (55.13 at 2°), 737 MAX 3.335 (44.43 at -1.67°,
    /// 56.36 at +1.91°).
    /// </summary>
    public double ElevatorTrimPercentPerDegree { get; init; } = 2.27;

    /// <summary>C172 Classic (steam gauges, GNS 530/430, KAP140): the Student, Private and Instrument lessons.</summary>
    public static AircraftProfile C172Classic { get; } = new(
        "C172", "Cessna Skyhawk 172SP", ["172"], 1, false, AutopilotKind.Kap140, FlapNotches: 4, HasCowlFlaps: false,
        FsxTrimToMsfs: 0.25, DefaultClimbFpm: 500);

    /// <summary>
    /// Beechcraft Baron G58 (MSFS 2024 Deluxe edition) for the FSX Baron 58: same IO-550 engines, constant-speed props,
    /// retractable gear; G1000 NXi + GFC 700 instead of steam gauges. Flaps UP/APPR/DN as in FSX. Cowl flaps: to verify.
    /// </summary>
    public static AircraftProfile BaronG58 { get; } = new(
        "BaronG58", "Beech Baron 58", ["Baron", "G58"], 2, false, AutopilotKind.Gfc700, FlapNotches: 3, HasCowlFlaps: true,
        FsxTrimToMsfs: 1.0, DefaultClimbFpm: 700)
    {
        // the ground template already has +2° (nose up)
        ElevatorTrimPercentPerDegree = 2.565,
    };

    /// <summary>
    /// Boeing 737 MAX 8 (MSFS 2024 Standard edition) for the FSX 737-800: flaps UP,1,2,5,10,15,25,30,40 as in FSX (index 3 =
    /// flaps 5, 7 = flaps 30), autobrake RTO/OFF/1/2/3/MAX, autothrottle. N1 values of the scripts to tune (LEAP-1B).
    /// </summary>
    public static AircraftProfile Boeing737Max8 { get; } = new(
        "B737Max8", "Boeing 737-800", ["737"], 2, true, AutopilotKind.Boeing737Mcp, FlapNotches: 9, HasCowlFlaps: false,
        FsxTrimToMsfs: 1.0, DefaultClimbFpm: 1500)
    {
        ThrottleLeverGain = 0.885,
        ElevatorTrimPercentPerDegree = 3.335,
        // ATP 1 flights (22/11): at -1.7° (ground template) no rotation even with the yoke fully back at 215 kt; at +2.5°
        // the 737 lifted off by itself at ~95 kt with the elevator slightly forward. In the climb at 180-200 kt, flaps 1,
        // the pilot trimmed to +0.2..+0.9°. At +1.0° (16:35) it still lifted off by itself at 143 kt with the elevator
        // slightly forward, before Rod's "rotate" at 150/154. Hands-off lift-off speed from the two flights
        // Flown 22/11: +0.7° lifted off hands off (elevator 0.00) at 132 kt and climbed normally; +0.3° (17:32, set by hand)
        // lifted the nose by itself at 151 kt, then stayed on the main gear at 2.9° pitch with the yoke fully back from 165 to
        // 200 kt (as at -1.7°: not enough pitch authority at this forward CG, 24.3 % MAC). +0.7°, with the a1-22 tip: a little
        // forward pressure until Rod's "rotate" at 150/154 kt, then a normal pull.
        TakeoffTrimDegrees = 0.7,
    };

    /// <summary>
    /// Cessna 172 Skyhawk with the G1000 (MSFS 2024 Standard edition): the C172 lessons fly it when the Classic is not in the
    /// user's MSFS (6/12: the Classic comes with the Deluxe edition, or bought apart). Same airframe, engine and flaps;
    /// G1000 + GFC 700 instead of the steam gauges and the KAP140. Trim scale measured on its templates (6/12): 56.82 % at
    /// 3°, 51.61 % at 0.71°, the 2.27 of the Classic.
    /// </summary>
    public static AircraftProfile C172G1000 { get; } = new(
        "C172G1000", "Cessna Skyhawk 172SP", ["172"], 1, false, AutopilotKind.Gfc700, FlapNotches: 4, HasCowlFlaps: false,
        FsxTrimToMsfs: 0.25, DefaultClimbFpm: 500);

    public static IReadOnlyList<AircraftProfile> All { get; } = [C172Classic, BaronG58, Boeing737Max8, C172G1000];

    /// <summary>The C172 flown by the C172 lessons ("C172" in the lesson catalog): the Classic, or the G1000 when the
    /// user's MSFS has no Classic (the installer decides it and saves it in settings.json; the instructor reads it).</summary>
    public static AircraftProfile C172 { get; set; } = C172Classic;

    /// <summary>A C172, Classic or G1000: same airframe, the same wording of Rod (engine RPM, flaps) applies.</summary>
    public bool IsC172 => Id is "C172" or "C172G1000";

    /// <summary>The profile flown for an aircraft id of the lesson catalog: "C172" is <see cref="C172"/>.</summary>
    public static AircraftProfile? Resolve(string id) =>
        id.Equals("C172", StringComparison.OrdinalIgnoreCase) ? C172 : FindById(id);

    public static AircraftProfile? FindById(string id) =>
        All.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The profile for the aircraft named in an FSX flight (null if unknown).</summary>
    public static AircraftProfile? ForFsxAircraft(string fsxAircraft) =>
        All.FirstOrDefault(p => p.FsxAircraft.Equals(fsxAircraft.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Name of the MSFS 2024 aircraft of the lessons (Deluxe edition), for the messages of the panel.</summary>
    public string MsfsName => Id switch
    {
        "C172" => "Cessna 172 Skyhawk (Classic)",
        "C172G1000" => "Cessna 172 Skyhawk (G1000)",
        "BaronG58" => "Beechcraft Baron G58",
        "B737Max8" => "Boeing 737 MAX 8",
        _ => Id,
    };

    /// <summary>True when an MSFS aircraft TITLE looks like this profile's aircraft.</summary>
    public bool MatchesTitle(string title) =>
        TitleKeywords.Any(k => title.Contains(k, StringComparison.OrdinalIgnoreCase));

    /// <summary>FLAPS_SET value (0..16383) for a flap handle index.</summary>
    public uint FlapsSetValue(double index) =>
        FlapNotches <= 1 ? 0 : (uint)Math.Round(Math.Clamp(index, 0, FlapNotches - 1) / (FlapNotches - 1) * 16383);

    public override string ToString() => Id;
}
