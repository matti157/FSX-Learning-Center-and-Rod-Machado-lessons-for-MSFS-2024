namespace RodMachado.FsxAssets.Patches;

/// <summary>
/// Air starts moved back along the initial heading, so the lesson has time to say what it says before the
/// aircraft gets where the script expects it.
/// Instrument 2 (test 17/11/2026): Rod talks for about 90 s with the autopilot on heading 085 and only then says
/// "when the localizer needle starts to move, turn right". With the Italian voices (longer than the English ones)
/// the aircraft was already on the localizer when he said it: CaseCruise1 waits for the needle within 3.6 deg,
/// reached after about 70 s from the FSX start. 2.5 nm more (about 85 s at 107 kt) put it after the talk in any
/// language; the script simply waits longer if the voices are shorter. Wind is zero in this lesson.
/// Private 3 (test 19/11/2026): Rod says "we are 6 miles from the VOR" while the DME reads 4.5 (start at DME 8.1 on
/// the 180 radial, heading 017 true towards PAE): 1.5 nm more along the same course, still on the radial.
/// Instrument 1 (test 20/11/2026): Rod's approach briefing lasts about 330 s with the Italian voices (9.4 nm at 103 kt)
/// and starts 9.0 nm from Paine VOR: the airplane passed the station before "continue flying to the VOR", and the
/// station passage (DME below 1 after the OBS is set to 340) never came. 3 nm more on the 270 radial (heading 110.5
/// true = the inbound course): hand-over about 2.6 nm before the VOR with the Italian voices, more with shorter ones.
/// </summary>
public static class StartCorrections
{
    private static readonly Dictionary<string, double> MoveBackNm = new(StringComparer.OrdinalIgnoreCase)
    {
        ["instr/Lesson 2"] = 2.5,
        ["priv/Lesson 3"] = 1.5,
        ["instr/Lesson 1"] = 3.0,
    };

    /// <summary>
    /// Ground starts placed on a different MSFS spot (applied after the Bremerton shift, heading unchanged).
    /// Student 5 (test 18/11/2026): with the Bremerton shift the start was on the grass 51 m from the runway axis,
    /// no taxiway there in MSFS ("compat ground": runway on one side, the parallel taxiway 70 m behind). Moved onto
    /// the MSFS connector perpendicular to runway 02/20 (heading 121/301, 13 m wide) at the runway 20 end, 20 m
    /// towards the runway from its point closest to the Student 7 start (47.497471, -122.759141): about 57 m from
    /// the runway axis, facing it as in FSX; "taxi onto the runway, turn right" leads to runway 20 as before.
    /// Commercial 2 (test 26/11/2026): FSX starts at the runway 07 end of Cashmere-Dryden (8S2), 47.514833 -120.488333
    /// heading 090 true, which in MSFS is on the grass 9 m left of the centerline and 1 m before the runway end (MSFS
    /// runway: center 47.51475 -120.48467, heading 090 true, 548 x 15 m). Moved onto the centerline, 12 m inside the
    /// runway: the short-field takeoff still has the whole runway ahead.
    /// </summary>
    private static readonly Dictionary<string, (double Lat, double Lon)> GroundStart = new(StringComparer.OrdinalIgnoreCase)
    {
        ["student/Lesson 5"] = (47.497379, -122.758913),
        ["comm/Lesson 2"] = (47.51475, -120.488156),
        // Solo Commercial Shortfield Takeoff: FSX start 13 m left of the MSFS centerline of W16 07/25
        // (compat 21/11: runway center 47.87137 -121.99558, heading 092 true, 567 x 10 m, the start 256 m before the
        // center): on the centerline, 260 m before the center
        ["Solo/Solo-Comm-Shortfield Takeoff"] = (47.871452, -121.999060),
    };

    /// <summary>
    /// Radio settings of a flight changed for MSFS ([Avionics.0] key → value), applied to the activity and by the
    /// instructor at the start. McChord VOR (TCM 109.60, NAV2 of three solo flights): MSFS gives it today's magnetic
    /// variation, 15 deg E, FSX 22 (compat 21/11/2026), so every radial is 7 deg higher in MSFS for the same line on the
    /// ground: the FSX OBS 024 (Solo Instrument VOR: "track the 025 degree course on Nav2") is 031 in MSFS. Only inside these
    /// flights: the VOR itself is not redefined (FSX magnetic corrections stay inside the lessons).
    /// </summary>
    private static readonly Dictionary<string, Dictionary<string, string>> RadioOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Solo/Solo-Inst-VOR"] = new() { ["OBS2"] = "31" },
        ["Solo/Solo-Inst-Scan"] = new() { ["OBS2"] = "31" },
        ["Solo/Solo-Comm-Shortfield Takeoff"] = new() { ["OBS2"] = "31" },
    };

    /// <summary>The radio settings changed for MSFS in a flight ("lessons" relative path): empty if none.</summary>
    public static IReadOnlyDictionary<string, string> Radios(string relativePath) =>
        RadioOverrides.TryGetValue(Path.ChangeExtension(relativePath.Replace('\\', '/'), null)!, out var r) ? r : new Dictionary<string, string>();

    /// <summary>The MSFS position that replaces a lesson's ground start, or null.</summary>
    public static (double Lat, double Lon)? Place(string relativePath) =>
        GroundStart.TryGetValue(Path.ChangeExtension(relativePath.Replace('\\', '/'), null)!, out var p) ? p : null;

    /// <summary>Nautical miles to move the start back for a lesson ("lessons" relative path), 0 if none.</summary>
    public static double MoveBack(string relativePath) =>
        MoveBackNm.TryGetValue(Path.ChangeExtension(relativePath.Replace('\\', '/'), null)!, out var nm) ? nm : 0;

    /// <summary>Moves a point back by <paramref name="nm"/> nautical miles against a true heading.</summary>
    public static (double Lat, double Lon) Back(double lat, double lon, double trueHeading, double nm)
    {
        var h = trueHeading * Math.PI / 180;
        var newLat = lat - nm * Math.Cos(h) / 60;
        var newLon = lon - nm * Math.Sin(h) / 60 / Math.Cos(lat * Math.PI / 180);
        return (newLat, newLon);
    }
}
