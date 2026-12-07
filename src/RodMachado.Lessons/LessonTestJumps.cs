namespace RodMachado.Lessons;

/// <summary>
/// Test aid (26/11): puts the aircraft and the lesson script at a late point of a lesson, to fly its end again
/// without the whole first part. Only from the desktop command center (Ctrl+Shift+J; Ctrl+Shift+K and Ctrl+Shift+L for the second and third jumps): the section skip of the panel was
/// removed on 22/11 because it breaks the sense of the lesson, this is not for the pilot.
/// </summary>
/// <param name="State">State constant of the script the lesson goes on from (CaseFinal1...).</param>
/// <param name="Description">What the pilot finds and what comes next (command center).</param>
/// <param name="BearingTrue">Where the aircraft goes: true bearing and distance (nm) from the start of the lesson...</param>
/// <param name="DistanceNm">...distance in nautical miles.</param>
/// <param name="HeadingTrue">Heading of the aircraft, degrees true.</param>
/// <param name="AltFeet">Altitude, feet MSL.</param>
/// <param name="Knots">Airspeed (body velocity), knots.</param>
/// <param name="Globals">Script variables as the earlier states would have left them (targets and checks).</param>
/// <param name="GearDown">Landing gear down at the jump.</param>
/// <param name="FlapsIndex">Flaps handle position (0 up; G58: 1 approach, 2 full).</param>
/// <param name="Throttle">Throttle lever of every engine, 0-1.</param>
/// <param name="AutopilotOff">The autopilot off at the jump (the script switched it off in an earlier state).</param>
/// <param name="Obs1">NAV1 OBS at the jump, as the earlier states would have left it (null: unchanged).</param>
/// <param name="Nav1Mhz">NAV1 frequency at the jump, as the pilot would have set it (null: unchanged).</param>
/// <param name="Nav2Mhz">NAV2 frequency at the jump (null: unchanged).</param>
public sealed record LessonTestJump(string State, string Description, double BearingTrue, double DistanceNm, double HeadingTrue,
    double AltFeet, double Knots, IReadOnlyList<(string Name, double Value)> Globals, bool GearDown = false, int FlapsIndex = 0,
    double Throttle = 0.85, bool AutopilotOff = false, double? Obs1 = null, double? Nav1Mhz = null, double? Nav2Mhz = null)
{
    /// <summary>
    /// Second jumps (Ctrl+Shift+K), for lessons with two places worth flying again. Commercial 1 (30/11): a few miles
    /// before the landing, to fly the end again after comm-1-runway-check-on-final.
    /// </summary>
    private static readonly Dictionary<string, LessonTestJump> SecondJumps = new(StringComparer.OrdinalIgnoreCase)
    {
        // Commercial 1, final at Bremerton: 4.5 nm out on the extended centerline of runway 20 at 1,400 ft (about 950 ft
        // above the field), gear down, flaps up, 15" and 138 kt. CaseFinal2_5 waits for 135 kt or less
        // (comm-g58-slow-with-gear-down), then Rod asks for the flaps; CaseFinal3 "line up with runway 19, begin your
        // descent" (some 3 nm out), approach at 115 (comm-1-g58-approach-speed), the landing checklist C1-105..107 and the
        // landing. The runway check is on from CaseFinal3 (comm-1-runway-check-on-final).
        ["Commercial_Lesson01"] = new("CaseFinal2_5",
            "1,400 ft, 138 kt, gear down, 4.5 nm from runway 20 of Bremerton on the centerline: Rod asks for the flaps, then the final and the landing",
            33, 4.5, 213, 1400, 142,
            [
                ("nAltitudeTarget", 1400), ("nAltitudeToleranceMax", 100), ("nAltitudeToleranceMin", -100), ("bAltitudeCheck", 1),
                ("nMPTarget", 15), ("nMPToleranceMax", 1), ("nMPToleranceMin", -1),   // MP check off: time to set 15"
                ("nSpeedTarget", 135), ("nSpeedToleranceMax", 10), ("nSpeedToleranceMin", -10),
                ("bLandingGear737Target", 1), ("bLandingGear737Check", 1),
                ("bToleranceCheck", 1), ("nThrottleHold", 0),
            ],
            GearDown: true, FlapsIndex: 0, Throttle: 0.55),
        // ATP 2, the end of the descent (2/12): 8,000 ft, 250 knots, 4 nm east of Paine on the 255 course inbound
        // (the 075 radial, 095 true with the station's 20 degrees), heading 275 true as in the flight of 22:52 (NAV1 PAE
        // 110.6 OBS 255, NAV2 GEG 115.5 as the pilot set them). CaseDesc3_1 waits for the VOR crossing (FROM, DME under 5):
        // at 8,000-8,500 ft "you're over the VOR now, good job" (a2-50), then CaseTurn1 and the ILS into Seattle.
        // Bearing and distance from the start of the lesson (47.696454, -119.471603).
        ["ATP_Lesson02"] = new("CaseDesc3_1",
            "8,000 ft, 250 knots, 4 nm before Paine on the 255 course inbound: the VOR crossing, then Rod's ILS approach into Seattle",
            277.82, 109.94, 275, 8000, 290,   // true airspeed: 250 indicated at 8,000 ft
            [
                ("nAltitudeTarget", 8000), ("nAltitudeToleranceMax", 300), ("nAltitudeToleranceMin", -300), ("bAltitudeCheck", 1),
                ("nSpeedTarget", 250), ("nSpeedToleranceMax", 20), ("nSpeedToleranceMin", -25), ("bSpeedCheck", 1),
                ("nHeadingTarget", 255), ("nHeadingToleranceMax", 10), ("nHeadingToleranceMin", -10), ("bHeadingCheck", 1),
                ("bLocalizerCheck", 0), ("nLocalizerTolerance", 3), ("nVORSelect", 1),
                ("bToleranceCheck", 1), ("nThrottleHold", 0),
            ],
            Throttle: 0.6, AutopilotOff: true, Obs1: 255, Nav1Mhz: 110.60, Nav2Mhz: 115.50),
        // ATP 3, before the Seattle VOR (3/12): 6,000 ft, 250 knots, 3.9 nm before SEA on the 022 course inbound, heading
        // 041 true, where the flight of 00:19 was at 00:29:23 (47.3858, -122.3731) with the radios of the clearance (NAV1 SEA
        // 116.80 OBS 022, NAV2 OLM 113.40). Case1stSeg_5 waits for the VOR crossing: at 6,000 (-35/+500) and 250 knots "OK,
        // good job" (a3-16), then CaseTurn1: left to the 326 course, 2,200 feet, 200 knots, NOLLA and the ILS into Boeing
        // Field. Bearing and distance from the start of the lesson (46.639231, -122.918124).
        ["ATP_Lesson03"] = new("Case1stSeg_5",
            "6,000 ft, 250 knots, 4 nm before the Seattle VOR on the 022 course inbound: the VOR crossing, then the turn to the 326 course and NOLLA",
            26.26, 50.07, 41, 6000, 275,   // true airspeed: 250 indicated at 6,000 ft
            [
                // the altitude check stays off as in the lesson (Case1stSeg_1 turns it off, CaseTurn1_2 on at NOLLA): on, 3/12
                // 00:46 CaseTurn1's 2,200 ft target gave "Descend to 2200 feet" right over the VOR, 40 s later the lesson ended
                ("nAltitudeTarget", 6000), ("nAltitudeToleranceMax", 500), ("nAltitudeToleranceMin", -35), ("bAltitudeCheck", 0),
                ("nSpeedTarget", 250), ("nSpeedToleranceMax", 25), ("nSpeedToleranceMin", -15), ("bSpeedCheck", 1),
                ("bLocalizerCheck", 0), ("nLocalizerTolerance", 4), ("bDoOnce", 0), ("bWarnSpeed", 0),
                ("bToleranceCheck", 1), ("bToleranceTimeCheck", 1), ("nThrottleHold", 0),
            ],
            Throttle: 0.6, AutopilotOff: true, Obs1: 22, Nav1Mhz: 116.80, Nav2Mhz: 113.40),
    };

    /// <summary>The second test jump of a lesson (Ctrl+Shift+K; null: none).</summary>
    public static LessonTestJump? Second(string lessonId) => SecondJumps.GetValueOrDefault(lessonId);

    /// <summary>Third jumps (Ctrl+Shift+L). ATP 3 (3/12): just before the turn to 085 toward the localizer.</summary>
    private static readonly Dictionary<string, LessonTestJump> ThirdJumps = new(StringComparer.OrdinalIgnoreCase)
    {
        // ATP 3, outbound leg of the course reversal: heading 265 (FSX magnetic, 280 true), 2,200 ft, 200 kt, NAV1 on the
        // Boeing Field ILS (IBFI 110.90, OBS 130), NAV2 on Seattle; where the 3/12 00:52 flight was at 01:01:15 (IBFI DME
        // 18.4, SEA DME 21.8, 12.6 degrees off the localizer), CaseTurn2_3's timer at 66 of its 90 s: about 25 s later
        // "turn right to heading 085, slow to 180 knots and set flaps to 5", then CaseTurn2_4 waits for the CDI to move
        ["ATP_Lesson03"] = new("CaseTurn2_3",
            "2,200 ft, 200 knots, heading 265 on the outbound leg, NAV1 on the Boeing Field ILS: in about 25 s the turn to 085, then the localizer (landing lights on)",
            11.16, 67.60, 280, 2200, 207,   // true airspeed: 200 indicated at 2,200 ft
            [
                ("nAltitudeTarget", 2200), ("nAltitudeToleranceMax", 300), ("nAltitudeToleranceMin", -30), ("bAltitudeCheck", 1),
                ("nSpeedTarget", 200), ("nSpeedToleranceMax", 15), ("nSpeedToleranceMin", -15), ("bSpeedCheck", 1),
                ("nHeadingTarget", 265), ("nHeadingToleranceMax", 10), ("nHeadingToleranceMin", -10), ("bHeadingCheck", 1),
                ("bLocalizerCheck", 0), ("nLocalizerTolerance", 2), ("bDoOnce", 0), ("nTimer", 66),
                ("bToleranceCheck", 1), ("bToleranceTimeCheck", 1), ("nThrottleHold", 0),
            ],
            Throttle: 0.44, AutopilotOff: true, Obs1: 130, Nav1Mhz: 110.90, Nav2Mhz: 116.80),
    };

    /// <summary>The third test jump of a lesson (Ctrl+Shift+L; null: none).</summary>
    public static LessonTestJump? Third(string lessonId) => ThirdJumps.GetValueOrDefault(lessonId);

    /// <summary>Test jump 1 (Ctrl+Shift+J), 2 (Ctrl+Shift+K) or 3 (Ctrl+Shift+L) of a lesson (null: none).</summary>
    public static LessonTestJump? Number(int number, string lessonId) =>
        number switch { 2 => Second(lessonId), 3 => Third(lessonId), _ => For(lessonId) };

    /// <summary>The lessons with test jump 1, 2 or 3.</summary>
    public static IEnumerable<string> LessonsWith(int number) =>
        number switch { 2 => SecondJumps.Keys, 3 => ThirdJumps.Keys, _ => Jumps.Keys };

    /// <summary>The tolerance checks of stdChkTolerances.abl: all off, then the jump turns on the ones it needs.</summary>
    public static readonly string[] AllChecks =
    [
        "bRPMCheck", "bSpeedCheck", "bThrottleCheck", "bPitchCheck", "bRollCheck", "bHeadingCheck", "bAltitudeCheck",
        "bGlideslopeCheck", "bLocalizerCheck", "bElevatorCheck", "bAileronCheck", "bRudderCheck", "bFlapsCheck", "bRunwayCheck",
        "bOBS1Check", "bOBS2Check", "bParkingBrakeCheck", "bLandingLightsCheck", "bVertSpeedCheck", "bFlaps737Check",
        "bN1737Check", "bLandingGear737Check", "bMPCheck", "bCowlFlapsCheck", "bPropCheck",
    ];

    private static readonly Dictionary<string, LessonTestJump> Jumps = new(StringComparer.OrdinalIgnoreCase)
    {
        // Commercial 1, just before the GPS: level at 4,000 ft after the go-around climb (CaseClimb5_3/5_4), accelerating
        // to the cruise speed (patched 182 +/-15 kt for the G58). Rod then asks for 22" and 2300 RPM, closed cowl flaps,
        // and the direct course to Bremerton on the GPS (CaseFinal1_3). 30 nm out on the extended centerline of runway 20
        // (the start is on runway 20, heading 213 true). The script is timed, not placed: from here to the GPS, the 150 s
        // straight leg after Ctrl+[, then the descent starts; it should start some 15 nm out (26/11 00:40: 72 s of descent
        // at 205 kt, 150 s from the level-off at 1,400 ft to "line up with runway 19", which wants ~3 nm to go). From 20 nm
        // the descent began 5 nm out: level at 1,400 ft over the field, flaps 7 nm past it.
        ["Commercial_Lesson01"] = new("CaseFinal1",
            "4,000 ft, 182 kt, 30 nm north-east of Bremerton: Rod asks for 22\" and 2300 RPM, cowl flaps closed, then the GPS",
            33, 30, 213, 4000, 182,
            [
                ("nAltitudeTarget", 4000), ("nAltitudeToleranceMax", 100), ("nAltitudeToleranceMin", -100), ("bAltitudeCheck", 1),
                ("nSpeedTarget", 182), ("nSpeedToleranceMax", 15), ("nSpeedToleranceMin", -15), ("bSpeedCheck", 1),
                ("nFlapsTarget", 0), ("bToleranceCheck", 1), ("bDoOnce", 1),
                ("nThrottleHold", 0),   // throttle.abl THROTTLE_MANUAL: the start (CaseInit) holds the throttle at idle
            ]),
        // Commercial 2, on the downwind leg at 3,500 ft just past the threshold of runway 7 at Cashmere (8S2): gear down,
        // approach flaps, 130 kt (comm-2-g58-downwind-speed), heading 250 magnetic (~265 true, runway 7 is 090 true). The
        // script waits in CaseAbeam1_3 for the threshold 20 degrees behind the wing (bearing to nPoint[0] <= 160), then
        // "The runway is 45 degrees behind you. Turn to heading 160." (base), idle and full flaps, and the turn to final.
        // The start of the lesson is the threshold: the jump is 1.5 nm north of the runway and 0.3 nm before abeam (bearing
        // to the threshold 191), some 25 s to the base turn. Left traffic: the pattern is north of the runway.
        ["Commercial_Lesson02"] = new("CaseAbeam1_3",
            "downwind at 3,500 ft, 130 kt, gear down and approach flaps, abeam the threshold of runway 7: Rod soon asks for the base turn",
            11.3, 1.53, 265, 3500, 130,
            [
                ("nAltitudeTarget", 3500), ("nAltitudeToleranceMax", 100), ("nAltitudeToleranceMin", -100), ("bAltitudeCheck", 1),
                ("nSpeedTarget", 130), ("nSpeedToleranceMax", 10), ("nSpeedToleranceMin", -10), ("bSpeedCheck", 1),
                ("nHeadingTarget", 250), ("nHeadingToleranceMax", 10), ("nHeadingToleranceMin", -10), ("bHeadingCheck", 1),
                ("nRollTarget", 0), ("nRollToleranceMax", 30), ("nRollToleranceMin", -30), ("bRollCheck", 1),
                ("bLandingGear737Target", 1), ("bLandingGear737Check", 1),
                ("nFlapsTarget", 1), ("bFlapsCheck", 1),
                ("nMPTarget", 15), ("bToleranceCheck", 1), ("bDoOnce", 1),
                ("nThrottleHold", 0),
            ],
            GearDown: true, FlapsIndex: 1, Throttle: 0.65),
        // ATP 1, Rod takes the airplane, where he took it in the lesson flown in full (02/12 22:34:49, flight
        // 20261202-221837): 12,000 ft, 251 kt, heading 091 magnetic (106 true) after the turn to 090, 53 nm from the
        // start (bearing 2.1 true), about 3 degrees east of the 161 course to Seattle (SEA 116.8). CaseFinal1 (5 s): "let
        // me fly for a minute" (a1-59), AP heading 210 (atp-1-intercept-heading; FSX 190: a 120 degree turn to the right), the A/T armed with SPD 250, NAV1
        // 116.8 OBS 161; VOR/LOC is pressed when the turn is over (Boeing737VorLocWaits) and captures while closing on
        // the course; Rod hands back at 40 DME on course (a1-60: lever at half travel).
        ["ATP_Lesson01"] = new("CaseFinal1",
            "12,000 ft, 250 kt, heading 090 after the turn, 53 DME north of Seattle, 3 degrees east of the 161 course: Rod takes the airplane, turns to 210 and arms VOR/LOC",
            2.08, 53.13, 106, 12000, 301,   // true airspeed: 251 indicated at 12,000 ft
            [
                ("nAltitudeTarget", 12000), ("nAltitudeToleranceMax", 200), ("nAltitudeToleranceMin", -200), ("bAltitudeCheck", 1),
                ("nSpeedTarget", 250), ("nSpeedToleranceMax", 25), ("nSpeedToleranceMin", -25), ("bSpeedCheck", 1),
                ("nHeadingTarget", 90), ("nHeadingToleranceMax", 10), ("nHeadingToleranceMin", -10), ("bHeadingCheck", 1),
                ("nVORSelect", 2), ("bToleranceCheck", 1), ("nThrottleHold", 0),
                // the runway polygon of 34R/16L, set by CaseTakeoff (skipped by the jump): without it every point of the
                // landing was "off the runway" (2/12: on the centreline, Rod played commonLandOffStopOff)
                ("nPoint[1,0]", 47.46369), ("nPoint[1,1]", -122.3080), ("nPoint[2,0]", 47.46368), ("nPoint[2,1]", -122.3075),
                ("nPoint[3,0]", 47.43128), ("nPoint[3,1]", -122.3078), ("nPoint[0,0]", 47.43128), ("nPoint[0,1]", -122.3083),
            ],
            Throttle: 0.6, AutopilotOff: true),   // the levers of that flight at 250 knots
        // ATP 2, after Rod's talk and the slowdown: FL280 at 250 knots on the 255 radial outbound from Spokane (GEG 115.5),
        // 108 DME, the pilot flying (Case1stSeg switched off the autopilot and the autothrottle). Case1stSeg_1 waits for
        // 115 DME ("Change NAV1 to 110.6", about a minute), then the radios and the descent. The start of the lesson is
        // at 75 DME on that radial (276.7 true from GEG): the jump is 32.9 nm further on, bearing 275.4 true. Knots is the
        // true airspeed of the pose: 250 knots indicated at FL280 is about 378 true (the start: 285 indicated, 430 true).
        ["ATP_Lesson02"] = new("Case1stSeg_1",
            "FL280, 250 knots, 108 DME outbound from Spokane on the 255 radial, autopilot off: Rod soon asks to set NAV1 to 110.6",
            275.4, 32.9, 272, 28000, 378,
            [
                ("nAltitudeTarget", 28000), ("nAltitudeToleranceMax", 300), ("nAltitudeToleranceMin", -300), ("bAltitudeCheck", 1),
                ("nSpeedTarget", 250), ("nSpeedToleranceMax", 20), ("nSpeedToleranceMin", -25), ("bSpeedCheck", 1),
                ("nHeadingTarget", 255), ("nHeadingToleranceMax", 10), ("nHeadingToleranceMin", -10), ("bHeadingCheck", 1),
                ("bToleranceCheck", 1), ("bDoOnce", 0), ("bReminder1", 0), ("nThrottleHold", 0),
            ],
            Throttle: 0.72, AutopilotOff: true),
        // Student 3, the last part (S3-61..66, the clips from FS2002): 5,000 ft, 90 kt, 2 nm north of the start, the climbs
        // and Rod's demonstrations done. CaseDesc2 hands over ("first, I want you to enter a descent and maintain a
        // heading"): idle, nose down, 90 kt; at 4,500 ft the right turn, at 4,000 the left one, level at 3,000.
        ["Student_Lesson03"] = new("CaseDesc2",
            "5,000 ft, 90 kt, autopilot off: Rod hands over for the last descent with turns (S3-61..66, the clips from FS2002)",
            0, 2, 10, 5000, 99,
            [("bReminder1", 0), ("bReminder2", 0), ("bReminder3", 0), ("nThrottleHold", 0)],
            Throttle: 0.7, AutopilotOff: true),
        // Student 5, just after the takeoff from runway 20 of Bremerton: 0.35 nm past the threshold, about 150 ft above the
        // runway, 65 kt, full power. CaseRolling1_1 waits for the pitch of the climb (10 degrees +-5, the "55 knots" reminders
        // done), then S5-14 and S5-15 (from FS2002: "at 500 feet lower the nose and accelerate to 90 knots") and CaseClimb1.
        ["Student_Lesson05"] = new("CaseRolling1_1",
            "Just after the takeoff from runway 20 of Bremerton, 150 ft, 65 kt, full power: raise the nose to 10 degrees, then Rod talks about the climb (S5-14, S5-15)",
            207.8, 0.35, 213, 600, 68,
            [
                ("bReminder1", 1), ("bReminder2", 1), ("bReminder3", 1),
                ("nPitchTarget", 10), ("nPitchToleranceMax", 5), ("nPitchToleranceMin", -5), ("bPitchCheck", 1), ("bWithinTolerance", 0),
                ("bRunwayCheck", 0), ("bCrashCheck", 0), ("bThrottleCheck", 0), ("bRollCheck", 0), ("bToleranceCheck", 1), ("nThrottleHold", 0),
            ],
            Throttle: 1.0),
        // Private 2, the end of the second steep turn (CaseTurn2_4): 5,000 ft, 100 kt, rolled out on heading 030 (047 true),
        // 3 nm from the start. Rod judges the turn, the autopilot takes the airplane back to 5,000 ft (priv-2-retry-at-5000)
        // and the "fly again" countdown starts: the command then brings back the second turn.
        ["Private_Lesson02"] = new("CaseTurn2_4",
            "5,000 ft, 100 kt, the second steep turn just finished: Rod judges it, then the \"fly again\" countdown (priv-2-retry-at-5000)",
            50, 3, 47, 5000, 110,
            [
                ("nRollMax", 0), ("nRollMin", 0), ("nAltitudeMax", 0), ("nAltitudeMin", 0), ("nSpeedMax", 0), ("nSpeedMin", 0),
                ("nFinalHeading", 30), ("nMinAlt", 4980), ("nMaxAlt", 5020), ("bToleranceCheck", 0), ("nThrottleHold", 0),
            ],
            Throttle: 0.8, AutopilotOff: true),
        // ATP 3, 3 nm before the Olympia VOR (OLM 113.4, NAV1, OBS 343) at FL180, 300 kt, heading 343 (003 true), the pilot
        // flying (Case1stSeg gave the airplane, atp-3-no-speed-check-while-rod-flies: 275-315 kt). Past the VOR, Case1stSeg_1:
        // slow to 250, track to the Seattle VOR; then the radios (Case1stSeg_2) and the descent to cross SEA at 6,000.
        // Rod's talk at the start (the speed patch) is in the first 2 minutes: no jump needed for it.
        ["ATP_Lesson03"] = new("Case1stSeg_1",
            "FL180, 300 kt, 3 nm before the Olympia VOR, autopilot off: past the VOR Rod asks to slow to 250 and track to Seattle",
            1.9, 17.0, 3, 18000, 390,   // true airspeed: 408 gave 318 indicated (1/12)
            [
                ("nAltitudeTarget", 18000), ("nAltitudeToleranceMax", 300), ("nAltitudeToleranceMin", -300), ("bAltitudeCheck", 1),
                ("nSpeedTarget", 300), ("nSpeedToleranceMax", 15), ("nSpeedToleranceMin", -25), ("bSpeedCheck", 1),
                ("nHeadingTarget", 343), ("nHeadingToleranceMax", 5), ("nHeadingToleranceMin", -5), ("bHeadingCheck", 1),
                ("bToleranceCheck", 1), ("bToleranceTimeCheck", 1), ("nThrottleHold", 0),
            ],
            Throttle: 0.6, AutopilotOff: true, Obs1: 343),
        // Instrument 1, outbound from Paine (PAE 110.6) after the VOR: 1.3 nm north of the station and 0.25 nm east of the
        // 340 radial (360 true: the station's declination is 20 E), 3,000 ft, 100 kt, heading 340 (FSX magnetic, 357 true),
        // OBS 340, the pilot flying (CaseTalk2 gave the airplane back). CaseTOD1 sees the heading check on and asks to
        // intercept and track the 340 course outbound; CaseTOD1_1 waits for the needle (instr-1-outbound-either-side: either
        // side of the course), then the descent to 2,000 ft at 90 kt and the procedure turn. Start of the lesson: 3 nm back
        // from the FSX start (StartCorrections), 12 nm from PAE.
        ["Instrument_Lesson01"] = new("CaseTOD1",
            "3,000 ft, 100 kt, just past the Paine VOR heading 340, OBS 340: Rod asks to intercept and track the 340 course outbound",
            103.8, 11.83, 357, 3000, 106,
            [
                ("nAltitudeTarget", 3000), ("nAltitudeToleranceMax", 100), ("nAltitudeToleranceMin", -100), ("bAltitudeCheck", 1),
                ("nSpeedTarget", 100), ("nSpeedToleranceMax", 10), ("nSpeedToleranceMin", -10), ("bSpeedCheck", 1),
                ("nHeadingTarget", 340), ("nHeadingToleranceMax", 10), ("nHeadingToleranceMin", -10), ("bHeadingCheck", 1),
                ("nOBS1Target", 340), ("nVORSelect", 1), ("bToleranceCheck", 1), ("nThrottleHold", 0),
            ],
            Throttle: 0.8, AutopilotOff: true, Obs1: 340),
    };

    /// <summary>The test jump of a lesson (null: none).</summary>
    public static LessonTestJump? For(string lessonId) => Jumps.GetValueOrDefault(lessonId);

    public static IEnumerable<string> Lessons => Jumps.Keys;

    /// <summary>The lessons with a second jump (Ctrl+Shift+K).</summary>
    public static IEnumerable<string> SecondLessons => SecondJumps.Keys;

    /// <summary>Point at <paramref name="distanceNm"/> along the true <paramref name="bearing"/> from (lat, lon), great circle.</summary>
    public static (double Lat, double Lon) Destination(double lat, double lon, double bearing, double distanceNm)
    {
        const double EarthNm = 3440.065;
        double Rad(double d) => d * Math.PI / 180;
        var d = distanceNm / EarthNm;
        var (p1, l1, b) = (Rad(lat), Rad(lon), Rad(bearing));
        var p2 = Math.Asin(Math.Sin(p1) * Math.Cos(d) + Math.Cos(p1) * Math.Sin(d) * Math.Cos(b));
        var l2 = l1 + Math.Atan2(Math.Sin(b) * Math.Sin(d) * Math.Cos(p1), Math.Cos(d) - Math.Sin(p1) * Math.Sin(p2));
        return (p2 * 180 / Math.PI, (l2 * 180 / Math.PI + 540) % 360 - 180);
    }
}
