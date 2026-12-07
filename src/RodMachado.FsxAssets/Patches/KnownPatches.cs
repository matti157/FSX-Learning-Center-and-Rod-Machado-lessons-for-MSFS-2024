namespace RodMachado.FsxAssets.Patches;

/// <summary>
/// Catalogue of known bugs in the original FSX lesson scripts and their fixes.
/// Paths are relative to the FSX "lessons" folder, as text (paths and patterns are case-insensitive for the file name only).
/// </summary>
public static class KnownPatches
{
    public static IReadOnlyList<AblPatch> All { get; } =
    [
        .. TimeOutGuards,
        new(
            Id: "comm-checkride-climb-power",
            File: "comm/commercial checkride.abl",
            Description: "Commercial checkride, first climb (CaseClimb1_1 at 1,600 ft): the script sets nMPTarget 22 and nRPMTarget 2300 "
                       + "(cruise power) but its error is kMP25 \"You did not set the manifold pressure to 25 inches for climb\" and "
                       + "the instruction is a normal cruise climb, 25 inches and 2,500 rpm as in Commercial lesson 2. A pilot who sets "
                       + "25/2500 gets the MP error and a time out on the rpm; one who sets 22/2300 passes. Known FSX bug (Steam: "
                       + "\"MP 22 / 2300 RPM in a climb\"). The climb now checks 25/2500 (MP 22-27: the G58 makes about 24 at 5,000 ft); "
                       + "the level-off (CaseClimb1_3) sets 22/2300 again as in FSX.",
            Source: "Lesson bench 30/11/2026, script analysis; Steam report",
            Edits:
            [
                new(@"(case CaseClimb1_1:[\s\S]*?nMPTarget\s*=\s*)22;", "${1}25; // RodMachadoLessons patch comm-checkride-climb-power (FSX: 22)"),
                new(@"(case CaseClimb1_1:[\s\S]*?nRPMTarget\s*=\s*)2300;", "${1}2500; // RodMachadoLessons patch comm-checkride-climb-power (FSX: 2300)"),
            ]),
        new(
            Id: "comm-checkride-g58-gear-down-speed",
            File: "comm/commercial checkride.abl",
            Description: "Commercial checkride, gear-down level-off at 3,500 ft with 22 inches / 2,300 rpm: the examiner checks 140 knots "
                       + "(+-15) and a miss is an error of the segment (\"You did not maintain 140 knots at 3,500 feet\"; two errors fail the "
                       + "checkride). In Commercial lesson 1 the MSFS Baron G58 flew 10-15 knots faster than the FSX Baron 58 with the gear down "
                       + "at the same power (129-146 instead of 120 at 17 inches, log 24/11), so at 22 inches it would settle around 150-160. "
                       + "Expect 150 (135-165) in both gear-down level-offs (CaseDesc1_2, CaseDesc3_2). Not flown: estimate from lesson 1.",
            Source: "Commercial 1 logs 24-25/11/2026; checkride analysed without a flight (25/11: no time to fly it)",
            Edits:
            [
                new(@"(case CaseDesc1_2:[\s\S]*?nSpeedTarget\s*=\s*)140;", "${1}150; // RodMachadoLessons patch comm-checkride-g58-gear-down-speed (FSX: 140)"),
                new(@"(case CaseDesc3_2:[\s\S]*?nSpeedTarget\s*=\s*)140;", "${1}150; // RodMachadoLessons patch comm-checkride-g58-gear-down-speed (FSX: 140)"),
            ]),
        new(
            Id: "comm-1-g58-mp-at-altitude",
            File: "comm/lesson 1.abl",
            Description: "Commercial lesson 1 asks for 25 inches of manifold pressure (checked +-1) in the climbs to 5,000 ft and keeps the "
                       + "check on at 5,000 ft. The MSFS 2024 Baron G58 has no turbo: with the throttles fully forward it makes 24.5 inches at "
                       + "4,000 ft and 23.9-24.1 at 5,000 ft (log 25/11), so the student stays below 24 at full power, Rod keeps saying "
                       + "\"increase manifold pressure to 25 inches\" and after 40 s out of tolerance the lesson ends as \"distracted\" "
                       + "(CaseClimb3_4). Accept 23 inches and above where Rod asks for 25 (the upper limit stays 26); a blue note says "
                       + "to keep the throttles fully forward.",
            Source: "Commercial 1 log 25/11/2026 23:37 (tester: full throttle, no more than 24 inches)",
            Edits:
            [
                new(@"(case CaseClimb1_2:[\s\S]*?nMPToleranceMin\s*=\s*)-1;", "${1}-2; // RodMachadoLessons patch comm-1-g58-mp-at-altitude (FSX: -1)"),
                new(@"(case CaseClimb3_1:[\s\S]*?nMPToleranceMin\s*=\s*)-1;", "${1}-2; // RodMachadoLessons patch comm-1-g58-mp-at-altitude (FSX: -1)"),
                new(@"(case CaseBase1_1:[\s\S]*?nMPToleranceMin\s*=\s*)-1;", "${1}-2; // RodMachadoLessons patch comm-1-g58-mp-at-altitude (FSX: -1)"),
            ]),
        new(
            Id: "comm-1-g58-speeds",
            File: "comm/lesson 1.abl",
            Description: "Commercial lesson 1 sets the power (manifold pressure and rpm, both checked +-1 inch / +-100 rpm) and then checks "
                       + "the speed that power gave the FSX Baron 58. The MSFS 2024 Baron G58 is faster at the same power: 186-190 knots "
                       + "instead of 170 at 25 inches / 2,500 rpm level at 4,000-5,000 ft, 129-140 instead of 120 at 17 inches with the gear "
                       + "down, 121-129 instead of 110 with approach flaps (log 24/11). Above 185 knots the lesson never leaves CaseFinal1 "
                       + "and Rod ends it as \"distracted\". The speed targets follow the G58 (170 -> 182, 120 -> 132, 110 -> 122, same "
                       + "tolerances); Rod's power settings and his words stay, a blue note gives the new speeds.",
            Source: "Commercial 1 log 24/11/2026 00:36 (tester: at 25 inches and 2,500 rpm the G58 is above 190 knots)",
            Edits:
            [
                new(@"(case CaseClimb2_3:[\s\S]*?nSpeedTarget\s*=\s*)170;", "${1}182; // RodMachadoLessons patch comm-1-g58-speeds (FSX: 170)"),
                new(@"(case CaseClimb3_3:[\s\S]*?nSpeedTarget\s*=\s*)170;", "${1}182; // RodMachadoLessons patch comm-1-g58-speeds (FSX: 170)"),
                new(@"(case CaseClimb5_4:[\s\S]*?nSpeedTarget\s*=\s*)170;", "${1}182; // RodMachadoLessons patch comm-1-g58-speeds (FSX: 170)"),
                new(@"(case CaseDesc3:[\s\S]*?nSpeedTarget\s*=\s*)120;", "${1}132; // RodMachadoLessons patch comm-1-g58-speeds (FSX: 120)"),
                new(@"(case CaseCruise2_1:[\s\S]*?nSpeedTarget\s*=\s*)110;", "${1}122; // RodMachadoLessons patch comm-1-g58-speeds (FSX: 110)"),
            ]),
        new(
            Id: "comm-g58-slow-with-gear-down",
            File: "comm/lesson 1.abl",
            Description: "Commercial lesson 1, back at Bremerton: at 15 inches with the gear down Rod asks to slow to 120 knots and the "
                       + "lesson waits for 120 or less (checked +-10 after 25 s). The MSFS 2024 Baron G58 at 15 inches with the gear down "
                       + "holds 135-138 knots level and needs the approach flaps and some 2.5 minutes to get to 120 (log 26/11 00:39: 138 "
                       + "kt for a minute, then 133 -> 120 with flaps 1). Wait for 135 instead (checked 125-145); Rod's power and words "
                       + "stay, a blue note gives the new speed.",
            Source: "Commercial 1 log 26/11/2026 00:39 (tester: with gear and flaps down the G58 stays at 130-140 knots)",
            Edits:
            [
                new(@"(case CaseFinal2_4:[\s\S]*?nSpeedTarget\s*=\s*)120;", "${1}135; // RodMachadoLessons patch comm-g58-slow-with-gear-down (FSX: 120)"),
            ]),
        new(
            Id: "comm-1-g58-approach-speed",
            File: "comm/lesson 1.abl",
            Description: "Commercial lesson 1, final at Bremerton: \"we'll use an approach speed of 105 knots, reduce your power as "
                       + "necessary\" (checked 95-115 from 10 s after Rod's words, 40 s out of tolerance end the lesson; the lesson waits "
                       + "for 105 or less). On the PAPI with the gear down and full flaps the MSFS 2024 Baron G58 holds 116-117 knots at 12 "
                       + "inches and 110-113 at 8 (log 26/11 23:09): it got to 105 only 150 ft above the runway, after 36 s out of "
                       + "tolerance. Approach speed 115 instead (checked 105-125): the lesson goes on some 400 ft up, with time for Rod's "
                       + "landing checklist before the flare.",
            Source: "Commercial 1 log 26/11/2026 23:00 (tester: the G58 descends faster than 105 even with full flaps and the power reduced)",
            Edits:
            [
                new(@"(case CaseFinal3:[\s\S]*?nSpeedTarget\s*=\s*)105;", "${1}115; // RodMachadoLessons patch comm-1-g58-approach-speed (FSX: 105)"),
            ]),
        new(
            Id: "comm-1-runway-check-on-final",
            File: "comm/lesson 1.abl",
            Description: "Commercial lesson 1, as comm-2-runway-check-on-final: the touchdown is a crash (stdhousekeeping.abl, bWOW with "
                       + "no runway check) until CaseFinal3_2 turns the runway check on, and CaseFinal3_2 comes after Rod's landing "
                       + "checklist C1-105/106/107 (29 s), queued when the speed reaches 115. A pilot who slows down late touches down "
                       + "during the checklist: 'Since you've crashed' (lesson bench 30/11, twice). The check only acts on the ground: it "
                       + "is turned on in CaseFinal3 (\"line up with runway 19\").",
            Source: "Lesson bench 30/11/2026 (Commercial_Lesson01: touchdown at 2002 s, 29 s after CaseFinal3_1)",
            Edits:
            [
                new(@"(case CaseFinal3:[\s\S]*?fnSQ_NormalMsg\(s101,0\);)",
                    "${1}\n\t\t\tif not bRunwayCheck then fnTolerance(TF_RUNWAY,ON,0); endif; // RodMachadoLessons patch comm-1-runway-check-on-final"),
            ]),
        new(
            Id: "comm-2-8s2-runway",
            File: "comm/lesson 2.abl",
            Description: "Commercial lesson 2, Cashmere-Dryden (8S2) runway 07/25: the FSX polygon of the runway (nPoint 0-3, also the "
                       + "point the pattern bearings are measured to) is 14 m from the MSFS runway (MSFS: center 47.51475, -120.48467, "
                       + "heading 090 true, 548 x 15 m; compat 21/11: \"runway center OUTSIDE, 1/4 corners inside\"). The polygon becomes "
                       + "the MSFS runway: 7.5 m either side of the centerline, 274 m either side of the center. The ground start moves "
                       + "with it (StartCorrections).",
            Source: "compat 21/11/2026 02:04 and Commercial 2 start 26/11/2026 23:22 (tester: the airplane starts left of the runway)",
            Edits:
            [
                new(@"(nPoint\[0,LAT\]\s*=\s*)47\.51491;", "${1}47.514817; // RodMachadoLessons patch comm-2-8s2-runway (FSX: 47.51491)"),
                new(@"(nPoint\[0,LON\]\s*=\s*)-120\.4885;", "${1}-120.488316; // RodMachadoLessons patch comm-2-8s2-runway (FSX: -120.4885)"),
                new(@"(nPoint\[1,LAT\]\s*=\s*)47\.5149;", "${1}47.514817; // RodMachadoLessons patch comm-2-8s2-runway (FSX: 47.5149)"),
                new(@"(nPoint\[1,LON\]\s*=\s*)-120\.4812;", "${1}-120.481024; // RodMachadoLessons patch comm-2-8s2-runway (FSX: -120.4812)"),
                new(@"(nPoint\[2,LAT\]\s*=\s*)47\.51478;", "${1}47.514683; // RodMachadoLessons patch comm-2-8s2-runway (FSX: 47.51478)"),
                new(@"(nPoint\[2,LON\]\s*=\s*)-120\.4811;", "${1}-120.481024; // RodMachadoLessons patch comm-2-8s2-runway (FSX: -120.4811)"),
                new(@"(nPoint\[3,LAT\]\s*=\s*)47\.51479;", "${1}47.514683; // RodMachadoLessons patch comm-2-8s2-runway (FSX: 47.51479)"),
                new(@"(nPoint\[3,LON\]\s*=\s*)-120\.4884;", "${1}-120.488316; // RodMachadoLessons patch comm-2-8s2-runway (FSX: -120.4884)"),
            ]),
        new(
            Id: "comm-2-g58-climb-speed",
            File: "comm/lesson 2.abl",
            Description: "Commercial lesson 2, after the short-field takeoff: \"climb at 105 knots\", at full power and then at 25 inches "
                       + "and 2500 RPM (checked 95-115 from the obstacle to 3,100 ft; 40 s out of tolerance end the lesson). The MSFS 2024 "
                       + "Baron G58 climbs about twice as well as the FSX Baron: at full power and 18-19 degrees of pitch it holds 115-124 "
                       + "knots and 3000 fpm, at 25 inches and 10-12 degrees 129-134 knots and still accelerating (log 26/11 23:50). 105 "
                       + "knots would take some 20 degrees of pitch: the lesson ended (23:52, \"since you seem to be distracted\"). Climb "
                       + "speed 125 instead (115-135), about 13-15 degrees at 25 inches.",
            Source: "Commercial 2 log 26/11/2026 23:48 (tester: impossible to climb at 105 knots, we are much faster)",
            Edits:
            [
                new(@"(case CaseClimb1_2:[\s\S]*?nSpeedTarget\s*=\s*)105;", "${1}125; // RodMachadoLessons patch comm-2-g58-climb-speed (FSX: 105)"),
            ]),
        new(
            Id: "comm-2-turn-done-at-heading",
            File: "comm/lesson 2.abl",
            Description: "Commercial lesson 2, the four turns of the pattern (crosswind 340, downwind 250, base 160, final): the "
                       + "lesson moves on only when the new heading (+-10) and the 20 degree bank (+-10) are checked at the same "
                       + "moment, and the checks start only when Rod has given the turn. A pilot who rolls out on the heading before "
                       + "that (the G58 climbs twice as fast as the FSX Baron, so Rod's calls come late: crosswind at 2,500 ft, the "
                       + "level-off and downwind turn at 3,500) is never banked on the heading again, and the lesson waits forever. "
                       + "The turn is done when the heading is reached; the bank is still checked during the turn.",
            Source: "Commercial 2 log 26/11/2026 23:48 (tester: told late to turn left; the lesson would hang on an early roll-out)",
            Edits:
            [
                new(@"(case CaseTurn1_1:[\s\S]*?)if \(not \(bWarnHeading and bWarnRoll\)\) and \(bHeadingCheck and bRollCheck\) then",
                    "${1}if (bHeadingCheck) and (not bWarnHeading) then // RodMachadoLessons patch comm-2-turn-done-at-heading"),
                new(@"(case CaseTurn2_1:[\s\S]*?)if \(not \(bWarnHeading and bWarnRoll\)\) and \(bHeadingCheck and bRollCheck\) then",
                    "${1}if (bHeadingCheck) and (not bWarnHeading) then // RodMachadoLessons patch comm-2-turn-done-at-heading"),
                new(@"(case CaseTurn3_1:[\s\S]*?)if \(not \(bWarnHeading and bWarnRoll\)\) and \(bHeadingCheck and bRollCheck\) then",
                    "${1}if (bHeadingCheck) and (not bWarnHeading) then // RodMachadoLessons patch comm-2-turn-done-at-heading"),
                new(@"(case CaseTurn4_1:[\s\S]*?)if \(not \(bWarnHeading and bWarnRoll\)\) and \(bHeadingCheck and bRollCheck\) then",
                    "${1}if (bHeadingCheck) and (not bWarnHeading) then // RodMachadoLessons patch comm-2-turn-done-at-heading"),
            ]),
        new(
            Id: "comm-3-runway-check-near-the-airport",
            File: "comm/lesson 3.abl",
            Description: "Commercial lesson 3, as comm-2-runway-check-on-final: the touchdown is a crash (stdhousekeeping.abl, bWOW with "
                       + "no runway check) until CaseLanding turns the runway check on, and CaseLanding comes after Rod's talk: C3-27..37 "
                       + "(about 70 s, from CaseDesc1_3) and C3-39..43 (CaseDesc1_4). The Baron G58 glides down much faster than the FSX "
                       + "Baron (1,200-2,800 fpm, 27/11): the first flight touched down during C3-39..43, the second during C3-27..37, "
                       + "both 'Since you've crashed'. The check only acts on the ground: it is turned on once the aircraft is within 2 nm "
                       + "of Paine Field (CaseDesc1).",
            Source: "Commercial 3 logs 27/11/2026 00:57 and 01:10",
            Edits:
            [
                new(@"(case CaseDesc1:[\s\S]*?fnSQ_NormalMsg\(s23a,0\);)",
                    "${1}\n\t\t\tif not bRunwayCheck then fnTolerance(TF_RUNWAY,ON,0); endif; // RodMachadoLessons patch comm-3-runway-check-near-the-airport"),
            ]),
        new(
            Id: "atp-2-no-speed-check-while-rod-flies",
            File: "atp/lesson 2.abl",
            Description: "ATP lesson 2, \"Rod is flying: sit back and listen\" at FL280: CaseTalk1 checks 300 knots +-15 while Rod talks "
                       + "for about 2.5 minutes (a2-1..a2-5), but gives the throttle back to the pilot (fnThrottle_Manual), with the "
                       + "autothrottle off as in the FSX flight. The MSFS flight starts at 285 knots and the 737 MAX 8 accelerates slowly "
                       + "at FL280 (N1 82%: 277 to 289 knots in 40 s): twice the lesson ended during a2-2 (28/11 00:10 and 00:21, \"Since "
                       + "you seem to be distracted\"). The autothrottle cannot be commanded on this 737 (the A/T arm switch is not "
                       + "readable, 28/11 00:20). While Rod talks the speed is not checked; it is from Case1stSeg, when the pilot has the "
                       + "airplane, with 25 knots below (275-315) to get back to 300.",
            Source: "ATP 2 logs 28/11/2026 00:05 and 00:20",
            Edits:
            [
                new(@"(case CaseTalk1:[\s\S]*?nSpeedToleranceMin\s*=\s*)-15;", "${1}-25; // RodMachadoLessons patch atp-2-no-speed-check-while-rod-flies (FSX: -15)"),
                new(@"(case CaseTalk1:[\s\S]*?bSpeedCheck\s*=\s*)TRUE;", "${1}FALSE; // RodMachadoLessons patch atp-2-no-speed-check-while-rod-flies (FSX: TRUE)"),
                new(@"(case Case1stSeg:[\s\S]*?if \(bDoOnce\) then)", "${1} bSpeedCheck = TRUE; // RodMachadoLessons patch atp-2-no-speed-check-while-rod-flies"),
            ]),
        new(
            Id: "atp-2-slow-to-250-window",
            File: "atp/lesson 2.abl",
            Description: "ATP lesson 2, \"Slow to and maintain 250 knots\" at FL280 (Case1stSeg, from 103 DME): 250 knots +-15 for the radio "
                       + "settings that follow (Case1stSeg_1..4). The MSFS 2024 737 MAX 8 changes speed slowly up there: from 300 knots at "
                       + "56% N1 it went past 250 and down to 236 in two minutes, and 65-75% N1 did not bring it back while correcting "
                       + "the altitude (223-236 knots, 28/11 00:36, timeout). The window is now 225-270 knots (-25 / +20).",
            Source: "ATP 2 log 28/11/2026 00:26",
            Edits:
            [
                new(@"(nSpeedTarget\s*=\s*250;\s*nSpeedToleranceMax\s*=\s*)15;(\s*nSpeedToleranceMin\s*=\s*)-15;(\s*fnSQ_NormalMsg\(s6,0\);)",
                    "${1}20;${2}-25;${3} // RodMachadoLessons patch atp-2-slow-to-250-window (FSX: +-15)"),
            ]),
        new(
            Id: "atp-2-paine-course-window",
            File: "atp/lesson 2.abl",
            Description: "ATP lesson 2, \"track the 255 inbound course\" to Paine from 60 DME: the course is checked +-3 degrees (3 nm at "
                       + "60 DME). In MSFS the Paine VOR comes in only at about 40 DME (until then the course comes from its FSX position, "
                       + "see ShortRangeVors), so the pilot corrects by Rod's \"too far left / right\" with no needle: on 28/11 the "
                       + "airplane was 9 degrees off when PAE came in and the 40 s to get back within 3 ran out. Checked +-10.",
            Source: "ATP 2 log 28/11/2026 00:56",
            Edits:
            [
                new(@"(nLocalizerTolerance\s*=\s*)3;", "${1}10; // RodMachadoLessons patch atp-2-paine-course-window (FSX: 3)"),
            ]),
        new(
            Id: "atp-2-runway-check-at-50-feet",
            File: "atp/lesson 2.abl",
            Description: "ATP lesson 2, as comm-2-runway-check-on-final: the touchdown is a crash (stdhousekeeping.abl, bWOW with no runway check) until the landing state turns the runway check on, and that state comes after Rod's queued talk. The check only acts on the ground, so it is turned on before the talk. CaseLanding queues a1-82 and a1-83 at 50 ft AGL before CaseLanding_1: the 737 touches down first.",
            Source: "Commercial 2 log 27/11/2026 00:37 (landing ended as a crash), same pattern",
            Edits:
            [
                new(@"(case CaseLanding:\s*Writeln \(""CaseLanding""\);)",
                    "${1}\n\t\t\tif not bRunwayCheck then fnTolerance(TF_RUNWAY,ON,0); endif; // RodMachadoLessons patch atp-2-runway-check-at-50-feet"),
            ]),
        new(
            Id: "atp-3-no-speed-check-while-rod-flies",
            File: "atp/lesson 3.abl",
            Description: "ATP lesson 3, as atp-2-no-speed-check-while-rod-flies: CaseTalk1 checks 300 knots +-15 from the first second, "
                       + "while Rod talks (a3-1..a3-8 and 15 s of pauses, about 2 minutes) with the throttle at 51% from the FSX flight and "
                       + "the autothrottle off. In the lesson bench the speed left the window after about 40 s and the lesson ended before "
                       + "the pilot had the airplane. While Rod talks the speed is not checked; it is from Case1stSeg (\"you have control\"), "
                       + "with 25 knots below (275-315) to get back to 300. While Rod talks he holds the thrust levers at 0.75 (about 300 "
                       + "knots, fnThrottle_Hold as in ATP 2): in MSFS the levers otherwise follow the pilot's throttle and the 737 MAX "
                       + "reached 336 knots before the hand-over (log 1/12 22:57, levers at 83%).",
            Source: "Lesson bench 30/11/2026 (problem 3); same fix as ATP 2 (logs 28/11/2026), decided 1/12; thrust hold after the logs of 1/12",
            Edits:
            [
                new(@"(case CaseTalk1:[\s\S]*?nSpeedToleranceMin\s*=\s*)-15;", "${1}-25; // RodMachadoLessons patch atp-3-no-speed-check-while-rod-flies (FSX: -15)"),
                new(@"(case CaseTalk1:[\s\S]*?)fnTolerance\(TF_SPEED,ON,0\);", "${1}fnTolerance(TF_SPEED,OFF,0); // RodMachadoLessons patch atp-3-no-speed-check-while-rod-flies (FSX: ON)"),
                new(@"(case Case1stSeg:[\s\S]*?fnThrottle_Manual;)", "${1}\n\t\t\tfnTolerance(TF_SPEED,ON,0); // RodMachadoLessons patch atp-3-no-speed-check-while-rod-flies"),
                // Rod holds the thrust while he talks (as ATP 2 does with fnThrottle_Hold(0.6)); Case1stSeg already gives it back
                // (fnThrottle_Manual). 0.75 = about 73-74% N1, the 737 MAX's 300 knots at FL180 (logs 1/12: 0.70 / N1 69.7 slowly
                // down to 282, 0.83 / N1 80 up to 336). The autothrottle was tried first (1/12 23:12): the A/T arm switch did not
                // follow and the speed went down.
                new(@"(case CaseTalk1:[\s\S]*?fnTolerance\(TF_ALTITUDE,ON,0\);)",
                    "${1}\n\t\t\tfnThrottle_Hold(0.75); // RodMachadoLessons patch atp-3-no-speed-check-while-rod-flies: Rod holds about 300 knots"),
            ]),
        new(
            Id: "atp-3-runway-check-in-sight",
            File: "atp/lesson 3.abl",
            Description: "ATP lesson 3, as comm-2-runway-check-on-final: the touchdown is a crash (stdhousekeeping.abl, bWOW with no runway check) until the landing state turns the runway check on, and that state comes after Rod's queued talk. The check only acts on the ground, so it is turned on before the talk. CaseDesc1_2 queues a3-37 (runway in sight, 375 ft AGL) before CaseLanding.",
            Source: "Commercial 2 log 27/11/2026 00:37 (landing ended as a crash), same pattern",
            Edits:
            [
                new(@"(case CaseDesc1_2:[\s\S]*?fnSQ_NormalMsg\(s37,0\);)",
                    "${1}\n\t\t\tif not bRunwayCheck then fnTolerance(TF_RUNWAY,ON,0); endif; // RodMachadoLessons patch atp-3-runway-check-in-sight"),
            ]),
        new(
            Id: "comm-2-runway-check-on-final",
            File: "comm/lesson 2.abl",
            Description: "Commercial lesson 2, touchdown taken for a crash. stdhousekeeping.abl ends the lesson (\"Since you've crashed\") "
                       + "when the wheels touch with no runway check, and the script turns the check on only in CaseLanding_3. CaseFinal1_1 "
                       + "goes there 0.125 nm from the threshold with fnSQ_ChangeState + Synchronize, i.e. after Rod's final talk "
                       + "(C2-45, C2-46: 16 s). The G58 at 100-110 knots on a short final touched down before (27/11 00:40, landing "
                       + "on the runway at 95 kt, 'crash'). The runway check only acts on the ground (stdChkTolerances.abl: bRunwayCheck "
                       + "and bWow, off the runway polygon): it is turned on from the start of the final.",
            Source: "Commercial 2 log 27/11/2026 00:37 (test jump, landing ended as a crash)",
            Edits:
            [
                new(@"(case CaseFinal1_1:[\s\S]*?if \(bSpeedCheck\) then if \(fnAtRunway\) then fnTolerance\(TF_SPEED,OFF,0\); endif; endif;)",
                    "${1}\n\t\t\tif not bRunwayCheck then fnTolerance(TF_RUNWAY,ON,0); endif; // RodMachadoLessons patch comm-2-runway-check-on-final"),
            ]),
        new(
            Id: "comm-2-g58-base-and-final-speed",
            File: "comm/lesson 2.abl",
            Description: "Commercial lesson 2, base and final at idle with full flaps. Base: \"maintain 110 knots\" kept the speed target "
                       + "of the downwind (110 in FSX, 130 with comm-2-g58-downwind-speed): at idle Rod asked for 130 (26/11 00:11, "
                       + "\"increase speed to 130\"); the base sets 110 again. Final: 97 knots checked +-3 (94-100). At idle with full "
                       + "flaps and the gear down the MSFS 2024 Baron G58 flies 103 knots at 0 degrees of pitch and 1,300 fpm down "
                       + "(log 27/11 00:11): 97 takes some 3-4 degrees nose up with no power, the pilot added power and stayed at 103-117 "
                       + "for over 40 s and the lesson ended (00:14). With the base at 110 +-10 the G58 still could not hold it (27/11 "
                       + "00:49: 125-143 knots descending from 3,500 ft on a wider pattern, CaseTimeOut during Rod's base talk). Base 120 "
                       + "(110-130), final 105 checked +-7 (98-112), in the turn to final too (FSX +-5).",
            Source: "Commercial 2 logs 27/11/2026 00:04 and 00:47 (tester: 97 and then 110 knots too slow for the MSFS 2024 Baron)",
            Edits:
            [
                new(@"(case CaseTurn3_2:[\s\S]*?nFlapsTarget\s*=\s*2;)", "${1} nSpeedTarget = 120; // RodMachadoLessons patch comm-2-g58-base-and-final-speed (base at idle, FSX 110)"),
                new(@"(case CaseTurn4:[\s\S]*?nSpeedTarget\s*=\s*)97;(\s*nSpeedToleranceMax\s*=\s*)5;(\s*nSpeedToleranceMin\s*=\s*)-5;",
                    "${1}105;${2}7;${3}-7; // RodMachadoLessons patch comm-2-g58-base-and-final-speed (FSX: 97 +-5)"),
                new(@"(case CaseFinal1:[\s\S]*?nSpeedToleranceMax\s*=\s*)3;(\s*nSpeedToleranceMin\s*=\s*)-3;",
                    "${1}7;${2}-7; // RodMachadoLessons patch comm-2-g58-base-and-final-speed (FSX: +-3)"),
            ]),
        new(
            Id: "comm-2-g58-downwind-speed",
            File: "comm/lesson 2.abl",
            Description: "Commercial lesson 2, downwind: 15 inches with the gear down, then \"let the airplane slow down to 110 knots, add "
                       + "throttle to maintain 110\" (checked +-10 from 10 s after Rod's words, until the turn to final; 40 s out of "
                       + "tolerance end the lesson). The FSX Baron 58 went below 110 at 15 inches; the MSFS 2024 Baron G58 holds 135-138 "
                       + "knots there and about 120 with approach flaps (Commercial 1 log 26/11), so the student would have to pull the "
                       + "power instead of adding it. Hold 130 instead (120-140): 15 inches give it with the gear down, and after the "
                       + "approach flaps the student adds power as Rod says.",
            Source: "Commercial 1 log 26/11/2026 00:39 (G58 at 15 inches, gear down: 135-138 kt level; with flaps 1: 120)",
            Edits:
            [
                new(@"(case CaseAbeam1:[\s\S]*?nSpeedTarget\s*=\s*)110;", "${1}130; // RodMachadoLessons patch comm-2-g58-downwind-speed (FSX: 110)"),
            ]),
        new(
            Id: "comm-1-descent-by-distance",
            File: "comm/lesson 1.abl",
            Description: "Commercial lesson 1, back to Bremerton: after the direct course on the GPS (Ctrl+[) Rod starts the high-speed "
                       + "descent to 1,400 ft after 150 s of straight flight, wherever the airplane is (the script says so: \"we really "
                       + "don't know where the runway is in relation to the user\"). The rest is timed as well: 72 s of descent at 205 "
                       + "knots, then 150 s slowing down at 1,400 ft before \"line up with runway 19\", which wants about 3 nm to go: the "
                       + "descent has to start some 15 nm out. From 5 nm (test 26/11 00:40) the airplane levelled at 1,400 ft over the field "
                       + "and lowered the flaps 7 nm past it. Rod now also waits until the airplane is within 15 nm of the runway (the "
                       + "script's own runway point, moved to the MSFS runway); closer than that he asks at once, as before.",
            Source: "Commercial 1 log 26/11/2026 00:39 (tester: told to descend too close to the runway, flaps far from the airport)",
            Edits:
            [
                // 15 nm: (dlat * 60)^2 + (dlon * 60 * cos 47.5)^2 <= 225 (nautical miles squared)
                new(@"(case CaseFinal1_4:[\s\S]*?if \(bDoOnce\) and \(nTimer >= 150\))( then)",
                    "$1 and ((((posHere.Latitude - nPoint[0,LAT]) * 60) * ((posHere.Latitude - nPoint[0,LAT]) * 60) + "
                    + "((posHere.Longitude - nPoint[0,LON]) * 40.54) * ((posHere.Longitude - nPoint[0,LON]) * 40.54)) <= 225)$2 "
                    + "// RodMachadoLessons patch comm-1-descent-by-distance (FSX: after 150 s, anywhere)"),
            ]),
        new(
            Id: "atp-1-climb-speed-without-pitch",
            File: "atp/lesson 1.abl",
            Description: "ATP lesson 1, climb: CaseClimb1_2 asks for 90% N1 and 15 degrees nose up (checked +-5), then CaseClimb1_3 asks for 200 knots "
                       + "\"by adjusting your pitch\" while the pitch check stays on. The FSX 737-800 accelerated to 200 knots at 15 degrees; "
                       + "the MSFS 737 MAX 8 at 90% N1 (the CLB limit, 89-90% with the lever fully forward) settles at 135-160 knots at that "
                       + "pitch (log 22/11), so the student cannot satisfy both checks and Rod scolds him until the lesson ends. Stop checking the "
                       + "pitch while the speed is asked (CaseClimb1_4 checks the pitch again at 3,000 ft); the lesson texts say what to do.",
            Source: "ATP 1 log 22/11/2026 (IAS 135-165 kt at pitch 15-17, N1 89%)",
            Edits:
            [
                new(@"(fnTolerance\(TF_SPEED,OFF,0\);\s*nSpeedTarget\s*=\s*200;)",
                    "fnTolerance(TF_PITCH,OFF,0); // RodMachadoLessons patch atp-1-climb-speed-without-pitch\n\t\t\t\t$1"),
            ]),
        new(
            Id: "atp-1-intercept-heading",
            File: "atp/lesson 1.abl",
            Description: "ATP lesson 1, Rod takes the airplane after the turn to 090 (CaseFinal1) and turns to heading 190 to intercept "
                       + "the 161 course to Seattle: some 30 degrees. The 737 MAX arms VOR/LOC at the end of the turn and closes on the "
                       + "course slowly from there (02/12, 52 DME, 3-4 degrees east of the course). Heading 210: some 50 degrees, as "
                       + "the tester asked (20 degrees more), so the airplane is on the course well before 40 DME.",
            Source: "test flight 02/12/2026 23:23 (after the full ATP 1 of 22:18)",
            Edits:
            [
                new(@"(nVORSelect\s*=\s*1;\s*AP\.Altitude\s*=\s*8000;\s*AP\.Airspeed\s*=\s*250;\s*AP\.Heading\s*=\s*)190;",
                    "${1}210; // RodMachadoLessons patch atp-1-intercept-heading (FSX 190)"),
            ]),
        new(
            Id: "atp-1-descent-speed",
            File: "atp/lesson 1.abl",
            Description: "ATP lesson 1, descent from 8,000 to 5,000 ft (CaseDesc1, 36 DME): 1,500 fpm at 200 knots, checked 190-230. 200 knots "
                       + "is at the bottom of the clean speeds of the 737 MAX 8 (flaps-up manoeuvring speed about 210 at the lesson weight) and "
                       + "at idle the MAX does not slow from 250 to 200 at 1,500 fpm without the speed brake (01/12 log: Rod scolded the "
                       + "speed with the speed brake out). 220 knots, checked 210-250; at 5,000 ft the 180 knots with flaps 5 stay.",
            Source: "ATP 1 log 02/12/2026 01:07 (descent at 1,500 fpm: 232-246 knots at idle, speed brake needed for 200)",
            Edits:
            [
                new(@"(nAltitudeTarget\s*=\s*5000;\s*nSpeedTarget\s*=\s*)200;",
                    "${1}220; // RodMachadoLessons patch atp-1-descent-speed (FSX 200)"),
            ]),
        new(
            Id: "atp-1-gear-up-speed",
            File: "atp/lesson 1.abl",
            Description: "ATP lesson 1, initial climb: CaseClimb1 asks for the gear only when the airspeed is 162 knots or more while the nose "
                       + "is 15-25 degrees up (20 +-5) and every check is in tolerance. The FSX 737-800 accelerated through 162 at that pitch; "
                       + "the MSFS 737 MAX 8 with flaps 5 at 89-95% N1 settles at about 135-150 knots at 15-20 degrees (log 01/12: 153 knots "
                       + "at most, after a lift-off at 126), so Rod kept asking for 20 degrees and never moved on. Gear up from 140 knots.",
            Source: "ATP 1 log 01/12/2026 23:28 (CaseClimb1 for 2.5 minutes, IAS 115-153 at pitch 6-27)",
            Edits:
            [
                new(@"(if \(nIASNow >= )162(\) and \(bPitchCheck\) and \(bWithinTolerance\) then)",
                    "${1}140${2} // RodMachadoLessons patch atp-1-gear-up-speed (FSX 162)"),
            ]),
        new(
            Id: "priv-5-kpae-tower",
            File: "priv/lesson 5.abl",
            Description: "Private lesson 5 (ATC) waits for the KPAE tower frequency 120.200, which no longer matches the scenery "
                       + "(132.950 in FSX), so the lesson never completes. Accept both frequencies.",
            Source: "https://forum.flyawaysimulation.com/forum/topic/22500/private-pilot-lesson-woes/",
            Edits:
            [
                new(@"(KPAETower\s*=\s*120\.200\s*;)", "$1\n\tKPAETowerAlt    = 132.950;   // RodMachadoLessons patch priv-5-kpae-tower"),
                new(@"if \(Diff \(Comm1\.Frequency,KPAETower\) < 0\.001\) then",
                    "if ((Diff (Comm1.Frequency,KPAETower) < 0.001) or (Diff (Comm1.Frequency,KPAETowerAlt) < 0.001)) then"),
            ]),
        new(
            Id: "instr-3-station-timeout",
            File: "instr/Lesson 3.abl",
            Description: "Instrument lesson 3 (holding): after the inbound turn the student has only 60 s to cross the VOR "
                       + "(the timer starts when Rod finishes talking), so the lesson often ends as \"distracted\" after the "
                       + "first practice turn. Allow 180 s.",
            Source: "Known FSX issue (holding lesson ends after the first turn); timer analysis of CaseTurn3",
            Edits:
            [
                new(@"if \(nTimer > 60\) then nState = CaseTimeOut; endif;",
                    "if (nTimer > 180) then nState = CaseTimeOut; endif; // RodMachadoLessons patch instr-3-station-timeout"),
            ]),
        new(
            Id: "instr-3-final-rollout",
            File: "instr/Lesson 3.abl",
            Description: "Instrument lesson 3, last turn (\"turn right to 180\"): the roll check keeps asking for 20 degrees of "
                       + "right bank until the lesson ends, while CaseTurn3_2 ends the lesson only with heading 170-190 and less "
                       + "than 10 degrees of bank. With the Italian voices (I3-31 lasts 30 s) the student reaches 180 while Rod "
                       + "is still talking, is told to keep banking 20 degrees and goes round the compass until the timeout. "
                       + "Stop the bank check when the final talk starts and in CaseTurn3_2 (the heading check still guides).",
            Source: "Instrument 3 test 19/11/2026 (hdg 180 reached during I3-31, \"Increase bank to 20 degrees right bank\", CaseTimeOut)",
            Edits:
            [
                new(@"fnSQ_Play\(""I3-29""\);",
                    "bRollCheck = FALSE; // RodMachadoLessons patch instr-3-final-rollout\n\t\t\t\tfnSQ_Play(\"I3-29\");"),
                new(@"Writeln\(""CaseTurn3_2""\);",
                    "Writeln(\"CaseTurn3_2\");\n\t\t\tbRollCheck = FALSE; // RodMachadoLessons patch instr-3-final-rollout"),
            ]),
        new(
            Id: "instr-2-middle-marker",
            File: "instr/Lesson 2.abl",
            Description: "Instrument lesson 2 (ILS 13R KBFI): after the outer marker CaseFinal2 waits for a second marker "
                       + "(\"there's the middle marker\") before the landing part, but the ILS has no middle marker (not in the "
                       + "FSX navdata either, and the real 14R ILS/DME has none): the lesson stayed there after the landing, "
                       + "with speed and flaps warnings. Also accept DME 3.0, where the next step (CaseFinal2_1) starts "
                       + "(a DME reading of 0, i.e. no DME signal, does not count).",
            Source: "Instrument 2 test 17/11/2026 (Marker = 0 down to the landing); FSX navdata: only OM BF on this ILS",
            Edits:
            [
                new(@"if \(cpOffice\.Marker <> 0\) then",
                    "if ((cpOffice.Marker <> 0) or ((VHFNAV1.DMEDistance > 0.1) and (VHFNAV1.DMEDistance < 3.0))) then // RodMachadoLessons patch instr-2-middle-marker"),
            ]),
        new(
            Id: "instr-2-threshold-callout",
            File: "instr/Lesson 2.abl",
            Description: "Instrument lesson 2: CaseFinal2_2 queues \"as you cross the threshold, reduce power to idle\" "
                       + "(COMMON11/COMMON12) on every script frame between 500 and 300 ft AGL, so Rod repeats it once per "
                       + "second of that descent (3 times in the 18/11 test, ~20 on a normal glide path). Say it once.",
            Source: "Instrument 2 test 18/11/2026 (COMMON11/12 queued three times); the FS2002 version played it once",
            Edits:
            [
                new(@"(static\s+number\s+bDoOnce;)",
                    "$1\n\tstatic\tnumber\tbThresholdCallout; // RodMachadoLessons patch instr-2-threshold-callout"),
                new(@"if \(nAltAGL <= 500\) then(\s*\n\s*)fnSQ_NormalMsg\(sCommon1,0\);",
                    "if (nAltAGL <= 500) and (not bThresholdCallout) then$1bThresholdCallout = TRUE; // RodMachadoLessons patch instr-2-threshold-callout$1fnSQ_NormalMsg(sCommon1,0);"),
            ]),
        new(
            Id: "instr-checkride-fail-in-section-1",
            File: "instr/Rating Checkride.abl",
            Description: "Instrument checkride, end of section 1 (VOR approach to KSEA and missed approach, CaseApp4): with a failed element "
                       + "the script queues the debriefing and CaseFail, then, unconditionally, CaseApp5. CaseApp5 only moves on when "
                       + "nothing failed, so the checkride stopped there for good: no CaseFail, no end. The later sections guard the move "
                       + "on with \"if (not bFailedElement) or (kDebug) or (bCheat)\": the same guard here, so a failure ends the checkride "
                       + "as in the other sections.",
            Source: "Lesson bench 30/11/2026 (problem 6)",
            Edits:
            [
                new(@"(case CaseApp4:[\s\S]*?)fnSQ_ChangeState\(CaseApp5\);(\s*)fnSQ_Synchronize;",
                    "${1}if (not bFailedElement) or (kDebug) or (bCheat) then // RodMachadoLessons patch instr-checkride-fail-in-section-1$2\tfnSQ_ChangeState(CaseApp5);$2\tfnSQ_Synchronize;$2endif;"),
            ]),
        new(
            Id: "priv-2-retry-at-5000",
            File: "priv/lesson 2.abl",
            Description: "Private lesson 2 (steep turns), \"press Ctrl+; to fly again\": after the second turn CaseTurn2_4 sets the autopilot to "
                       + "3,000 ft, a leftover of FS2002 where the lesson flew at 3,000 (FS2004 and FSX fly it at 5,000: apInitAlt, the "
                       + "text \"Maintain 5,000 feet\", the 5,000 ft altitude check of the turn). The retry (CasePostFlight_2) waits for "
                       + "4,900-5,100 ft, so with the autopilot holding 3,000 it never started. The autopilot goes back to apInitAlt, as "
                       + "after the first turn (CaseTurn1_4).",
            Source: "Lesson bench 30/11/2026 (problem 2); FS2002 lesson 2: APInitAlt = 3000",
            Edits:
            [
                new(@"(case CaseTurn2_4:[\s\S]*?AP\.Altitude\s*=\s*)3000;", "${1}apInitAlt; // RodMachadoLessons patch priv-2-retry-at-5000 (FSX: 3000)"),
            ]),
        new(
            Id: "priv-2-altitude-score-at-5000",
            File: "priv/lesson 2.abl",
            Description: "Private lesson 2 (steep turns), score of the second turn (CaseTurn2_4): Rod says \"you stayed within 50 / "
                       + "100 / 200 / 300 feet of your assigned altitude\" (P2-23..20) comparing the lowest and highest altitude of the "
                       + "turn with 3,000 ft, a leftover of FS2002 where the lesson flew at 3,000. FS2004 and FSX fly it at 5,000 "
                       + "(apInitAlt, \"Maintain 5,000 feet\"), so the praise never came. The windows are centred on apInitAlt; the "
                       + "clips name no altitude.",
            Source: "test flight 7/12/2026 (\"Sì, a 5.000\"); clips P2-20..23 heard in the transcription of the English clips",
            Edits:
            [
                new(@"\(nMinAlt > 2950\) and \(nMaxAlt < 3050\)", "(nMinAlt > apInitAlt - 50) and (nMaxAlt < apInitAlt + 50) /* RodMachadoLessons patch priv-2-altitude-score-at-5000 (FSX: 2950-3050) */"),
                new(@"\(nMinAlt > 2900\) and \(nMaxAlt < 3100\)", "(nMinAlt > apInitAlt - 100) and (nMaxAlt < apInitAlt + 100) /* RodMachadoLessons patch priv-2-altitude-score-at-5000 (FSX: 2900-3100) */"),
                new(@"\(nMinAlt > 2800\) and \(nMaxAlt < 3200\)", "(nMinAlt > apInitAlt - 200) and (nMaxAlt < apInitAlt + 200) /* RodMachadoLessons patch priv-2-altitude-score-at-5000 (FSX: 2800-3200) */"),
                new(@"\(nMinAlt > 2700\) and \(nMaxAlt < 3300\)", "(nMinAlt > apInitAlt - 300) and (nMaxAlt < apInitAlt + 300) /* RodMachadoLessons patch priv-2-altitude-score-at-5000 (FSX: 2700-3300) */"),
            ]),
        new(
            Id: "instr-1-outbound-either-side",
            File: "instr/Lesson 1.abl",
            Description: "Instrument lesson 1, CaseTOD1_1 (outbound on the 340 radial after the VOR): the script waits for "
                       + "abs(nLocalizer + 180) <= 2. The course deviation reads -180..+180, so on one side of the course it is "
                       + "-178..-180 and on the other +178..+180: on that side the step never passes and the lesson times out after "
                       + "200 s (lesson bench 30/11). The library's FROM check (stdChkTolerances) uses 180 - abs(): same here, both "
                       + "sides accepted.",
            Source: "Lesson bench 30/11/2026 (Instrument_Lesson01 ended or not depending on the side of the radial)",
            Edits:
            [
                new(@"abs\(nLocalizer \+ 180\) <= 2", "abs(abs(nLocalizer) - 180) <= 2 /* RodMachadoLessons patch instr-1-outbound-either-side */"),
            ]),
        new(
            Id: "instr-1-rod-flies-the-radial",
            File: "instr/Lesson 1.abl",
            Description: "Instrument lesson 1 (VOR-B Paine): while Rod briefs the approach the autopilot holds heading 090, "
                       + "meant to follow the inbound 270 radial (course 090 with the VOR declination, 20 E: 110 true). Heading "
                       + "090 in FSX's magnetic frame is 107.5 true: the airplane drifted left, the needle went full scale at "
                       + "DME 2.3 and the VOR was passed 0.7 nm abeam (the same happened in FSX, about 0.4 nm off). Rod flies "
                       + "the radial with the NAV mode instead (OBS 090 from the flight), off when he hands over.",
            Source: "Instrument 1 test 20/11/2026 (radial error 0.1 -> 10 degrees from DME 9.0 to 2.3, true heading 107)",
            Edits:
            [
                new(@"AP\.AltitudeHold(\s*)= TRUE;",
                    "AP.AltitudeHold$1= TRUE;\n\t\t\tAP.NavHold = TRUE; // RodMachadoLessons patch instr-1-rod-flies-the-radial"),
                new(@"fnThrottle_Manual;(\s*)// Give the student control at this point",
                    "fnThrottle_Manual;$1// Give the student control at this point\n\t\t\tAP.NavHold = FALSE; // RodMachadoLessons patch instr-1-rod-flies-the-radial"),
            ]),
        new(
            Id: "priv-3-rod-flies-the-radial",
            File: "priv/Lesson 3.abl",
            Description: "Private lesson 3 (VOR navigation): while Rod talks (about 4 minutes, from 8 nm to 1 nm from Paine VOR) "
                       + "the autopilot holds heading 360, which is meant to follow the inbound 360 radial. The magnetic "
                       + "variation of MSFS (2024 model, about 15 E here) is smaller than FSX's (17.4 E) while the VOR keeps "
                       + "its declination (about 20 E), so heading 360 crosses the radial: the needle was full scale and the "
                       + "airplane 0.7 nm left when Rod handed over. The app now keeps FSX's magnetic frame (FsxMagneticVariation), "
                       + "but even in FSX heading 360 (17.4 true) missed the VOR bearing (20.1 true) and the airplane was about "
                       + "0.3 nm off with the needle full scale. Rod flies the radial with the NAV mode instead; the autopilot "
                       + "goes back to the script's modes when he hands over.",
            Source: "Private 3 test 19/11/2026 (radial error 0.2 -> 56 degrees, DME 8.1 -> 0.9, true heading 15); FSX flight: heading 17.36 true with bug 360",
            Edits:
            [
                new(@"fnThrottle_HoldRPM\(2400\);",
                    "fnThrottle_HoldRPM(2400);\n\t\tAP.NavHold = TRUE; // RodMachadoLessons patch priv-3-rod-flies-the-radial"),
                new(@"AP\.Master = FALSE;  // turn off autopilot",
                    "AP.Master = FALSE;  // turn off autopilot\n\t\t\tAP.NavHold = FALSE; // RodMachadoLessons patch priv-3-rod-flies-the-radial"),
            ]),
        new(
            Id: "priv-5-takeoff-heading",
            File: "priv/lesson 5.abl",
            Description: "Private lesson 5: when Rod takes over after takeoff (100 ft) the autopilot is set to heading 150, "
                       + "the FSX departure from runway 15/16, then 060 at 500 ft and 335 at 600 ft. In MSFS ATC often gives "
                       + "runway 34: at 100 ft the autopilot started a 180-degree turn, slow and nose-up, and the aircraft stalled "
                       + "again and again. Hold the takeoff heading instead of 150, and skip the 060 leg after a northbound takeoff.",
            Source: "Private 5 test 18/11/2026 (takeoff from runway 34, stalls until 2000 ft)",
            Edits:
            [
                new(@"(static\s+number\s+bDoOnce;)",
                    "$1\n\tstatic\tnumber\tnRwyHeading; // RodMachadoLessons patch priv-5-takeoff-heading"),
                new(@"AP\.HeadingHold = TRUE;(\s*\n\s*)AP\.Heading = 150;",
                    "AP.HeadingHold = TRUE;$1nRwyHeading = nYaw; // RodMachadoLessons patch priv-5-takeoff-heading$1AP.Heading = nRwyHeading;"),
                new(@"if \(nAltitude < 500\) then(\s*\n\s*)AP\.Heading = 150;(\s*\n\s*)else(\s*\n\s*)AP\.Heading = 060;",
                    "if (nAltitude < 500) then$1AP.Heading = nRwyHeading; // RodMachadoLessons patch priv-5-takeoff-heading$2else$3"
                    + "if (Diff(nRwyHeading,150) < 90) then AP.Heading = 060; else AP.Heading = 335; endif;"),
            ]),
        new(
            Id: "student-6a-throttle-1850",
            File: "student/Lesson 6a.abl",
            Description: "Student 6a/6b: when the glide slope is reached Rod \"throttles back to 1,850 rpm\" with fnThrottle_HoldRPM(1850), "
                       + "but the next state releases the throttle (fnThrottle_Manual) two seconds later. The RPM hold moves the "
                       + "throttle a step per script frame; at the instructor's one frame per second it went only from 0.66 to 0.57 "
                       + "and the student started the approach at 2100-2250 rpm and 100-108 kt instead of 75 (test 19/11). "
                       + "Set the throttle lever directly to the MSFS C172 position for about 1,850 rpm on the glide slope (0.50).",
            Source: "Student 6b test 19/11/2026 (log: thr 0.66 -> 0.57, RPM 2100-2250, IAS 108 at the handover)",
            Edits:
            [
                new(@"fnThrottle_HoldRPM\(1850\);",
                    "fnThrottle_Hold(0.50); // RodMachadoLessons patch student-6a-throttle-1850 (FSX: fnThrottle_HoldRPM(1850))"),
            ]),
        new(
            Id: "student-6b-throttle-1850",
            File: "student/Lesson 6b.abl",
            Description: "Student 6a/6b: when the glide slope is reached Rod \"throttles back to 1,850 rpm\" with fnThrottle_HoldRPM(1850), "
                       + "but the next state releases the throttle (fnThrottle_Manual) two seconds later. The RPM hold moves the "
                       + "throttle a step per script frame; at the instructor's one frame per second it went only from 0.66 to 0.57 "
                       + "and the student started the approach at 2100-2250 rpm and 100-108 kt instead of 75 (test 19/11). "
                       + "Set the throttle lever directly to the MSFS C172 position for about 1,850 rpm on the glide slope (0.50).",
            Source: "Student 6b test 19/11/2026 (log: thr 0.66 -> 0.57, RPM 2100-2250, IAS 108 at the handover)",
            Edits:
            [
                new(@"fnThrottle_HoldRPM\(1850\);",
                    "fnThrottle_Hold(0.50); // RodMachadoLessons patch student-6b-throttle-1850 (FSX: fnThrottle_HoldRPM(1850))"),
            ]),
        new(
            Id: "atp-1-n1-takeoff-window",
            File: "atp/lesson 1.abl",
            Description: "ATP lesson 1, takeoff: the script asks for 95 % N1 and accepts 90-97 % (target 95, +2 / -5). The 737 MAX 8 of MSFS "
                       + "has LEAP-1B engines: the FADEC takeoff reference of the saved ground template is N1 92.2 %, so full power may "
                       + "read slightly below or above that depending on temperature. Widen the window around 95 to 87-101 % so that "
                       + "full power is never called too low or too high.",
            Source: "ATP 1 log 22/11/2026 02:36: full throttle gives N1 96-97 %, and in CaseClimb1 the script said \"Decrease N1 to 95 percent\" (window 90-97); activated from the reserve",
            Edits:
            [
                new(@"(nN1737Target\s*=\s*95;\s*\r?\n\s*nN1737ToleranceMax\s*=\s*)2;(\s*\r?\n\s*nN1737ToleranceMin\s*=\s*)-5;",
                    "${1}6;${2}-8; // RodMachadoLessons patch atp-1-n1-takeoff-window"),
            ]),
        new(
            Id: "atp-1-descent-n1-window",
            File: "atp/lesson 1.abl",
            Description: "ATP lesson 1, descent and approach: at 36 DME (CaseDesc1) the script asks for \"about 35% N1\" and checks 20-55 % "
                       + "(35 +20 / -15) until the glide slope comes alive, through the level-off at 5,000 ft at 180 knots with flaps 5. "
                       + "The LEAP-1B engines of the MSFS 737 MAX 8 need more N1 than the CFM56 of the FSX 737-800 for the same thrust "
                       + "(at 12,000 ft the MAX needed about 60 % N1 for 280 knots where the script says 55 %), so level flight at 180 knots "
                       + "may need more than 55 % and Rod would end the lesson for a correct airspeed. Accept up to 75 % (+40): at 12,000 ft "
                       + "the MAX needed 12-13 % more N1 than the script value.",
            Source: "ATP 1 logs 22/11/2026 16:35 (53-55 % N1: 297 -> 251 knots) and 17:05 (64-65 % N1: 274 knots level)",
            Edits:
            [
                new(@"(nN1737Target\s*=\s*35;\s*\r?\n\s*nN1737ToleranceMax\s*=\s*)20;",
                    "${1}40; // RodMachadoLessons patch atp-1-descent-n1-window"),
            ]),
        new(
            Id: "atp-1-cruise-n1-window",
            File: "atp/lesson 1.abl",
            Description: "ATP lesson 1, level-off at 12,000 ft (CaseClimb2_3, a1-39) and the turns that follow: the script asks for 55 % N1, "
                       + "checks 35-65 % (55 +10 / -20) and keeps checking 280 +-15 knots. The 737 MAX 8 at 64-65 % N1 settles at about 274 knots "
                       + "level and loses speed to 250-260 knots in the 30 degree turns, so the student who holds 280 knots gets \"Decrease N1 "
                       + "to 55 percent\" and, after the turns, the lesson ends as \"distracted\". Accept up to 80 % (+25).",
            Source: "ATP 1 log 22/11/2026 17:05 (64-65 % N1: 274 knots level, 248-261 knots in the turn to 290, timeout in CaseCruise2_1)",
            Edits:
            [
                new(@"(nN1737Target\s*=\s*55;\s*\r?\n\s*nN1737ToleranceMax\s*=\s*)10;",
                    "${1}25; // RodMachadoLessons patch atp-1-cruise-n1-window"),
            ]),
    ];

    /// <summary>
    /// Every scripted lesson (C172, Commercial, ATP). A student who leaves an error unanswered ends the lesson: after the
    /// error (20 s) the FSX script gives up, CaseMovinOn sends the lesson to CaseTimeOut ("took too long", EndFlight, CaseEnd)
    /// when the lesson does not set nMoveOnTo (all the Commercial and ATP lessons, Student 5/7, Private 1/3/4, Instrument 2/3, ...).
    /// In the interpreter the tolerance check at the start of the next tick, still out of tolerance, sets CaseMovinOn again before
    /// the CaseTimeOut case can run, so the lesson looped forever (ATP 1 log of 22/11: stuck in the climb at 135 kt with the 15 degree
    /// pitch; the scan of 22/11 reproduced it on 11 more lessons (9 C172, ATP 2 and 3) with a student who does nothing). Stop checking tolerances once the
    /// state is CaseTimeOut. A lesson that moves on to another state (nMoveOnTo) or that never gives up behaves as before.
    /// </summary>
    private static IEnumerable<string> AllScripts =>
        Activities.LessonCatalog.All.Select(l => Activities.LessonCatalog.ScriptPath(l).Replace('\\', '/'));

    private static IEnumerable<AblPatch> TimeOutGuards => AllScripts.Select(file => new AblPatch(
        Id: "timeout-guard-" + file.Replace('/', '-').Replace(' ', '-').Replace(".abl", ""),
        File: file,
        Description: "Lesson that never ends after an unanswered error: no tolerance check once the state is CaseTimeOut, so that "
                   + "CaseTimeOut runs (\"took too long\", end of the flight) as in FSX.",
        Source: "ATP 1 log 22/11/2026 (stuck in CaseMovinOn/CaseTimeOut); stdcases.abl, stdChkTolerances.abl, stdhousekeeping.abl",
        Edits:
        [
            new(@"(#include ""script\\lib\\STDHousekeeping\.abl"";)",
                "if (nState == CaseTimeOut) then bToleranceCheck = FALSE; endif; // RodMachadoLessons patch timeout-guard\n\t$1"),
        ]));

    /// <summary>
    /// Patches kept in reserve: written and tested against the FSX scripts, but NOT in <see cref="All"/>, so the installer does
    /// not apply them. They are switched on (moved to <see cref="All"/>) only if a flight shows the problem they cover.
    /// </summary>
    public static IReadOnlyList<AblPatch> Reserve { get; } =
    [
        new(
            Id: "atp-1-ils-gs-fallback",
            File: "atp/lesson 1.abl",
            Description: "ATP lesson 1, final approach to KSEA 16L: CaseDesc1_4 tunes NAV1 to 110.30 and CaseDesc2 waits for a glide "
                       + "slope reading (nGlideSlope <> 0). Two ILS share 110.30 at KSEA (ISNQ 16L and ISEA 34R, both in the FSX and "
                       + "MSFS navdata; their DME is at the same point, so the 14/8/6 nm steps do not depend on which one is received). "
                       + "FSX received ISNQ from the north; if MSFS tunes ISEA, the glide slope never shows and the lesson stays in "
                       + "CaseDesc2. Also leave the state when the ILS DME reads 16 nm or less (CaseDesc2_1 starts at 14 nm anyway).",
            Source: "Reserve (not applied): ATP 1 pre-flight review 21/11/2026; switch on only if the lesson log shows NAV1 id ISEA / gs 0 after the 110.30 tuning",
            Edits:
            [
                new(@"if \(nGlideSlope <> 0\) then",
                    "if ((nGlideSlope <> 0) or ((nDMEDistance > 0.1) and (nDMEDistance <= 16))) then // RodMachadoLessons reserve patch atp-1-ils-gs-fallback"),
            ]),
    ];
}
