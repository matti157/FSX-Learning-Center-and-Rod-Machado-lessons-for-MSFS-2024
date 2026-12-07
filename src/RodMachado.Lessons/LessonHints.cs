namespace RodMachado.Lessons;

/// <summary>
/// Extra instructions for things the FSX lessons did through FSX features that MSFS 2024 does not have or does
/// differently (the FSX ATC window and its numbered menu, ATC-assigned squawk, FSX-only runway choices, FSX keys such as
/// Ctrl+; "reset flight", Esc "end the flight", the Num Pad view and trim keys). They are shown in the message window,
/// in their own colour, right after the lesson text or Rod's clip they refer to. English, like the lesson texts.
/// Keyed by the exact FSX lesson text (case and spacing ignored), by the start of a text built at run time
/// (countdowns), or by the clip name. A hint already shown in the last minute is not repeated.
/// </summary>
public static class LessonHints
{
    /// <summary>Text level used for hints (FSX lesson texts use 0 normal, 1 warning, 2 error).</summary>
    public const int HintLevel = 100;

    private const string NoAtc = "Without the original FSX ATC: ";
    private const string CtrlRightBracket = "press Ctrl+] (pitot heat switch, or the Ctrl+] button of this window)";
    private const string InMsfs = "In MSFS: ";
    /// <summary>
    /// Rod's keys are those of FSX and every MSFS installation has its own bindings (23/11: the landing gear is
    /// on another key in his): the hints name the MSFS command, never a key, with the name the controls options show in
    /// the language of the simulator (<see cref="CommandName"/>; English when it cannot be read).
    /// </summary>
    private const string YourKey = " Rod's keys are those of FSX: in MSFS use your own key for the command (Options > Controls), or the lever in the cockpit.";

    /// <summary>
    /// Name of an MSFS control in the language of the simulator, by its localization key ("INPUT.KEY_FLAPS_INCR"), or
    /// null (then the English name). Set by the instructor from the simulator's own texts (MsfsCommandNames).
    /// </summary>
    public static Func<string, string?>? CommandName { get; set; }

    /// <summary>A command in a hint: localization key and English name, resolved when the hint is shown.</summary>
    private static string Command(string key, string english) => "{cmd:" + key + "|" + english + "}";
    private static string Command(string key, string english, string what) => $"{Command(key, english)} ({what})";
    private static readonly System.Text.RegularExpressions.Regex CommandMark = new(@"\{cmd:([^|}]+)\|([^}]+)\}");

    /// <summary>
    /// The difficulty of the lesson running (set by the instructor): the numbers of the hints that come from the tolerances
    /// or the time limits follow it (4/12: in Easy "40 seconds" is 60, "within 2 degrees" 2.5).
    /// </summary>
    public static LessonDifficulty Difficulty { get; set; }

    // {tol:A@T}, {tol:A-B@T}, {tol:A to B@T}: values of a window around the target T, widened in Easy as the library does;
    // {sec:N}: seconds of a time limit or a check delay, x1.5 in Easy
    private static readonly System.Text.RegularExpressions.Regex ToleranceMark =
        new(@"\{tol:(?<a>-?\d+(?:\.\d+)?)(?:(?<sep>-| to )(?<b>-?\d+(?:\.\d+)?))?@(?<t>-?\d+(?:\.\d+)?)\}");
    private static readonly System.Text.RegularExpressions.Regex SecondsMark = new(@"\{sec:(?<n>\d+)\}");

    private static string Value(double v)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return Math.Abs(v) >= 50 ? Math.Round(v).ToString("0", inv) : Math.Round(v, 1).ToString("0.#", inv);
    }

    private static string Numbers(string hint)
    {
        var easy = Difficulty == LessonDifficulty.Easy;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        hint = ToleranceMark.Replace(hint, m =>
        {
            if (!easy) return m.Groups["a"].Value + m.Groups["sep"].Value + m.Groups["b"].Value;
            var t = double.Parse(m.Groups["t"].Value, inv);
            string W(string v) => Value(t + (double.Parse(v, inv) - t) * Lessons.Difficulty.ToleranceFactor);
            return W(m.Groups["a"].Value) + (m.Groups["b"].Success ? m.Groups["sep"].Value + W(m.Groups["b"].Value) : "");
        });
        return SecondsMark.Replace(hint, m => easy
            ? Value(double.Parse(m.Groups["n"].Value, inv) * Lessons.Difficulty.TimeFactor)
            : m.Groups["n"].Value);
    }

    /// <summary>The hint with the command names in the language of the simulator and the numbers of the difficulty.</summary>
    private static string? Resolve(string? hint) => hint is null ? null : Numbers(CommandMark.Replace(hint, m =>
    {
        string? name = null;
        try { name = CommandName?.Invoke(m.Groups[1].Value); } catch (Exception) { }
        return string.IsNullOrWhiteSpace(name) ? m.Groups[2].Value : name.Trim();
    }));

    private static readonly string FlapsDown = Command("INPUT.KEY_FLAPS_INCR", "INCREASE FLAPS", "flaps down one notch");
    private static readonly string FlapsUp = Command("INPUT.KEY_FLAPS_DECR", "DECREASE FLAPS", "flaps up one notch");
    private static readonly string Brakes = Command("INPUT.KEY_BRAKES", "BRAKES", "or your brake pedals");
    private static readonly string GearToggle = Command("INPUT.KEY_GEARS_TOGGLE", "TOGGLE LANDING GEAR") + " (or " + Command("INPUT.KEY_GEAR_DOWN", "GEAR DOWN") + ")";
    private static string Keys(string what) => InMsfs + what + "." + YourKey;
    private static readonly string GearUp = Command("INPUT.KEY_GEARS_TOGGLE", "TOGGLE LANDING GEAR") + " (or " + Command("INPUT.KEY_GEAR_UP", "GEAR UP") + ")";
    private static readonly string Reversers = Keys("close the throttles to idle, then hold " + Command("INPUT.KEY_THROTTLE_REVERSE_THRUST_HOLD", "HOLD THROTTLE REVERSE THRUST", "the reversers") + "; with a throttle lever "
        + "pull it past the idle detent or use its reverse button. Let the reversers go when the airplane is slow, before it stops");
    private static readonly string ReversersOff = Keys("out of reverse and to idle with " + Command("INPUT.KEY_THROTTLE_CUT", "THROTTLE CUT") + " or your throttle lever: the autobrake stops the airplane");
    // Rod's Esc (end) and Ctrl+; (restart), heard in his voice (the 6/12 transcription of the English clips)
    private const string RestartEnd = InMsfs + "End lesson and Restart are in the Commands tab of this window: Rod's keys are those of FSX.";
    // Rod's Num Pad views and the hat switch
    private const string Views = InMsfs + "look around with your view controls (the hat switch, the mouse with the right button held, or your MSFS "
        + "camera keys): Rod's Num Pad keys are those of FSX. The lesson does not check it.";
    // the "GPS moving map" of the FSX Baron: the G58 has the G1000 NXi
    private const string MovingMap = InMsfs + "the moving map is the MFD of the G1000 NXi (the screen to the right of the PFD), or the VFR map of the MSFS toolbar.";
    private const string RadioStack = InMsfs + "tune NAV 1 and NAV 2 on the radio panels of the 737 pedestal, behind the "
        + "thrust levers (or with your MSFS radio commands): there is no radio window to open.";
    private const string G58Cruise = InMsfs + "the Baron G58 is faster than the FSX Baron 58: with 25 inches and 2,500 rpm it levels off at "
        + "about 185-190 knots, not 170. Keep Rod's power settings: the lesson accepts {tol:167 to 197@182} knots here.";
    private const string G58FullThrottle = InMsfs + "the Baron G58 has no turbo and loses about an inch of manifold pressure every "
        + "1,000 feet: above 4,000 feet it cannot hold 25 inches (about 24 at 5,000 feet with the throttles fully forward). Keep the "
        + "throttles fully forward: the lesson accepts {tol:23@25} inches and above here.";
    // Ctrl+] stops the sentence Rod is saying, as in FSX (SoundQueue: the bridge stops the clip, 22/11): only the key differs
    private const string SkipBriefing = InMsfs + "as in FSX, Ctrl+] skips Rod's sentence and he goes on with the next one: it is the pitot heat "
        + "switch of the cockpit, or the Ctrl+] button in the Commands tab of this window.";

    private const string Nav1OnGns530 = InMsfs + "NAV1 is the GNS 530 (the FSX Cessna had a separate NAV radio). Its left knobs tune the "
        + "COM (118-137) until you push the small left knob: the cursor moves to the VLOC standby frequency (108-117.95). Set 116.80 "
        + "there, then press the V button (VLOC flip-flop) to make it active. The examiner checks the frequency after {sec:30} seconds.";

    /// <summary>
    /// The hints of the C172 lessons that name the cockpit of the Classic, as they read when the lessons fly the C172 G1000
    /// (no Classic in the user's MSFS, fasi finali §7). Same keys as ByText and ByClip; the others hold for both.
    /// </summary>
    private static readonly Dictionary<string, string> OnG1000 = new(StringComparer.OrdinalIgnoreCase)
    {
        ["s2-26"] = InMsfs + "on the G1000 the heading bug is the cyan mark on the compass rose at the bottom of the PFD: turn the HDG knob "
            + "on the left side of the PFD with the mouse wheel. Rod describes the knob of the classic heading indicator.",
        ["Flight Simulator will control the aircraft: Tune your NAV1 radio to SEA VOR 116.80"] = Nav1OnG1000,
        ["Tune your NAV1 radio to SEA VOR 116.80"] = Nav1OnG1000,
    };

    private const string Nav1OnG1000 = InMsfs + "on the G1000 NAV1 is at the top left of the PFD: the NAV knobs on its left side set the "
        + "standby frequency in the cyan box (large knob MHz, small knob kHz); set 116.80 there, then press the flip-flop key above "
        + "the knobs to make it active. The examiner checks the frequency after {sec:30} seconds.";

    /// <summary>The hint of a key: the G1000 one when the lessons fly the C172 G1000 and it has one.</summary>
    private static string? Lookup(string key) =>
        (AircraftProfile.C172 == AircraftProfile.C172G1000 ? OnG1000.GetValueOrDefault(key) : null)
        ?? ByText.GetValueOrDefault(key) ?? ByClip.GetValueOrDefault(key);

    private static readonly Dictionary<string, string> ByText = new(StringComparer.OrdinalIgnoreCase)
    {
        // Student 1: FSX keyboard flying (Num Lock on = Num Pad keys move the controls). Rod is flying: nothing is checked.
        ["Rod is flying: Verify NUM LOCK is on."] =
            InMsfs + "Num Lock is not needed. Rod is flying: just watch, the lesson does not check these keys.",
        ["Rod is flying: Briefly press and hold the Num Pad 4 key."] =
            InMsfs + "nothing to do: Rod's autopilot holds the wings level and the lesson does not check the key. Just watch the attitude indicator.",
        ["Rod is flying: Release the Num Pad 4 key and press Num Pad 6."] =
            InMsfs + "nothing to do: Rod's autopilot holds the wings level and the lesson does not check the key. Just watch the attitude indicator.",
        ["Rod is flying: Turn NUM LOCK off to fly without a joystick."] =
            InMsfs + "no Num Lock setting is needed: fly with your joystick, yoke or the MSFS keyboard controls.",
        // Student 1: END (Num Pad 1 with Num Lock off) was FSX nose-up trim; the script waits for any trim change
        ["Press the END key three times."] =
            InMsfs + "trim nose up a little (three small steps) with your elevator trim control: the lesson waits for any trim change.",
        // Student 1: the FSX 2D panel had the trim indicator below the heading indicator; the C172 Classic has the real wheel
        ["Rod is flying: Check the trim control below the heading indicator."] =
            InMsfs + "the elevator trim wheel of the C172 is on the console between the seats, below the instrument panel, with its "
            + "pointer beside it (in the FSX 2D panel it was below the heading indicator).",
        // Student 5: FSX Num Pad views
        ["With NUM LOCK on, press Num Pad 4 to look left then 6 to look right."] =
            InMsfs + "look left and right with your view controls (mouse, hat switch or the MSFS view keys). The lesson does not check it.",
        // Student 6a/6b (ILS to KPWT): Rod holds 2,100 rpm, then sets 1,850 rpm and hands over on the glide slope. A
        // joystick throttle lever left at the cruise position takes the power back up as soon as it is touched.
        ["Set the joystick throttle to 2,100 rpm."] =
            InMsfs + "Rod holds the power for now. If you have a throttle lever, set it already at about 1,850-1,900 rpm "
            + "(a little under half travel): Rod will hand the airplane over at 1,850 rpm, and the lever will then match.",
        ["You are flying: Rod throttled back to 1,850 rpm for you."] =
            InMsfs + "keep about 1,850-1,900 rpm all the way down the glide slope, until Rod tells you to reduce power to "
            + "idle above the runway. Hold 75 knots with pitch and trim, the glide slope with small power changes.",
        // Instrument 1: FSX Ctrl+] (user key 2) advanced the sound queue (SimQueue.abl), skipping Rod's briefing sentence by
        // sentence. In MSFS a clip already playing cannot be stopped: the next one would overlap it.
        ["Rod is flying: Follow along with your chart or press CTRL+] to skip the approach briefing."] = SkipBriefing,
        ["Rod is flying: Press CTRL+RIGHT BRACKET (]) to skip the approach briefing."] = SkipBriefing,
        // Private 4: Bremerton's runway 19 of FSX is numbered 02/20 in MSFS (same runway, newer magnetic variation)
        ["Turn left to line up with Runway 19."] =
            InMsfs + "it is the same runway, numbered 20 in MSFS (FSX used the old magnetic variation: 19).",
        // Student 4: FSX Esc (end flight) and Ctrl+; (reset flight)
        ["You are flying: Press ESC to end the lesson or CTRL+SEMICOLON (;) to restart it."] =
            InMsfs + "fly on as long as you like, then use End lesson or Restart in the Commands tab of this window (or the MSFS pause menu).",
        // FSX keys in the texts of the C172 lessons: the MSFS command instead (no key: the bindings differ)
        ["Press F7 to extend the flaps to 10 degrees."] = Keys("flaps to 10 degrees with " + FlapsDown),
        ["Press F6 to retract flaps to 20 degrees."] = Keys("flaps to 20 degrees with " + FlapsUp),
        ["Press F6 to retract flaps to 10 degrees."] = Keys("flaps to 10 degrees with " + FlapsUp),
        ["Press F6 to retract the flaps fully; adjust the pitch for 75 knots."] = Keys("flaps up with " + FlapsUp + ", once for every notch"),
        ["Press F7 to lower flaps. Maintain heading, and descend to 1,300 feet."] = Keys("flaps down with " + FlapsDown),
        ["Reduce power to 1,500 rpm, press F7 to lower flaps to 10 degrees"] = Keys("flaps to 10 degrees with " + FlapsDown),
        ["Press the PERIOD (.) key or hold the joystick trigger to brake."] = Keys("brake with " + Brakes),
        ["Check power at idle, and press the PERIOD (.) key for the brakes"] = Keys("brake with " + Brakes),
        // Commercial (Baron G58): FSX opened a GPS window; the G58 has the Garmin G1000 NXi on the panel
        ["Open the GPS and enter a direct course to Bremerton. Press CTRL+[ when done."] =
            InMsfs + "the Baron G58 has the G1000 NXi: press the Direct-To key (D with the arrow) on the PFD or the MFD, enter KPWT with the FMS knobs "
            + "and press ENT twice. Then press Ctrl+[ (taxi light switch, or the Ctrl+[ button of this window).",
        ["Fly direct to Bremerton until further instructions."] =
            InMsfs + "Rod starts the descent when you are within about 15 nm of Bremerton (in FSX after 2.5 minutes, wherever you were): "
            + "keep flying the GPS course at 4,000 ft until he asks.",
        // Commercial 1: the FSX Kneeboard icon of the Baron panel opened its checklist (review only, nothing is checked)
        ["Click the Kneeboard (checkmark) icon on the panel."] =
            InMsfs + "the Baron G58 has no Kneeboard icon: its checklists are in the EFB tablet of MSFS. The lesson does not check it: "
            + "when you are ready press Ctrl+] (pitot heat switch, or the Ctrl+] button of this window).",
        // Commercial checkride: the FSX GPS window; the G58 has the G1000 NXi
        ["Use the GPS and proceed to Harvey Field (S43)."] =
            InMsfs + "on the G1000 NXi press the Direct-To key (D with the arrow) on the PFD or the MFD, enter S43 with the FMS knobs and "
            + "press ENT twice, then follow the magenta line (or the autopilot in NAV with the CDI on GPS).",
        ["Open the GPS and locate the nearest airport."] =
            InMsfs + "on the G1000 NXi of the Baron G58 the NRST softkey of the PFD lists the nearest airports (or the NRST pages of the MFD). The lesson does not check it.",

        // ATP (737 MAX 8): the MAX flap notches are UP, 1, 2, 5, 10, 15, 25, 30, 40 as in the 737-800, so the press counts of
        // the texts are right; the keys are those of FSX (F7/F6 flaps one notch, G gear, F2 reverse)
        ["You are flying: Set flaps to 5 by pressing F7 three times."] =
            Keys("the 737 MAX flap lever has the same notches as the FSX 737 (UP, 1, 2, 5): three times " + FlapsDown + " set flaps 5"),
        ["Continue climbing. Press F6 twice to retract flaps to 1."] = Keys("twice " + FlapsUp + " set flaps 1"),
        ["Lower the flaps to 15 by pressing F7 twice."] = Keys("twice " + FlapsDown + " set flaps 15"),
        ["Press 'G' to lower the landing gear and maintain glideslope."] = Keys("gear down with " + GearToggle),
        ["Set flaps to 30 by pressing f7 twice and maintain glideslope."] = Keys("twice " + FlapsDown + " set flaps 30 (from 15: 25, then 30)"),
        // ATP 1: FSX clicked the landing light switches; in MSFS the 737 MAX has them on the forward overhead panel
        ["Turn landing lights on by clicking the switch."] =
            Keys("the landing light switches of the 737 MAX are on the forward overhead panel; or use " + Command("INPUT.KEY_LANDING_LIGHTS_TOGGLE", "TOGGLE LANDING LIGHTS")),
        ["Set the autobrakes to RTO by clicking the switch."] =
            InMsfs + "the AUTO BRAKE selector is on the lower panel under the center display (RTO, OFF, 1, 2, 3, MAX): click or scroll it to RTO.",
        ["Set autobrakes to OFF."] =
            InMsfs + "turn the AUTO BRAKE selector (lower panel under the center display) to OFF.",
        ["Press F2 to activate thrust reverses and come to a stop on the runway."] = Reversers,
        ["Landing gear down, flaps to 30, slow to 150 knots, autobrakes to 3, arm the spoilers."] =
            Keys("autobrake: AUTO BRAKE selector to 3. Spoilers: " + Command("INPUT.KEY_SPOILERS_ARM_TOGGLE", "TOGGLE ARM SPOILERS", "or move the SPD BRK lever down to ARMED")
            + ". Flaps 30: " + FlapsDown + " from the current notch (15, 25, 30)"),

        // Private 5 (ATC lesson, KRNT -> KPAE)
        ["Press the ACCENT (`) key to display the ATC window."] =
            NoAtc + "you don't need the ATC window. The lesson only checks the COM1 frequency and waits for Ctrl+]. MSFS ATC is optional.",
        ["Press 2 to tune ATIS."] = NoAtc + "set COM1 (active frequency) to 126.950, Renton ATIS.",
        ["Select item 1 to return to Renton Ground Control."] = NoAtc + "set COM1 (active frequency) to 121.600, Renton Ground.",
        ["Select item 4 to request taxi - depart north, then press CTRL+RIGHT BRACKET (])."] =
            NoAtc + "when Rod has finished, " + CtrlRightBracket + ".",
        ["Select item 1 to acknowledge your taxi clearance, then press CTRL+RIGHT BRACKET (])."] =
            NoAtc + CtrlRightBracket + " once more (turn the pitot heat off and on again).",
        ["Taxi to the end of the runway... it's to the left."] =
            NoAtc + "taxi to runway 16, at the north end of the field, and take off to the south as in FSX. Runway 34 works too.",
        ["Hold short of runway, tune tower, and request takeoff VFR. Then press CTRL+RIGHT BRACKET (])."] =
            NoAtc + "set COM1 (active frequency) to 124.700, Renton Tower, then " + CtrlRightBracket + ".",
        ["When airspace changes, tune Seattle Approach on 120.10"] = NoAtc + "set COM1 (active frequency) to 120.100, Seattle Approach.",
        ["Request Class B Airspace Transition when it becomes available, press CTRL+RIGHT BRACKET (]) when you are done."] =
            NoAtc + "no request is needed: just " + CtrlRightBracket + ".",
        ["Press 1 to acknowledge radar contact, then press CTRL+RIGHT BRACKET (])."] = NoAtc + CtrlRightBracket + ".",
        ["Choose the Nearest Airport List option. Select KPAE, then press CTRL+RIGHT BRACKET (])."] =
            NoAtc + CtrlRightBracket + ". Paine Tower is on 120.200.",
        ["Listen to ATIS, then tune to Paine Tower."] =
            NoAtc + "set COM1 (active frequency) to 120.200, Paine Tower (Paine ATIS on 128.650 is optional).",
        ["You are flying: Follow ATC instructions and land on Runway 16L at KPAE."] =
            NoAtc + "land on runway 16L at KPAE: the short runway (about 900 m) east of the long runway 16R. You arrive from "
            + "the south, so fly past the field and turn back to land southbound. MSFS ATC cannot assign 16L: ignore it.",
    };

    /// <summary>Texts built at run time (a countdown appended) or with characters that differ between FSX installs.</summary>
    private static readonly (string Prefix, string Hint)[] ByPrefix =
    [
        // Private 2: the text says Ctrl+; (FSX "reset flight") but the script waits for user key 1 = Ctrl+[
        ("Press CTRL+SEMICOLON (;) to fly again, or this lesson will end in",
            InMsfs + "to fly again press Ctrl+[ (taxi light switch, or the Ctrl+[ button of this window). The FSX text says Ctrl+;, but the lesson waits for Ctrl+[."),
        // Instrument 3 (the apostrophe is a Windows-1252 character)
        ("Press ESC when you",
            InMsfs + "the lesson is over. Fly on as long as you like, then end the flight from the MSFS pause menu."),
    ];

    private static readonly Dictionary<string, string> ByClip = new(StringComparer.OrdinalIgnoreCase)
    {
        // Private 5: "The controller told you to squawk..." (the FSX ATC assigned a code; the lesson waits for any code but 1200)
        ["P5-24"] = NoAtc + "set the transponder to any code other than 1200 (the FSX ATC assigned one), for example 4521.",
        // ATP 2: "Rod is flying" at FL280, then "You are flying: ... 300 knots"
        ["a2-1"] = InMsfs + "while Rod talks the speed is not checked, but when he hands the airplane over Rod wants 300 knots and "
            + "the 737 MAX gains speed slowly up here. If you have a throttle lever, bring it now to about 90% of the travel (some "
            + "82% N1, which holds about 300 knots at FL280): the autopilot keeps altitude and heading until then.",
        // ATP 1: "I've been working you hard, so how about letting me fly for a minute" (Rod flies with the autopilot and the autothrottle)
        ["a1-59"] = InMsfs + "when Rod hands the airplane back (about 40 DME from Seattle) the autothrottle switches off and, if you have a throttle lever, "
            + "the engines jump to wherever the lever is. Bring it to about half travel now, before Rod says that you have the airplane.",
        // ATP 1, climb: "Now set climb power to 90% N1 and change to 15 degree pitch up"
        ["a1-28"] = InMsfs + "push the throttle lever fully forward: in the climb the 737 MAX gives about 89-90% N1 at full travel (the climb thrust limit), "
            + "which is the 90% Rod asks for. The autothrottle is off in this lesson. For the pitch Rod accepts {tol:10 to 20@15} degrees: bring the nose to at least "
            + "{tol:10@15} degrees for a moment (the 737 MAX loses speed at 15) and he moves on to the 200 knots step.",
        // ATP 1, climb: "Maintain 200 knots by adjusting your pitch" (the FSX 737-800 did it at 15 degrees; the MAX does not)
        ["a1-29"] = InMsfs + "with 90% N1 the 737 MAX does not reach 200 knots at 15 degrees nose up (it settles at 140-160 knots). Lower the nose to about "
            + "8-10 degrees until the airspeed reaches 200 knots: the pitch is not checked during this step, only the speed.",
        // ATP 1, level-off at 12,000 ft: "Decrease pitch to 2 degrees up and reduce power to 55% N1" (280 knots still checked)
        ["a1-39"] = InMsfs + "the 737 MAX engines (LEAP) need more N1 than the FSX 737-800: at 55% N1 the airspeed falls below 260 knots "
            + "and Rod ends the lesson. Set about 67-68% N1 to hold 280 knots level at 12,000 feet (65% gives about 274 knots): "
            + "Rod's power check accepts up to {tol:80@55}% here.",
        // ATP 1, the 30 degree turns at 12,000 ft (280 knots still checked, +-15)
        ["a1-46"] = InMsfs + "in a 30 degree bank the 737 MAX loses speed: add power to about 72-75% N1 during the turn to stay above 265 knots, "
            + "then back to about 67% after the rollout.",
        ["a1-53"] = InMsfs + "as in the first turn, add power to about 72-75% N1 while banked to keep 265-295 knots.",
        // ATP 1, takeoff roll: "Cross check your two airspeed indicators" (80 knots); Rod says "rotate" at 150/154 knots
        ["a1-22"] = InMsfs + "the 737 MAX lifts off by itself at about 130 knots: hold a little forward pressure on the yoke until Rod says "
            + "\"rotate\" at 150 knots, then pull back smoothly. Do not trim nose down for this: with less trim the 737 cannot rotate. "
            + "After the lift-off Rod asks for the gear when the airspeed is above 140 knots (162 in FSX) with the nose 15 to 25 degrees up: "
            + "if the airspeed is lower, hold about 15 degrees until it passes 140.",
        // ATP 1, descent at 36 DME: "Time to start doing. Set power to about 35% N1"
        ["a1-61"] = InMsfs + "35% N1 is a starting point for the FSX 737-800: the 737 MAX may need a few percent more. Fly the airspeed Rod asks for "
            + "(200 knots, then 180 knots level at 5,000 feet): his power check accepts {tol:20 to 75@35}% N1 until the glide slope. "
            + "200 knots is the bottom of the clean 737 MAX speeds: here Rod accepts {tol:210-250@220} knots, aim for about 220 (idle; a little speed "
            + "brake if the airspeed creeps up at 1,500 fpm).",
        // ATP 1, final: "You probably need about 55% N1 to maintain 150 knots on glideslope with your flaps and gear down"
        ["a1-79"] = InMsfs + "the 737 MAX usually needs a little more than 55% N1 on the glide slope with flaps 30 and the gear down: "
            + "set the power for 150 knots, the N1 is not checked here.",
        // ATP 2, cruise at FL280: "Try reducing power to about 35% N1" (only the airspeed, 250 knots, is checked)
        ["You are flying: Maintain heading 255, 300 knots indicated, and 28,000 feet."] =
            InMsfs + "hand-flying the 737 MAX at FL280 is very touchy. You may use the autopilot (CMD A with HDG SEL and ALT HOLD, the "
            + "autothrottle with SPD): Rod checks heading, altitude and speed, not who holds them. For the descent use V/S or LVL CHG.",
        ["a2-7"] = InMsfs + "the N1 values Rod gives are for the FSX 737-800 engines. Up here the 737 MAX changes speed slowly: pull back "
            + "to about 55% N1 and, as the speed comes down through 260 knots, set about 70% N1 to hold 250 in level flight (Rod accepts "
            + "{tol:225-270@250}). Keep the altitude steady with small pitch changes: a climb of 1,500-2,000 fpm costs 10-15 knots.",
        // ATP 2, "There's the glideslope coming in, capture and fly the glideslope" (2/12 23:45 and 23:55: level at 5,000 feet with
        // the MCP altitude at 5,000, 500-600 feet above the glide slope at 13 DME, "too high" for 40 seconds and the lesson ended).
        // MSFS receives the Seattle glide slope at about 24 nm: Rod calls it while the airplane is still at 8,000 feet, above it.
        ["a2-64"] = InMsfs + "the glide slope is received much farther out than in FSX, so Rod calls it while you are still above it, "
            + "and below about 14 miles from the runway 5,000 feet is above the glide slope: do not level off at 5,000. Put the approach mode "
            + "on: press APP on the MCP (the PFD shows VOR/LOC and G/S armed, then captured) and turn the MODE selector of the EFIS panel "
            + "to APP. Set a lower altitude on the MCP (for example 2,000) and descend with V/S at 1,500-2,000 fpm until the glide slope "
            + "diamond comes to the centre and G/S captures from above. If \"You're too high\" stays on for {sec:40} seconds Rod ends the lesson.",
        ["a2-24a"] = InMsfs + "at idle the 737 MAX still gains speed at 2,250 fpm (270 knots, 28/11): use the speed brake to hold 250 "
            + "(Rod accepts {tol:225-270@250}). 35% N1 is only Rod's FSX number, the N1 is not checked.",
        // Instrument checkride (1/12: "the radio does not go below 118"): the NAV1 of the MSFS C172 Classic is the GNS 530,
        // whose left knobs tune the COM (118-136.975) until the cursor is moved to the VLOC; the examiner checks after 30 s.
        ["Flight Simulator will control the aircraft: Tune your NAV1 radio to SEA VOR 116.80"] = Nav1OnGns530,
        ["Tune your NAV1 radio to SEA VOR 116.80"] = Nav1OnGns530,
        // ATP 3 over Olympia (3/12 00:12): the radios were not set within 30 s, the script tuned them, the 737 kept heading 344
        // on VOR/LOC (far from the new course it holds the heading), 12 degrees off the 022 course when the check started,
        // "You're too far left" for 40 seconds and the lesson ended.
        ["Slow to 250 knots and track inbound to the Seattle VOR."] =
            InMsfs + "within 30 seconds set the radios of the clearance: NAV1 116.80 (Seattle VOR), NAV1 standby 110.90 (the ILS "
            + "for the end of the lesson), NAV2 113.40 (Olympia); otherwise Rod tunes them for you. Set COURSE 022 on the MCP and turn "
            + "right now with HDG SEL to about 050 toward the 022 course inbound to Seattle: far from the course the 737 VOR/LOC does "
            + "not turn by itself, it keeps the heading. Press VOR/LOC when the course needle starts to move toward the centre. "
            + "About a minute after the radios are set Rod wants you within {tol:4@0} degrees of the course: if \"You're too far left\" "
            + "(or right) stays on for {sec:40} seconds he ends the lesson.",
        // ATP 3 over the Seattle VOR (3/12 00:29): VOR/LOC kept on, the 737 turned from 026 at 11 degrees of bank, HDG SEL
        // only 55 s later, "You're too far right" of the 326 course (2 degrees, 45 s after the message) for 40 s: lesson ended.
        ["Turn left and track the 326 degree course, descend to 2,200 feet, and slow to 200 knots."] =
            InMsfs + "turn now, right over the VOR (better: start the turn when the DME shows about 1 mile, before the VOR): HDG SEL "
            + "to about 300 with 25 degrees of bank (in VOR/LOC the 737 turns far too gently), keep COURSE 326 on the MCP (Rod sets it; his voice says 323, the course needle works with either) and press VOR/LOC when the needle "
            + "starts to move toward the centre. {sec:45} seconds after this message Rod wants you within {tol:2@0} degrees of the course: if "
            + "\"You're too far right\" (or left) stays on for {sec:40} seconds he ends the lesson. The 2,200 feet and the 200 knots are "
            + "checked only at NOLLA, the outer marker at 12.3 DME: descend at about 1,500 fpm, there is no need to dive.",
        ["You are flying: Fly to the Olympia VOR then the Seattle VOR."] =
            InMsfs + "Rod held the thrust levers for about 300 knots (73-74% N1); now they are yours: as soon as you move your "
            + "throttle the levers follow it. Keep about 74% N1 for 300 knots (Rod accepts {tol:275-315@300}), or use the autothrottle "
            + "(A/T ARM, then SPEED with 300 in the IAS window): Rod checks the speed, not who holds it.",
        ["Watch the HSI for station reception, then start decent at 60 DME."] =
            InMsfs + "the Paine VOR (NAV1 110.6) comes in at about 60 nm only with the VOR of this package (otherwise about 40). "
            + "Until Rod starts the descent keep heading 255 as he asks (he accepts {tol:10@0} degrees), even if the needle shows you off "
            + "the 255 course: he calls the descent at 130 DME from Spokane (NAV2) and only then asks you to track the course.",
        ["Descend to 8,000 at about 2,250 fpm and track the 255 inbound course."] =
            InMsfs + "now intercept the 255 course to Paine (the autopilot may do it: VOR/LOC with course 255). Rod accepts up to {tol:10@0} "
            + "degrees off the course: \"too far left\" means turn right 10-15 degrees toward the course, \"too far right\" turn left. "
            + "If Paine is not received yet, fly heading about 255-260 and follow Rod.",
        // ATP checkride, before the takeoff: the examiner records an error for N1 outside 88/90-97/98 % at takeoff and 85-93/94 % in the climb
        ["CHECK11"] = InMsfs + "the 737 MAX gives 96-98% N1 with the throttle fully forward: for the takeoff set the lever for about 95% "
            + "(the examiner records an error above {tol:97@92.5}%), and in the climb keep 88-92% N1 with the lever slightly back from full travel "
            + "(an error above {tol:93@89}%), all the way to FL280.",
        // Commercial 1 (Baron G58): at Rod's power settings the MSFS G58 is faster than the FSX Baron 58 (patch comm-1-g58-speeds)
        // Commercial checkride (Baron G58, not flown: estimates from lesson 1)
        ["Make left traffic for Runway 14 at Harvey."] =
            InMsfs + "Harvey Field's paved runway is 15L/33R (FSX called it 14; 15R beside it is grass): fly left traffic for 15L, "
            + "the lesson checks the landing on it.",
        ["When ready, decend to 1,016 feet. Configure for and make a short field landing on Runway 14."] =
            InMsfs + "the runway is 15L at Harvey (the paved one, on the left as you line up).",
        ["Level out the airplane at 3,500 feet with the gear extended and attain 140 knots."] =
            InMsfs + "with the gear down and 22 inches the Baron G58 flies at about 150-160 knots, not 140: keep the examiner's power, "
            + "the checkride accepts {tol:135 to 165@150} knots here.",
        ["Begin a high-speed decent to 1,500 feet. Do not exceed 22 inches of MP or 200 knots."] =
            InMsfs + "the Baron G58 is faster than the FSX Baron 58: at 22 inches and a normal descent it goes past 200 knots (203-208 in "
            + "lesson 1). Reduce to about 19-20 inches (the examiner accepts down to {tol:19@22}) and keep the descent moderate to stay under 200.",
        ["C1-18"] = G58FullThrottle,
        ["C1-40"] = G58FullThrottle,
        ["C1-22"] = G58Cruise,
        ["C1-42"] = G58Cruise,
        ["C1-84"] = G58Cruise,
        ["C1-57"] = InMsfs + "with 17 inches and the gear down the Baron G58 levels off at about 130-140 knots, not 120: keep Rod's power, "
            + "the lesson accepts {tol:122 to 142@132} knots here.",
        ["C1-66"] = InMsfs + "with approach flaps and the gear down the Baron G58 slows to about 120-130 knots, not 110: keep Rod's power, "
            + "the lesson accepts {tol:112 to 132@122} knots here.",
        ["C1-103"] = InMsfs + "on the glide path with the gear down and full flaps the Baron G58 flies about 115 knots, not 105, even "
            + "with the power well back: the lesson's approach speed is 115 knots ({tol:105 to 125@115}).",
        ["C1-100"] = InMsfs + "with 15 inches and the gear down the Baron G58 holds about 135 knots, not 120 (120 only with the approach "
            + "flaps, after a couple of minutes): keep Rod's power, the lesson goes on at 135 knots.",
        ["Climb at 105 knots. At 2,000 feet, throttle back to 25 inches manifold pressure and 2,500 rpm."] =
            InMsfs + "the Baron G58 climbs at 2,000-3,000 feet per minute, twice the FSX Baron, so Rod's calls come late. Climb at "
            + "125 knots ({tol:115 to 135@125}, about 13-15 degrees of pitch; 105 would need 20). Plan ahead: at 2,000 ft set 25 inches and "
            + "2,500 RPM; at 2,500 ft start a left turn to heading 340 with 20 degrees of bank and keep climbing; level off at 3,500 ft.",
        ["Climb at 105 knots to 2,500 feet."] =
            InMsfs + "climb at 125 knots. At 2,500 ft start the left turn to heading 340 with 20 degrees of bank without waiting for "
            + "Rod, and keep climbing: he speaks when you are already there.",
        ["Turn left to heading 340 with 20 degrees of bank. Continue climbing to 3,500 feet."] =
            InMsfs + "level off at 3,500 ft without waiting: Rod's call comes at 3,100 ft, a few seconds before you get there.",
        ["Reduce the throttle to 19 inches and turn to heading 250."] =
            InMsfs + "level off at 3,500 ft and turn left to 250 with 20 degrees of bank: the lesson goes on once you are at "
            + "3,500 (+-{tol:100@0}) on heading 250 (+-{tol:10@0}).",
        ["Pull the throttle back to idle and set flaps to full. Maintain 110 knots."] =
            InMsfs + "on base the lesson checks 120 knots ({tol:110 to 130@120}): the Baron G58 glides faster than the FSX Baron. The G58 flies "
            + "the pattern faster, so it is wider: keep the runway in sight and plan the turn to final.",
        ["Turn to final and slow to 97 knots."] =
            InMsfs + "the lesson's final speed is 105 knots ({tol:98 to 112@105}). Keep the throttles at idle and hold the speed with the "
            + "pitch, about level: the descent is steep (1,000-1,300 fpm), that is the short-field approach. Add power only if you "
            + "are getting too low, and pitch up more with it.",
        ["Descend at 97 knots."] =
            InMsfs + "105 knots ({tol:98 to 112@105}): throttles at idle, speed with the pitch.",
        ["Determine which runway parallels your current heading, and fly parallel to it."] =
            InMsfs + "the Baron G58 glides down faster than the FSX Baron, and Rod talks for over a minute before he says to lower "
            + "the gear: do not wait for him. Pick the runway, plan the pattern, and lower the landing gear yourself on final.",
        ["C2-26"] = InMsfs + "with 15 inches and the gear down the Baron G58 holds about 135 knots, not 110: the lesson asks for 130 "
            + "({tol:120 to 140@130}); after the approach flaps add power to hold it, as Rod says.",
        // Instrument 3: "We can use the GPS system to help monitor..." (FSX Shift+3 opened the GPS window)
        ["I3-31"] = InMsfs + "there is no GPS window as in FSX: look at the GPS on the instrument panel, or open the VFR map from the MSFS toolbar to watch your holding pattern.",

        // From the transcription of Rod's English clips (6/12): FSX keys and windows he names only in his voice, with no
        // lesson text at that moment (the texts have their own hints above)
        ["s1-26"] = Keys("pause with " + Command("INPUT.KEY_PAUSE_TOGGLE", "TOGGLE PAUSE") + ", or from the MSFS menu"),
        ["s2-26"] = InMsfs + "point at the HDG knob at the lower right of the heading indicator and turn it with the mouse wheel (or drag it): "
            + "Rod describes the FSX mouse, which clicked the left or the right side of the knob.",
        ["s3-44"] = Keys("flaps 20, then 30, each with one " + FlapsDown),
        ["s5-11"] = Keys("full power with your throttle lever, or " + Command("INPUT.KEY_THROTTLE_FULL", "THROTTLE FULL")),
        ["s5-17"] = RestartEnd,
        ["s6a-1"] = RestartEnd,
        ["a1-17"] = RestartEnd,
        ["a2-2"] = RestartEnd,
        ["ppcr-13"] = Views,
        ["C2-23"] = Views,
        ["C2-31"] = Views,
        ["C2-36"] = Views,
        ["C3-35"] = Views,
        ["C2-32"] = MovingMap,
        ["C3-16"] = MovingMap,
        ["C3-22"] = MovingMap,
        ["C3-28"] = MovingMap,
        ["C3-31"] = MovingMap,
        ["C3-37"] = MovingMap,
        ["COMMCHECK20"] = InMsfs + "on the G1000 NXi press the Direct-To key (D with the arrow) on the PFD or the MFD, enter KPAE (Paine Field) with the "
            + "FMS knobs and press ENT twice; the NRST softkey of the PFD lists the nearest airports.",
        ["a1-26"] = Keys("gear up with " + GearUp),
        ["C1-10"] = Keys("gear up with " + GearUp),
        ["a1-31"] = Keys("flaps up with " + FlapsUp),
        ["a1-68"] = Keys("three times " + FlapsDown + " set flaps 5 (UP, 1, 2, 5)"),
        ["a1-86"] = ReversersOff,
        ["a2-71"] = Reversers,
        ["a2-72"] = ReversersOff,
        ["a2-14"] = RadioStack,
        ["a2-18"] = RadioStack,
    };

    /// <summary>
    /// The FSX messages (file under messages, lower case, and variable) of the English texts above: the same in every
    /// language of FSX. The author's FSX DVD is Italian (5/12): its lesson texts are Italian, so the hints keyed on the English
    /// text never showed. <see cref="LoadMessages"/> reads the user's own messages and maps their texts to these.
    /// </summary>
    private static readonly Dictionary<string, string> EnglishById = new(StringComparer.OrdinalIgnoreCase)
    {
        ["atp/lesson 1.msg|s27"] = "Continue climbing. Press F6 twice to retract flaps to 1.",
        ["atp/lesson 1.msg|s32"] = "Set autobrakes to OFF.",
        ["atp/lesson 1.msg|s4"] = "You are flying: Set flaps to 5 by pressing F7 three times.",
        ["atp/lesson 1.msg|s5"] = "Set the autobrakes to RTO by clicking the switch.",
        ["atp/lesson 1.msg|s6"] = "Turn landing lights on by clicking the switch.",
        ["atp/lesson 1.msg|s70"] = "Lower the flaps to 15 by pressing F7 twice.",
        ["atp/lesson 1.msg|s75"] = "Press 'G' to lower the landing gear and maintain glideslope.",
        ["atp/lesson 1.msg|s78"] = "Set flaps to 30 by pressing f7 twice and maintain glideslope.",
        ["atp/lesson 1.msg|s84"] = "Press F2 to activate thrust reverses and come to a stop on the runway.",
        ["atp/lesson 2.msg|s21"] = "Watch the HSI for station reception, then start decent at 60 DME.",
        ["atp/lesson 2.msg|s23"] = "Descend to 8,000 at about 2,250 fpm and track the 255 inbound course.",
        ["atp/lesson 2.msg|s57"] = "Landing gear down, flaps to 30, slow to 150 knots, autobrakes to 3, arm the spoilers.",
        ["atp/lesson 2.msg|sPilotFlying"] = "You are flying: Maintain heading 255, 300 knots indicated, and 28,000 feet.",
        ["atp/lesson 3.msg|s10"] = "You are flying: Fly to the Olympia VOR then the Seattle VOR.",
        ["atp/lesson 3.msg|s11"] = "Slow to 250 knots and track inbound to the Seattle VOR.",
        ["atp/lesson 3.msg|s19"] = "Turn left and track the 326 degree course, descend to 2,200 feet, and slow to 200 knots.",
        ["comm/commercial checkride.msg|s10"] = "Use the GPS and proceed to Harvey Field (S43).",
        ["comm/commercial checkride.msg|s12"] = "Begin a high-speed decent to 1,500 feet. Do not exceed 22 inches of MP or 200 knots.",
        ["comm/commercial checkride.msg|s14"] = "Make left traffic for Runway 14 at Harvey.",
        ["comm/commercial checkride.msg|s15"] = "When ready, decend to 1,016 feet. Configure for and make a short field landing on Runway 14.",
        ["comm/commercial checkride.msg|s6"] = "Level out the airplane at 3,500 feet with the gear extended and attain 140 knots.",
        ["comm/lesson 1.msg|s3"] = "Click the Kneeboard (checkmark) icon on the panel.",
        ["comm/lesson 1.msg|s91"] = "Open the GPS and enter a direct course to Bremerton. Press CTRL+[ when done.",
        ["comm/lesson 1.msg|s91a"] = "Fly direct to Bremerton until further instructions.",
        ["comm/lesson 2.msg|s11"] = "Climb at 105 knots. At 2,000 feet, throttle back to 25 inches manifold pressure and 2,500 rpm.",
        ["comm/lesson 2.msg|s15"] = "Climb at 105 knots to 2,500 feet.",
        ["comm/lesson 2.msg|s17"] = "Turn left to heading 340 with 20 degrees of bank. Continue climbing to 3,500 feet.",
        ["comm/lesson 2.msg|s19"] = "Reduce the throttle to 19 inches and turn to heading 250.",
        ["comm/lesson 2.msg|s35"] = "Pull the throttle back to idle and set flaps to full. Maintain 110 knots.",
        ["comm/lesson 2.msg|s39"] = "Turn to final and slow to 97 knots.",
        ["comm/lesson 2.msg|s42"] = "Descend at 97 knots.",
        ["comm/lesson 3.msg|s11"] = "Open the GPS and locate the nearest airport.",
        ["comm/lesson 3.msg|s27"] = "Determine which runway parallels your current heading, and fly parallel to it.",
        ["instr/lesson 1.msg|s37"] = "Rod is flying: Press CTRL+RIGHT BRACKET (]) to skip the approach briefing.",
        ["instr/lesson 1.msg|s8"] = "Rod is flying: Follow along with your chart or press CTRL+] to skip the approach briefing.",
        ["instr/lesson 3.msg|s32"] = "Press ESC when you’re ready to end this lesson.",
        ["instr/rating checkride.msg|sTuneRadio"] = "Flight Simulator will control the aircraft: Tune your NAV1 radio to SEA VOR 116.80",
        ["priv/lesson 2.msg|sPreRetry"] = "Press CTRL+SEMICOLON (;) to fly again, or this lesson will end in",
        ["priv/lesson 2.msg|sPreRetry1"] = "Press CTRL+SEMICOLON (;) to fly again, or this lesson will end in",
        ["priv/lesson 4.msg|s20"] = "Reduce power to 1,500 rpm, press F7 to lower flaps to 10 degrees",
        ["priv/lesson 4.msg|s24"] = "Turn left to line up with Runway 19.",
        ["priv/lesson 4.msg|s28"] = "Check power at idle, and press the PERIOD (.) key for the brakes",
        ["priv/lesson 5.msg|s10"] = "Select item 1 to acknowledge your taxi clearance, then press CTRL+RIGHT BRACKET (]).",
        ["priv/lesson 5.msg|s11"] = "Taxi to the end of the runway... it's to the left.",
        ["priv/lesson 5.msg|s12"] = "Hold short of runway, tune tower, and request takeoff VFR. Then press CTRL+RIGHT BRACKET (]).",
        ["priv/lesson 5.msg|s12b"] = "When airspace changes, tune Seattle Approach on 120.10",
        ["priv/lesson 5.msg|s13"] = "Request Class B Airspace Transition when it becomes available, press CTRL+RIGHT BRACKET (]) when you are done.",
        ["priv/lesson 5.msg|s14"] = "Press 1 to acknowledge radar contact, then press CTRL+RIGHT BRACKET (]).",
        ["priv/lesson 5.msg|s32"] = "Choose the Nearest Airport List option. Select KPAE, then press CTRL+RIGHT BRACKET (]).",
        ["priv/lesson 5.msg|s33"] = "Listen to ATIS, then tune to Paine Tower.",
        ["priv/lesson 5.msg|s39"] = "You are flying: Follow ATC instructions and land on Runway 16L at KPAE.",
        ["priv/lesson 5.msg|s7"] = "Press the ACCENT (`) key to display the ATC window.",
        ["priv/lesson 5.msg|s8"] = "Press 2 to tune ATIS.",
        ["priv/lesson 5.msg|s8a"] = "Select item 1 to return to Renton Ground Control.",
        ["priv/lesson 5.msg|s9"] = "Select item 4 to request taxi - depart north, then press CTRL+RIGHT BRACKET (]).",
        ["student/lesson 1.msg|s25"] = "Rod is flying: Check the trim control below the heading indicator.",
        ["student/lesson 1.msg|s31"] = "Press the END key three times.",
        ["student/lesson 1.msg|s7"] = "Rod is flying: Verify NUM LOCK is on.",
        ["student/lesson 1.msg|s7a"] = "Rod is flying: Turn NUM LOCK off to fly without a joystick.",
        ["student/lesson 1.msg|s8"] = "Rod is flying: Briefly press and hold the Num Pad 4 key.",
        ["student/lesson 1.msg|s9"] = "Rod is flying: Release the Num Pad 4 key and press Num Pad 6.",
        ["student/lesson 3.msg|s42b"] = "Press F7 to extend the flaps to 10 degrees.",
        ["student/lesson 3.msg|s51"] = "Press F6 to retract flaps to 20 degrees.",
        ["student/lesson 3.msg|s52"] = "Press F6 to retract flaps to 10 degrees.",
        ["student/lesson 3.msg|s53"] = "Press F6 to retract the flaps fully; adjust the pitch for 75 knots.",
        ["student/lesson 4.msg|stemp2"] = "You are flying: Press ESC to end the lesson or CTRL+SEMICOLON (;) to restart it.",
        ["student/lesson 5.msg|s7"] = "With NUM LOCK on, press Num Pad 4 to look left then 6 to look right.",
        ["student/lesson 6.msg|sBrake"] = "Press the PERIOD (.) key or hold the joystick trigger to brake.",
        ["student/lesson 6.msg|sRodThrottled"] = "You are flying: Rod throttled back to 1,850 rpm for you.",
        ["student/lesson 6.msg|sSetThrottle"] = "Set the joystick throttle to 2,100 rpm.",
        ["student/lesson 7.msg|s15"] = "Press F7 to lower flaps. Maintain heading, and descend to 1,300 feet.",
        ["student/lesson 7.msg|sTuneRadio"] = "Tune your NAV1 radio to SEA VOR 116.80",
    };

    /// <summary>
    /// The FSX messages "Rod is flying: ..." (the airplane is Rod's, the pilot listens): the end-of-lesson summary leaves them
    /// out of Rod's last words, in every language of FSX (6/12: "Rod è ai comandi" in the Italian FSX).
    /// </summary>
    private static readonly HashSet<string> RodFlyingIds = new(StringComparer.OrdinalIgnoreCase) { "atp/lesson 1.msg|s59", "atp/lesson 1.msg|sNobodyFlying", "atp/lesson 2.msg|sImFlying", "atp/lesson 3.msg|sImFlying", "comm/lesson 1.msg|sNobodyFlying", "comm/lesson 2.msg|s1", "instr/lesson 1.msg|s37", "instr/lesson 1.msg|s40", "instr/lesson 1.msg|s8", "instr/lesson 1.msg|sImFlying", "instr/lesson 2.msg|sImFlying", "instr/lesson 3.msg|s9", "instr/lesson 3.msg|sImFlying", "priv/lesson 1.msg|s1", "priv/lesson 2.msg|sIFly", "priv/lesson 2.msg|sPleaseWait", "priv/lesson 3.msg|s1", "priv/lesson 4.msg|s1", "priv/lesson 5.msg|s1", "priv/lesson 5.msg|s1a", "priv/lesson 5.msg|sRod", "student/lesson 1.msg|s10", "student/lesson 1.msg|s25", "student/lesson 1.msg|s7", "student/lesson 1.msg|s7a", "student/lesson 1.msg|s8", "student/lesson 1.msg|s9", "student/lesson 1.msg|sDidntLevel", "student/lesson 1.msg|sImFlying", "student/lesson 2.msg|s1", "student/lesson 2.msg|s23", "student/lesson 2.msg|s25", "student/lesson 2.msg|s7", "student/lesson 2.msg|s8", "student/lesson 2.msg|s9", "student/lesson 2.msg|sImFlying", "student/lesson 3.msg|s1", "student/lesson 3.msg|s23", "student/lesson 3.msg|s33", "student/lesson 3.msg|s54", "student/lesson 4.msg|s16", "student/lesson 4.msg|sImFlying", "student/lesson 5.msg|s1", "student/lesson 6.msg|sDontFly", "student/lesson 6.msg|sImFlying", "student/lesson 7.msg|s1" };

    private static HashSet<string> _rodFlying = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A "Rod is flying" text of the user's FSX (or the English one).</summary>
    public static bool IsRodFlying(string text)
    {
        var t = Normalize(text);
        return t.StartsWith("Rod is flying", StringComparison.OrdinalIgnoreCase) || _rodFlying.Contains(t);
    }

    /// <summary>The user's lesson texts (normalized) and the English text of the same FSX message.</summary>
    private static Dictionary<string, string> _toEnglish = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string> _fromEnglish = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Read the lesson texts of the user's FSX (the messages folder of the local copy) and map those of the hinted messages to
    /// their English text, so the hints show whatever the language of FSX. Texts built at run time (a countdown appended)
    /// are matched by their start.
    /// </summary>
    public static void LoadMessages(string messagesFolder)
    {
        var to = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var rodFlying = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var from = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(messagesFolder))
            foreach (var file in Directory.EnumerateFiles(messagesFolder, "*.msg", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(messagesFolder, file).Replace('\\', '/').ToLowerInvariant();
                string text;
                try { text = RodMachado.Abl.AblSource.ReadFile(file); } catch (IOException) { continue; }
                foreach (System.Text.RegularExpressions.Match m in MessageLine.Matches(text))
                {
                    if (RodFlyingIds.Contains(rel + "|" + m.Groups[1].Value) && Normalize(m.Groups[2].Value) is { Length: > 0 } flying)
                        rodFlying.Add(flying);
                    if (EnglishById.TryGetValue(rel + "|" + m.Groups[1].Value, out var english))
                    {
                        var local = Normalize(m.Groups[2].Value);
                        if (local.Length == 0) continue;
                        to.TryAdd(local, english);
                        from.TryAdd(Normalize(english), local);
                    }
                }
            }
        _toEnglish = to;
        _rodFlying = rodFlying;
        _fromEnglish = from;
    }

    private static readonly System.Text.RegularExpressions.Regex MessageLine =
        new(@"^\s*(\w+)\s*=\s*""(.*)""\s*;", System.Text.RegularExpressions.RegexOptions.Multiline);

    /// <summary>The English FSX text of a lesson text of the user's FSX (the text itself when it is English or not hinted).</summary>
    private static string ToEnglish(string normalized)
    {
        if (_toEnglish.TryGetValue(normalized, out var english)) return english;
        // a countdown or a number appended at run time
        foreach (var (local, eng) in _toEnglish)
            if (normalized.StartsWith(local, StringComparison.OrdinalIgnoreCase) && ByPrefix.Any(p => eng.StartsWith(p.Prefix, StringComparison.OrdinalIgnoreCase)))
                return eng;
        return normalized;
    }

    /// <summary>A hinted English FSX text as the user's FSX writes it (for the differences tab), or the English text.</summary>
    public static string Localized(string english) => _fromEnglish.GetValueOrDefault(Normalize(english)) ?? english;

    private static readonly Dictionary<string, DateTime> Shown = new();
    private static readonly TimeSpan RepeatAfter = TimeSpan.FromMinutes(1);

    /// <summary>The hint for a lesson text, or null (also null if the same hint was shown in the last minute).</summary>
    public static string? ForText(string text)
    {
        var t = ToEnglish(Normalize(text));
        // ByClip holds lesson texts as well (ATP, Commercial, the instrument checkride): until 3/12 they were never shown
        // during the lesson, only in the differences tab
        return Resolve(Once(Lookup(t)
                    ?? ByPrefix.FirstOrDefault(p => t.StartsWith(p.Prefix, StringComparison.OrdinalIgnoreCase)).Hint));
    }

    /// <summary>The hint for a lesson text (FSX wording, or the start of a text built at run time) or a clip name; no repeat limit. For the "Differences with FSX" tab.</summary>
    public static string? Describe(string key)
    {
        var t = Normalize(key);
        return Resolve(Lookup(t)
            ?? ByPrefix.FirstOrDefault(p => t.StartsWith(p.Prefix, StringComparison.OrdinalIgnoreCase)).Hint);
    }

    /// <summary>Every key that has a hint: FSX texts, text prefixes and clip names.</summary>
    public static IEnumerable<string> AllKeys => ByText.Keys.Concat(ByPrefix.Select(p => p.Prefix)).Concat(ByClip.Keys);

    /// <summary>The hint for one of Rod's clips (file name without extension), or null.</summary>
    public static string? ForClip(string clip)
    {
        var name = Path.GetFileNameWithoutExtension(clip.Trim());
        return Resolve(Once((AircraftProfile.C172 == AircraftProfile.C172G1000 ? OnG1000.GetValueOrDefault(name) : null)
                            ?? ByClip.GetValueOrDefault(name)));
    }

    /// <summary>Forget the hints already shown (a new lesson starts).</summary>
    public static void Reset() { lock (Shown) Shown.Clear(); }

    private static string? Once(string? hint)
    {
        if (hint is null) return null;
        lock (Shown)
        {
            var now = DateTime.UtcNow;
            if (Shown.TryGetValue(hint, out var last) && now - last < RepeatAfter) return null;
            Shown[hint] = now;
            return hint;
        }
    }

    private static string Normalize(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
