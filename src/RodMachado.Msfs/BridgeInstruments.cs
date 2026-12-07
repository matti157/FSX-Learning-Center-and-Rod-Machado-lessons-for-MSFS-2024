namespace RodMachado.Msfs;

/// <summary>
/// Instruments the mission bridge (msfs/bridge, RML_Bridge.xml) can highlight, per aircraft.
/// Index = value written to L:RML_FOCUS (negative to stop), unique across the aircraft. PartIds come from Developer Mode &gt;
/// Behaviors (the *_HIGHLIGHT component of each instrument, or the control's own PartId). Names are the gauge names used
/// by the FSX lessons (SQ_GaugeHilight / GaugeDisplay). Keep in sync with generate_bridge.py (checked by a test).
/// </summary>
public static class BridgeInstruments
{
    /// <summary>
    /// An instrument: one index, one or more PartIds highlighted together. A PartId the aircraft does not have does nothing
    /// and gives no error (C172 tests, 16/11), so the G58 and 737 entries list the ids of the MSFS behavior templates
    /// (fs-base-aircraft-common: the PART_ID, then the NODE_ID with its index) until a flight tells which one is real.
    /// </summary>
    public sealed record Instrument(int Index, string[] PartIds, params string[] FsxNames)
    {
        public string PartId => PartIds[0];
    }

    public static readonly IReadOnlyList<Instrument> C172Classic =
    [
        new(1, ["INSTRUMENT_AIRSPEEDINDICATOR_HIGHLIGHT"], "Airspeed"),
        new(2, ["INSTRUMENT_ALTIMETER_HIGHLIGHT"], "Altimeter"),
        new(3, ["INSTRUMENT_ATTITUDEINDICATOR_HIGHLIGHT"], "Attitude"),
        new(4, ["INSTRUMENT_VERTICALSPEED_HIGHLIGHT"], "Vertical_Speed", "Vertical Speed"),
        new(5, ["INSTRUMENT_HEADING_HIGHLIGHT"], "Heading_Indicator"),
        new(6, ["INSTRUMENT_TURNCOORDINATOR_HIGHLIGHT"], "Turn_Indicator"),
        new(7, ["INSTRUMENT_ENGINE_RPM_HIGHLIGHT"], "Tachometer"),
        new(8, ["HANDLING_LEVER_FLAPS"], "Flaps", "Flaps Switch"),
        new(9, ["HANDLING_WHEEL_ELEVATORTRIM"], "Pitch_Trim"),
        new(10, ["INSTRUMENT_CDI_KNOB_COURSE"], "VOR1", "Vor1"),
        new(11, ["AS530_FRAME_HIGHLIGHT"], "DME"),
        new(12, ["INSTRUMENT_CLOCK_HIGHLIGHT"], "Clock"),
        new(13, ["INSTRUMENT_FUEL_QUANTITY_HIGHLIGHT"], "Fuel"),
    ];

    /// <summary>
    /// Baron G58 (Commercial 1): the three verified in flight (4/12). The manifold pressure and RPM of FSX are on
    /// the G1000 MFD in MSFS, which has no PartId of its own (Developer Mode, 4/12); the GPS and kneeboard icons were FSX
    /// panel icons. Not highlighted.
    /// </summary>
    public static readonly IReadOnlyList<Instrument> BaronG58 =
    [
        new(21, ["HANDLING_Switch_Flaps", "HANDLING_Switch_Flaps_1", "HANDLING_Lever_Flaps", "HANDLING_Indicator_Flaps"], "Flaps Switch", "Flaps"),
        new(22, ["LANDING_GEAR_Light", "LANDING_GEAR_Light_1", "LANDING_GEAR_Light_2", "LANDING_GEAR_Light_3", "LANDING_GEAR_Light_Test"], "Gear Lights"),
        new(23, ["LANDING_GEAR_Lever_Gear"], "Gear Lever"),
    ];

    /// <summary>
    /// Boeing 737 MAX 8 (ATP 1 and 2). The thrust levers verified in flight with the template ids (4/12); the others did
    /// not light up and come from Developer Mode &gt; Behaviors &gt; Inspector (4/12): the 737 of 2024 names its
    /// parts itself (FRNT_, PDSTL_, GLSHD_, OVHD_). The autobrake selector is PDSTL_CONTROL_KNOB_ANTI_SKID_1 in the model
    /// (the input event is FWD_PDSTL_AUTOBRAKE); the left landing light switches are the right ones' names with L.
    /// "Main Set" in FSX were the thrust levers ("advance throttles to 40% N1"); the MAX has no RMI (FSX ATP 2: the DME of
    /// NAV2), and its VSI is on the PFD: the V/S wheel of the MCP stands for it.
    /// </summary>
    public static readonly IReadOnlyList<Instrument> Boeing737Max8 =
    [
        new(31, ["HANDLING_LEVER_FLAPS_1"], "Flaps"),
        new(32, ["PDSTL_CONTROL_KNOB_ANTI_SKID_1"], "Autobrake"),
        new(33, ["LIGHTING_SWITCH_LANDING_LIGHT_FIXED_L", "LIGHTING_SWITCH_LANDING_LIGHT_FIXED_L_2",
                 "LIGHTING_SWITCH_LANDING_LIGHT_FIXED_R", "LIGHTING_SWITCH_LANDING_LIGHT_FIXED_R_2"], "Landing Lights"),
        new(34, ["ENGINE_Lever_Throttle", "ENGINE_Lever_Throttle_1", "ENGINE_Lever_Throttle_2"], "Main Set"),
        new(35, ["FRNT_LEVER_LANDING_GEAR_1"], "Gear Lever"),
        new(36, ["GLSHD_MCP_KNOB_VERTICAL_SPEED_1"], "Vertical Speed", "Vertical_Speed"),
    ];

    /// <summary>Every instrument of every aircraft (the bridge has them all).</summary>
    public static IEnumerable<Instrument> All => C172Classic.Concat(BaronG58).Concat(Boeing737Max8);

    /// <summary>The instruments of an aircraft (AircraftProfile.Id: "C172", "BaronG58", "B737Max8"; anything else: the C172).</summary>
    public static IReadOnlyList<Instrument> For(string? profileId) => profileId switch
    {
        "BaronG58" => BaronG58,
        "B737Max8" => Boeing737Max8,
        // the G1000 C172 has none of the steam gauges Rod points at: no highlights until its cockpit is mapped
        "C172G1000" => [],
        _ => C172Classic,
    };

    /// <summary>
    /// An instrument by FSX gauge name, on the aircraft of <paramref name="profileId"/>, or by bridge index (any aircraft:
    /// the console's focus command).
    /// </summary>
    public static Instrument? Find(string fsxName, string? profileId = null)
    {
        var key = fsxName.Trim();
        return For(profileId).FirstOrDefault(i => i.FsxNames.Any(n => string.Equals(n, key, StringComparison.OrdinalIgnoreCase)))
            ?? (int.TryParse(key, out var index) ? All.FirstOrDefault(i => i.Index == index) : null);
    }
}
