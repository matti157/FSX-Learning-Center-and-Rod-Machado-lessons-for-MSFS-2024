namespace RodMachado.Lessons;

/// <summary>
/// The "Differences with FSX" tab of the panel: for every lesson, the notices (<see cref="LessonHints"/>) that the lesson shows
/// in blue because something has to be done differently from FSX. The same texts are shown during the lesson, right after the
/// FSX text or Rod's clip they refer to. English, like the lesson texts. A lesson without entries works as in FSX.
/// </summary>
public static class LessonDifferences
{
    /// <summary>What the notice is about, and the notice.</summary>
    public sealed record Item(string When, string Notice);

    /// <summary>Lesson id → (key of the hint: FSX text, text prefix or clip name; description of the moment, null = the key itself).</summary>
    private static readonly Dictionary<string, (string Key, string? When)[]> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Student_Lesson01"] =
        [
            ("Rod is flying: Verify NUM LOCK is on.", null),
            ("Rod is flying: Briefly press and hold the Num Pad 4 key.", null),
            ("Rod is flying: Release the Num Pad 4 key and press Num Pad 6.", null),
            ("Rod is flying: Turn NUM LOCK off to fly without a joystick.", null),
            ("Rod is flying: Check the trim control below the heading indicator.", null),
            ("s1-26", "Rod says: press P to pause the simulation"),
            ("Press the END key three times.", null),
        ],
        ["Student_Lesson02"] = [("s2-26", "Rod says: point the mouse at the knob of the heading indicator and click its right or left side")],
        ["Student_Lesson03"] =
        [
            ("Press F7 to extend the flaps to 10 degrees.", null),
            ("s3-44", "Rod says: press F7 again at 85 knots, and one last time at 75"),
            ("Press F6 to retract flaps to 20 degrees.", null),
            ("Press F6 to retract flaps to 10 degrees.", null),
            ("Press F6 to retract the flaps fully; adjust the pitch for 75 knots.", null),
        ],
        ["Student_Lesson04"] = [("You are flying: Press ESC to end the lesson or CTRL+SEMICOLON (;) to restart it.", null)],
        ["Student_Lesson05"] =
        [
            ("With NUM LOCK on, press Num Pad 4 to look left then 6 to look right.", null),
            ("s5-11", "Rod says: apply full power with the throttle or by pressing F4"),
            ("s5-17", "Rod says: end this lesson with Esc, or rerun it with Ctrl+;"),
        ],
        ["Student_Lesson06a"] =
        [
            ("Set the joystick throttle to 2,100 rpm.", null),
            ("You are flying: Rod throttled back to 1,850 rpm for you.", null),
            ("Press the PERIOD (.) key or hold the joystick trigger to brake.", null),
        ],
        ["Student_Lesson06b"] =
        [
            ("s6a-1", "Rod says: if you haven't taken the first landing lesson, press Esc and go back to lesson 6"),
            ("Set the joystick throttle to 2,100 rpm.", null),
            ("You are flying: Rod throttled back to 1,850 rpm for you.", null),
            ("Press the PERIOD (.) key or hold the joystick trigger to brake.", null),
        ],
        ["Student_Lesson07"] = [("Press F7 to lower flaps. Maintain heading, and descend to 1,300 feet.", null)],
        ["Private_Lesson02"] = [("Press CTRL+SEMICOLON (;) to fly again, or this lesson will end in", "Press CTRL+SEMICOLON (;) to fly again, or this lesson will end in ...")],
        ["Private_Checkride"] = [("ppcr-13", "The examiner says: check for other airplanes with the 4 and 6 keys of the numeric keypad")],
        ["Private_Lesson04"] =
        [
            ("Reduce power to 1,500 rpm, press F7 to lower flaps to 10 degrees", null),
            ("Turn left to line up with Runway 19.", null),
            ("Check power at idle, and press the PERIOD (.) key for the brakes", null),
        ],
        ["Private_Lesson05"] =
        [
            ("Press the ACCENT (`) key to display the ATC window.", null),
            ("Press 2 to tune ATIS.", null),
            ("Select item 1 to return to Renton Ground Control.", null),
            ("Select item 4 to request taxi - depart north, then press CTRL+RIGHT BRACKET (]).", null),
            ("Select item 1 to acknowledge your taxi clearance, then press CTRL+RIGHT BRACKET (]).", null),
            ("Taxi to the end of the runway... it's to the left.", null),
            ("Hold short of runway, tune tower, and request takeoff VFR. Then press CTRL+RIGHT BRACKET (]).", null),
            ("When airspace changes, tune Seattle Approach on 120.10", null),
            ("Request Class B Airspace Transition when it becomes available, press CTRL+RIGHT BRACKET (]) when you are done.", null),
            ("Press 1 to acknowledge radar contact, then press CTRL+RIGHT BRACKET (]).", null),
            ("Choose the Nearest Airport List option. Select KPAE, then press CTRL+RIGHT BRACKET (]).", null),
            ("Listen to ATIS, then tune to Paine Tower.", null),
            ("You are flying: Follow ATC instructions and land on Runway 16L at KPAE.", null),
            ("P5-24", "Rod says: the controller told you to squawk a code"),
        ],
        ["Instrument_Lesson01"] =
        [
            ("Rod is flying: Follow along with your chart or press CTRL+] to skip the approach briefing.", null),
            ("Rod is flying: Press CTRL+RIGHT BRACKET (]) to skip the approach briefing.", null),
        ],
        ["Instrument_Lesson03"] =
        [
            ("I3-31", "Rod says: we can use the GPS system to help monitor the holding pattern"),
            ("Press ESC when you", "Press ESC when you are done"),
        ],
        ["Instrument_Checkride"] =
        [
            ("Flight Simulator will control the aircraft: Tune your NAV1 radio to SEA VOR 116.80", null),
            ("Tune your NAV1 radio to SEA VOR 116.80", null),
        ],
        ["Commercial_Lesson01"] =
        [
            ("Click the Kneeboard (checkmark) icon on the panel.", null),
            ("C1-10", "Rod says: positive rate of climb, press G to raise the gear"),
            ("C1-18", "Rod says: for every thousand feet of altitude gain we'll need to advance the throttles (25 inches)"),
            ("C1-22", "Rod says: level off at 5,000 feet and accelerate to 170 knots"),
            ("C1-40", "Rod says: now let's increase the MP to 25 inches"),
            ("C1-42", "Rod says: we're coming up on 5,000 feet so let's begin the level off (170 knots)"),
            ("C1-57", "Rod says: when we level off, we're going to do so at a speed of 120 knots"),
            ("C1-66", "Rod says: notice how the airplane has slowed (110 knots)"),
            ("C1-84", "Rod says: when level, let the airplane accelerate to 170 knots"),
            ("Open the GPS and enter a direct course to Bremerton. Press CTRL+[ when done.", null),
            ("Fly direct to Bremerton until further instructions.", null),
            ("C1-100", "Rod says: let's continue to slow the airplane down to 120 knots"),
            ("C1-103", "Rod says: we'll use an approach speed of 105 knots"),
        ],
        ["Commercial_Lesson02"] =
        [
            ("Climb at 105 knots. At 2,000 feet, throttle back to 25 inches manifold pressure and 2,500 rpm.", null),
            ("Climb at 105 knots to 2,500 feet.", null),
            ("Turn left to heading 340 with 20 degrees of bank. Continue climbing to 3,500 feet.", null),
            ("Reduce the throttle to 19 inches and turn to heading 250.", null),
            ("C2-23", "Rod says: look for the runway with keypad 4 or your joystick's hat switch"),
            ("C2-26", "Rod says: let the airplane slow down to 110 knots"),
            ("C2-31", "Rod says: use your keypad or hat switch to look out the rear left window"),
            ("C2-32", "Rod says: use your GPS moving map to determine this position"),
            ("Pull the throttle back to idle and set flaps to full. Maintain 110 knots.", null),
            ("C2-36", "Rod says: check for the runway using your keypad, hat switch, or moving map"),
            ("Turn to final and slow to 97 knots.", null),
            ("Descend at 97 knots.", null),
        ],
        ["Commercial_Lesson03"] =
        [
            ("Open the GPS and locate the nearest airport.", null),
            ("C3-16", "Rod says: use your GPS moving map"),
            ("C3-22", "Rod says: you can use your GPS moving map"),
            ("Determine which runway parallels your current heading, and fly parallel to it.", null),
            ("C3-28", "Rod says: look at the moving map: which runway are you most nearly parallel to?"),
            ("C3-31", "Rod says: use your moving map to remain within these distances"),
            ("C3-35", "Rod says: with your hat switch or keyboard you might see the runway off your left"),
            ("C3-37", "Rod says: use your GPS moving map if you can't see the runway"),
        ],
        ["Commercial_Checkride"] =
        [
            ("Level out the airplane at 3,500 feet with the gear extended and attain 140 knots.", null),
            ("Use the GPS and proceed to Harvey Field (S43).", null),
            ("Begin a high-speed decent to 1,500 feet. Do not exceed 22 inches of MP or 200 knots.", null),
            ("Make left traffic for Runway 14 at Harvey.", null),
            ("When ready, decend to 1,016 feet. Configure for and make a short field landing on Runway 14.", null),
            ("COMMCHECK20", "The examiner says: double engine failure, use your GPS to find Paine Field"),
        ],
        ["ATP_Lesson01"] =
        [
            ("You are flying: Set flaps to 5 by pressing F7 three times.", null),
            ("Set the autobrakes to RTO by clicking the switch.", null),
            ("Turn landing lights on by clicking the switch.", null),
            ("a1-17", "Rod says: if you get behind, press Escape and restart the lesson"),
            ("a1-22", "Rod says: cross check your two airspeed indicators and engine gauges (takeoff roll)"),
            ("a1-26", "Rod says: positive rate of climb, press G to raise the gear"),
            ("Continue climbing. Press F6 twice to retract flaps to 1.", null),
            ("a1-28", "Rod says: now set climb power to 90% N1 and change to 15 degree pitch up"),
            ("a1-29", "Rod says: maintain 200 knots by adjusting your pitch"),
            ("a1-31", "Rod says: retract the flaps completely, press F6 once more"),
            ("Set autobrakes to OFF.", null),
            ("a1-39", "Rod says: decrease pitch to 2 degrees up and reduce power to 55% N1"),
            ("a1-46", "Rod says: turn left 90 degrees to a heading of 290"),
            ("a1-53", "Rod says: let's try a turn to the right, to a heading of 360"),
            ("a1-59", "Rod says: how about letting me fly for a minute"),
            ("a1-61", "Rod says: time to start doing, set power to about 35% N1"),
            ("a1-68", "Rod says: lower the flaps to 5 by pressing F7 three times"),
            ("Lower the flaps to 15 by pressing F7 twice.", null),
            ("Press 'G' to lower the landing gear and maintain glideslope.", null),
            ("Set flaps to 30 by pressing f7 twice and maintain glideslope.", null),
            ("a1-79", "Rod says: you probably need about 55% N1 to maintain 150 knots on the glide slope"),
            ("Press F2 to activate thrust reverses and come to a stop on the runway.", null),
            ("a1-86", "Rod says: press F1 to bring the engines back to idle"),
        ],
        ["ATP_Lesson02"] =
        [
            ("a2-1", "Rod says: they say that everything that goes up must come down"),
            ("a2-2", "Rod says: if you want to start over, press Escape"),
            ("You are flying: Maintain heading 255, 300 knots indicated, and 28,000 feet.", null),
            ("a2-7", "Rod says: try reducing power to about 35% N1"),
            ("a2-14", "Rod says: press Shift+2 to bring up the radio stack"),
            ("a2-18", "Rod says: press Shift+2 again"),
            ("Watch the HSI for station reception, then start decent at 60 DME.", null),
            ("Descend to 8,000 at about 2,250 fpm and track the 255 inbound course.", null),
            ("a2-24a", "Rod says: I'd suggest setting power to about 35% N1"),
            ("a2-64", "Rod says: there's the glideslope coming in"),
            ("Landing gear down, flaps to 30, slow to 150 knots, autobrakes to 3, arm the spoilers.", null),
            ("a2-71", "Rod says: press and hold F2 for the thrust reversers"),
            ("a2-72", "Rod says: press F1 to disengage the thrust reversers"),
        ],
        ["ATP_Lesson03"] =
        [
            ("You are flying: Fly to the Olympia VOR then the Seattle VOR.", null),
            ("Slow to 250 knots and track inbound to the Seattle VOR.", null),
            ("Turn left and track the 326 degree course, descend to 2,200 feet, and slow to 200 knots.", null),
        ],
        ["ATP_Checkride"] = [("CHECK11", "The examiner says: go ahead and configure the aircraft for takeoff")],
    };

    /// <summary>The notices of a lesson, in the order of the lesson (empty = it works as in FSX).</summary>
    /// <summary>
    /// The solo flights (no script, no FSX texts to hang a hint on): their notices are shown in the messages when the flight
    /// starts. The FSX briefings (the flight's Description and the FSWeb page) stay as they are.
    /// </summary>
    private static readonly Dictionary<string, Item[]> Solo = new(StringComparer.OrdinalIgnoreCase)
    {
        // Bremerton: the MSFS runway is 02/20 (FSX 01/19), 330 m south-west of the FSX one (SceneryCorrections)
        ["Solo_Private_TrafficPattern"] =
        [
            new("Briefing: \"Depart Runway 19 at Bremerton\"",
                "In MSFS: Bremerton's runway is numbered 02/20 (01/19 in FSX): depart runway 20 and fly the left hand pattern."),
        ],
        // compat 21/11: McChord VOR (TCM 109.60) 15 deg E in MSFS, 22 in FSX; NAV2 set to 031 (StartCorrections.Radios)
        ["Solo_Instrument_VOR"] =
        [
            new("Briefing: \"Continue tracking the 025 degree course on Nav2\"",
                "In MSFS: the McChord VOR (TCM 109.60, NAV2) has today's magnetic variation, 7 degrees less than in FSX, so its radials "
                + "are 7 degrees higher for the same line on the ground: the FSX 025 course is the 032 course in MSFS. NAV2 is already "
                + "set to 031 (024 in FSX)."),
        ],
        // compat geo 19/11: IPAE 16R glide slope 2.80 degrees in FSX, 3.00 in MSFS (the localizer is the same)
        ["Solo_Instrument_ILS"] =
        [
            new("ILS Runway 16R at Paine Field",
                "In MSFS the glide slope of the Paine 16R ILS is 3.00 degrees (2.80 in FSX): a little steeper, about 20 feet per "
                + "nautical mile more; the localizer is the same."),
        ],
        ["Solo_Instrument_Scan"] =
        [
            new("NAV2 on the McChord VOR (TCM 109.60)",
                "In MSFS: NAV2 is set to 031 instead of 024: the McChord VOR has today's magnetic variation, 7 degrees less than in FSX "
                + "(the same line on the ground). The task of this flight uses the SEA VOR on NAV1, unchanged."),
        ],
        ["Solo_Commercial_EngineFailure"] =
        [
            new("Engine failures",
                "As in FSX, the left engine fails at a random moment between 1 and 3 minutes of flight and the right one between 2 "
                + "and 4 minutes: real MSFS engine failures, repaired when the flight ends or restarts. The Renton NDB (353, ADF) "
                + "no longer exists in MSFS and comes back with the Rod Machado package."),
        ],
        // compat 21/11: W16 First Air Field 07/25 is 567 m (1,860 ft) in MSFS
        ["Solo_Commercial_ShortfieldTakeoff"] =
        [
            new("Briefing: \"The runway is 2095 feet long\"",
                "In MSFS the runway of First Air Field (W16) is about 1,860 feet long: shorter than in FSX. NAV2 is set to 031 instead "
                + "of 024 (the McChord VOR has today's magnetic variation)."),
        ],
        // compat 21/11: the start is on KPAE 16R/34L, the long runway (2,865 m); 16L/34R is 915 m
        ["Solo_ATP_Takeoff"] =
        [
            new("Briefing: \"You're cleared for takeoff on runway 34R at Paine Field\"",
                "In MSFS (and today) the runway you start on is 34L, the long one (2,865 m), as the FSX flight put you there: Paine's "
                + "34R is the short parallel runway (915 m)."),
        ],
        ["Solo_ATP_Landing"] =
        [
            new("Briefing: \"You're cleared to land on runway 34R\"",
                "Land on 34L, the long runway straight ahead (2,865 m): Paine's 34R is the short parallel runway (915 m), too short "
                + "for the 737."),
        ],
        ["Solo_ATP_FullIls"] =
        [
            new("RITTS outer marker (NDB PA 396)",
                "The RITTS NDB (396, ADF) no longer exists in MSFS and comes back with the Rod Machado package. In MSFS the glide "
                + "slope of the Paine 16R ILS is 3.00 degrees (2.80 in FSX)."),
        ],
    };

    /// <summary>
    /// What is different in every lesson (first group of the tab, 6/12): the airplanes, the FSX keys, the magnetic
    /// variation, the ATC, the difficulty, the solo flights. Topic, then what to know in MSFS.
    /// </summary>
    /// <summary>
    /// The C172 lessons flown with the C172 G1000 (no Classic in the user's MSFS, fasi finali §7): shown at the start of
    /// every C172 lesson and first in the Differences tab.
    /// </summary>
    public const string G1000Notice =
        "Your MSFS 2024 has no Cessna 172 Classic, so this lesson flies the Cessna 172 G1000. Rod describes the classic "
        + "instruments: on the G1000 the airspeed indicator is the tape on the left of the screen in front of you (PFD), the "
        + "altimeter the tape on the right with the vertical speed beside it, the attitude indicator the background, the heading "
        + "indicator the compass rose below; the radios and the GPS are the G1000 ones, and the autopilot is the GFC 700 (AP, "
        + "HDG, ALT keys). The instruments Rod points at are not highlighted.";

    /// <summary>What is different in every lesson; first the C172 G1000 when the lessons fly it.</summary>
    public static IReadOnlyList<Item> General => GeneralFor(AircraftProfile.C172);

    public static IReadOnlyList<Item> GeneralFor(AircraftProfile c172) => c172 == AircraftProfile.C172G1000
        ? [new("Cessna 172 G1000", G1000Notice), .. Common]
        : Common;

    private static IReadOnlyList<Item> Common { get; } =
    [
        new("Airplanes",
            "The FSX Cessna 172SP is the Cessna 172 Classic (its NAV1 and GPS are the GNS 530), the Beechcraft Baron 58 is the Baron "
            + "G58 (G1000 NXi) and the Boeing 737-800 is the 737 MAX 8. Rod's numbers are those of the FSX airplanes: where the MSFS "
            + "one flies differently, a Tip says what it needs, and the lesson accepts it."),
        new("Ctrl+[ and Ctrl+]",
            "The two FSX lesson keys are the taxi light switch (Ctrl+[) and the pitot heat switch (Ctrl+]) of the cockpit, or the "
            + "buttons of the Commands tab. As in FSX, Ctrl+] while Rod talks skips the sentence he is saying."),
        new("Other FSX keys",
            "Rod's keys are those of FSX (F7 flaps, G gear, Num Pad views...): every MSFS installation has its own bindings, so the "
            + "Tips name the MSFS command (as in Options > Controls), not a key. Ctrl+; (restart) and Esc (end) are Restart and End "
            + "lesson in the Commands tab."),
        new("Headings and courses",
            "FSX had the magnetic variation of 2006, about 2.5 degrees more than MSFS around Seattle. Inside the lessons Rod's "
            + "autopilot and the checks work with the FSX variation, and those 2-3 degrees are well inside every check: fly the "
            + "numbers he gives on your instruments. Outside the lessons nothing is changed. Where a radio course of a solo flight "
            + "differs (the McChord VOR), its Tip says so."),
        new("ATC",
            "The FSX ATC and its numbered menu are not used: the lessons check the radios and wait for Ctrl+], and MSFS ATC is "
            + "optional. Private lesson 5 (the ATC lesson) says at every step what to do instead."),
        new("Difficulty",
            "New in MSFS: Easy (Commands tab) widens the tolerances and the checkride limits by 25 % and gives 50 % more time before "
            + "Rod insists, before a check starts and before a time limit. The numbers in the Tips follow the difficulty."),
        new("Solo flights",
            "They have no script, as in FSX: their Tips appear in the messages when the flight starts, and here."),
    ];

    public static IReadOnlyList<Item> For(string lessonId)
    {
        if (Solo.TryGetValue(lessonId, out var solo)) return solo;
        if (!Map.TryGetValue(lessonId, out var entries)) return [];
        var items = new List<Item>();
        foreach (var (key, when) in entries)
            if (LessonHints.Describe(key) is { } notice && !items.Any(i => i.Notice == notice))
                items.Add(new Item(when ?? LessonHints.Localized(key), notice));
        return items;
    }

    /// <summary>Ids of the lessons that have at least one notice.</summary>
    public static IEnumerable<string> LessonsWithNotices => Map.Keys.Concat(Solo.Keys);

    /// <summary>Every hint key used by a lesson (to check that no hint is left out of the tab).</summary>
    public static IEnumerable<string> UsedKeys => Map.Values.SelectMany(v => v.Select(e => e.Key));
}
