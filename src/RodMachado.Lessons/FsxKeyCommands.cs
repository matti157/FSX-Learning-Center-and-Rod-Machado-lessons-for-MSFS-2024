namespace RodMachado.Lessons;

/// <summary>
/// Key Commands FSX -> MSFS (step 4, 7/12), at the top of FSX Learning: the FSX keys Rod and the Learning Center
/// talk about, with the MSFS 2024 control that does the same. The MSFS column names the control as in Options > Controls,
/// in the language of the simulator when it can be read (<see cref="LessonHints.CommandName"/>), never a key: in MSFS every
/// pilot has his own bindings. The FSX keys are those of the FSX kneeboard (default keyboard).
/// </summary>
public static class FsxKeyCommands
{
    /// <summary>A control of MSFS: its localization key ("INPUT.KEY_FLAPS_INCR") and its English name.</summary>
    public sealed record Control(string Key, string English);

    public sealed record Row(string Group, string Function, string FsxKeys, IReadOnlyList<Control> Msfs, string? Note = null, bool Lessons = false);

    private static Control C(string key, string english) => new("INPUT.KEY_" + key, english);
    private static Row R(string group, string function, string fsx, params Control[] msfs) => new(group, function, fsx, msfs);
    private static Row L(string group, string function, string fsx, params Control[] msfs) => new(group, function, fsx, msfs, Lessons: true);

    public static readonly IReadOnlyList<Row> All =
    [
        new("Lessons", "Answer Rod, go on", "CTRL+[", [], "Ctrl+[ button in Commands (the instructor listens to it, not MSFS)", true),
        new("Lessons", "Skip Rod's sentence; skip the briefing, take the controls", "CTRL+]", [], "Ctrl+] button in Commands, or Skip Rod's sentence in Messages", true),

        L("Simulator", "Pause", "P or BREAK", C("PAUSE_TOGGLE", "TOGGLE PAUSE")),
        R("Simulator", "Reset current flight", "CTRL+;", C("SITUATION_RESET", "SITUATION RESET")) with { Note = "In a lesson, Restart in Commands" },
        R("Simulator", "Save flight", ";", C("SITUATION_SAVE", "SITUATION SAVE")),
        R("Simulator", "Time compression", "R, then + or -", C("SIM_RATE_INCR", "INCREASE SIM RATE"), C("SIM_RATE_DECR", "DECREASE SIM RATE")),
        R("Simulator", "ATC window", "` or SCROLL LOCK", C("ATC", "DISPLAY ATC")),
        R("Simulator", "Kneeboard", "SHIFT+F10", C("KNEEBOARD_TOGGLE", "KNEEBOARD TOGGLE")),
        R("Simulator", "Sound on/off", "Q", C("SOUND_TOGGLE", "SOUND TOGGLE")),
        R("Simulator", "Screenshot", "V", C("CAPTURE_SCREENSHOT", "CAPTURE SCREENSHOT")),
        R("Simulator", "Fuel truck", "SHIFT+F", C("REQUEST_FUEL", "REQUEST FUEL")),
        R("Simulator", "Jetway", "CTRL+J", C("TOGGLE_JETWAY", "TOGGLE JETWAY")),
        R("Simulator", "Slew mode", "Y", C("SLEW_TOGGLE", "TOGGLE SLEW MODE")),

        R("Flight controls", "Bank left / right", "Num Pad 4 / 6", C("AILERON_LEFT", "AILERON LEFT (ROLL LEFT)"), C("AILERON_RIGHT", "AILERON RIGHT (ROLL RIGHT)")),
        R("Flight controls", "Pitch down / up", "Num Pad 8 / 2", C("PITCH_DOWN", "ELEVATOR DOWN (PITCH DOWN)"), C("PITCH_UP", "ELEVATOR UP (PITCH UP)")),
        R("Flight controls", "Rudder left / right", "Num Pad 0 / ENTER", C("YAW_LEFT", "RUDDER LEFT (YAW LEFT)"), C("YAW_RIGHT", "RUDDER RIGHT (YAW RIGHT)")),
        R("Flight controls", "Center ailerons and rudder", "Num Pad 5", C("CENTER_AILER_RUDDER", "CENTER AILER RUDDER")),
        L("Flight controls", "Elevator trim down / up", "Num Pad 7 / 1", C("TRIM_DOWN", "ELEVATOR TRIM DOWN (NOSE DOWN)"), C("TRIM_UP", "ELEVATOR TRIM UP (NOSE UP)")),
        R("Flight controls", "Aileron trim left / right", "CTRL+Num Pad 4 / 6", C("AILERON_TRIM_LEFT", "AILERON TRIM LEFT"), C("AILERON_TRIM_RIGHT", "AILERON TRIM RIGHT")),
        R("Flight controls", "Rudder trim left / right", "CTRL+Num Pad 0 / ENTER", C("RUDDER_TRIM_LEFT", "RUDDER TRIM LEFT"), C("RUDDER_TRIM_RIGHT", "RUDDER TRIM RIGHT")),
        R("Flight controls", "Flaps up fully", "F5", C("FLAPS_RETRACT", "RETRACT FLAPS")),
        L("Flight controls", "Flaps up one notch", "F6", C("FLAPS_DECR", "DECREASE FLAPS")),
        L("Flight controls", "Flaps down one notch", "F7", C("FLAPS_INCR", "INCREASE FLAPS")),
        R("Flight controls", "Flaps down fully", "F8", C("FLAPS_EXTEND", "EXTEND FLAPS")),
        R("Flight controls", "Spoilers extend / retract", "/", C("SPOILERS_TOGGLE", "TOGGLE SPOILERS")),
        L("Flight controls", "Arm spoilers", "SHIFT+/", C("SPOILERS_ARM_TOGGLE", "TOGGLE ARM SPOILERS")),

        L("Engines", "Throttle cut", "F1", C("THROTTLE_CUT", "THROTTLE CUT")),
        L("Engines", "Throttle decrease", "F2 or Num Pad 3", C("THROTTLE_DECR", "DECREASE THROTTLE")),
        L("Engines", "Throttle increase", "F3 or Num Pad 9", C("THROTTLE_INCR", "INCREASE THROTTLE")),
        L("Engines", "Throttle full", "F4", C("THROTTLE_FULL", "THROTTLE FULL")),
        L("Engines", "Reverse thrust", "F2 (hold)", C("THROTTLE_REVERSE_THRUST_HOLD", "HOLD THROTTLE REVERSE THRUST")),
        R("Engines", "Propeller low RPM", "CTRL+F1", C("PROP_PITCH_LO", "SET LO PROPELLER PITCH")),
        R("Engines", "Propeller decrease / increase RPM", "CTRL+F2 / CTRL+F3", C("PROP_PITCH_DECR_SMALL", "DECREASE PROPELLER PITCH (SLOW)"), C("PROP_PITCH_INCR", "INCREASE PROPELLER PITCH")),
        R("Engines", "Propeller high RPM", "CTRL+F4", C("PROP_PITCH_HI", "SET HI PROPELLER PITCH")),
        R("Engines", "Mixture idle cutoff", "CTRL+SHIFT+F1", C("MIXTURE_LEAN", "SET MIXTURE LEAN")),
        R("Engines", "Mixture lean / enrich", "CTRL+SHIFT+F2 / F3", C("MIXTURE_DEC", "DECREASE MIXTURE"), C("MIXTURE_INCR", "INCREASE MIXTURE")),
        R("Engines", "Mixture full rich", "CTRL+SHIFT+F4", C("MIXTURE_RICH", "SET MIXTURE RICH")),
        R("Engines", "Carburetor heat / engine anti-ice", "H", C("ANTI_ICE_TOGGLE", "TOGGLE ANTI ICE")),
        R("Engines", "Magnetos", "M, then + or -", C("MAGNETO_INCR", "INCREASE MAGNETO"), C("MAGNETO_DECR", "DECREASE MAGNETO")),
        R("Engines", "Master battery and alternator", "SHIFT+M", C("TOGGLE_MASTER_BATTERY_ALTERNATOR", "TOGGLE MASTER BATTERY AND ALTERNATOR")),
        R("Engines", "Engine autostart", "CTRL+E", C("ENGINE_AUTOSTART", "AUTO START ENGINE")),
        R("Engines", "Select engine", "E + engine number", C("ENGINE", "SELECT ENGINE")),

        L("Aircraft", "Brakes", ". (period)", C("BRAKES", "BRAKES")),
        R("Aircraft", "Left / right brake", "Num Pad + / -", C("BRAKE_LEFT", "LEFT BRAKE"), C("BRAKE_RIGHT", "RIGHT BRAKE")),
        L("Aircraft", "Parking brake", "CTRL+. (period)", C("PARKING_BRAKE", "TOGGLE PARKING BRAKES")),
        L("Aircraft", "Landing gear up / down", "G", C("GEARS_TOGGLE", "TOGGLE LANDING GEAR"), C("GEAR_UP", "GEAR UP"), C("GEAR_DOWN", "GEAR DOWN")),
        R("Aircraft", "Landing gear, extend manually", "CTRL+G", C("GEAR_PUMP", "GEAR PUMP")),
        R("Aircraft", "Tail wheel lock", "SHIFT+G", C("TOGGLE_TAILWHEEL_LOCK", "TOGGLE TAIL WHEEL LOCK")),
        R("Aircraft", "Pushback", "SHIFT+P", C("PUSHBACK_SET", "TOGGLE PUSHBACK")),
        R("Aircraft", "Cowl flaps open / close", "CTRL+SHIFT+V / C", C("INC_COWL_FLAPS", "INCREASE COWL FLAP"), C("DEC_COWL_FLAPS", "DECREASE COWL FLAP")),

        R("Lights", "All lights", "L", C("ALL_LIGHTS_TOGGLE", "TOGGLE LIGHTS")),
        R("Lights", "Strobe lights", "O", C("STROBES_TOGGLE", "TOGGLE STROBES")),
        R("Lights", "Panel lights", "SHIFT+L", C("PANEL_LIGHTS_TOGGLE", "PANEL LIGHTS TOGGLE")),
        L("Lights", "Landing lights", "CTRL+L", C("LANDING_LIGHTS_TOGGLE", "TOGGLE LANDING LIGHTS")),

        R("Radios", "VOR 1 / VOR 2 ident", "CTRL+1 / CTRL+2", C("RADIO_VOR1_IDENT_TOGGLE", "TOGGLE VOR 1 IDENTIFIER"), C("RADIO_VOR2_IDENT_TOGGLE", "TOGGLE VOR 2 IDENTIFIER")),
        R("Radios", "Marker beacon sound", "CTRL+3", C("MARKER_SOUND_TOGGLE", "TOGGLE MARKER SOUND")),
        R("Radios", "DME ident", "CTRL+4", C("RADIO_DME1_IDENT_TOGGLE", "TOGGLE DME 1 IDENTIFIER")),
        R("Radios", "ADF ident", "CTRL+5", C("RADIO_ADF_IDENT_TOGGLE", "TOGGLE ADF IDENTIFIER")),
        R("Radios", "Swap standby frequency", "X", C("COM1_RADIO_SWAP", "COM1 SWAP"), C("NAV1_RADIO_SWAP", "NAV1 SWAP")),
        R("Radios", "Select COM / NAV radio", "C / N", C("COM_RADIO", "COM RADIO"), C("NAV_RADIO", "NAV RADIO")),
        R("Radios", "OBS (course of VOR 1)", "SHIFT+V, then + or -", C("VOR1_OBI_INC", "INCREASE VOR1 OBS"), C("VOR1_OBI_DEC", "DECREASE VOR1 OBS")),
        R("Radios", "Select ADF / DME / transponder", "CTRL+SHIFT+A / F / T", C("ADF", "ADF"), C("DME_SELECT", "SELECT DME"), C("XPNDR", "TRANSPONDER")),

        L("Autopilot", "Autopilot master", "Z", C("AP_MASTER", "TOGGLE AUTOPILOT MASTER")),
        R("Autopilot", "Flight director", "CTRL+F", C("TOGGLE_FLIGHT_DIRECTOR", "TOGGLE FLIGHT DIRECTOR")),
        R("Autopilot", "Wing leveler", "CTRL+V", C("AP_WING_LEVELER", "TOGGLE AUTOPILOT WING LEVELER")),
        R("Autopilot", "Yaw damper", "CTRL+D", C("YAW_DAMPER_TOGGLE", "TOGGLE YAW DAMPER")),
        L("Autopilot", "Altitude hold", "CTRL+Z", C("AP_ALT_HOLD", "TOGGLE AUTOPILOT ALTITUDE HOLD")),
        R("Autopilot", "Altitude bug", "CTRL+SHIFT+Z, then + or -", C("AP_ALT_VAR_INC", "INCREASE AUTOPILOT REFERENCE ALTITUDE"), C("AP_ALT_VAR_DEC", "DECREASE AUTOPILOT REFERENCE ALTITUDE")),
        L("Autopilot", "Heading hold", "CTRL+H", C("AP_HDG_HOLD", "TOGGLE AUTOPILOT HEADING HOLD")),
        R("Autopilot", "Heading bug", "CTRL+SHIFT+H, then + or -", C("HEADING_BUG_INC", "INCREASE HEADING BUG"), C("HEADING_BUG_DEC", "DECREASE HEADING BUG")),
        R("Autopilot", "Airspeed hold", "CTRL+R", C("AP_AIRSPEED_HOLD", "AUTOPILOT AIRSPEED HOLD")),
        R("Autopilot", "Mach hold", "CTRL+M", C("AP_MACH_HOLD", "TOGGLE AUTOPILOT MACH HOLD")),
        R("Autopilot", "Autothrottle arm", "SHIFT+R", C("AUTO_THROTTLE_ARM", "ARM AUTO THROTTLE")),
        R("Autopilot", "Autothrottle TO/GA", "CTRL+SHIFT+G", C("AUTO_THROTTLE_TO_GA", "AUTO THROTTLE TO GA")),
        L("Autopilot", "NAV 1 hold", "CTRL+N", C("AP_NAV1_HOLD", "AUTOPILOT NAV1 HOLD")),
        L("Autopilot", "Approach mode", "CTRL+A", C("AP_APR_HOLD", "TOGGLE AUTOPILOT APPROACH HOLD")),
        R("Autopilot", "Back course mode", "CTRL+B", C("AP_BC_HOLD", "TOGGLE AUTOPILOT BACKCOURSE HOLD")),
        R("Autopilot", "Localizer hold", "CTRL+O", C("AP_LOC_HOLD", "TOGGLE AUTOPILOT LOCALIZER HOLD")),
        R("Autopilot", "Attitude hold", "CTRL+T", C("AP_ATT_HOLD", "TOGGLE AUTOPILOT ATTITUDE HOLD")),

        R("Instruments", "Heading indicator, align with the compass", "D", C("HEADING_GYRO_SET", "SET HEADING INDICATOR")),
        R("Instruments", "Altimeter setting", "B", C("BAROMETRIC", "SET ALTIMETER")),
        R("Instruments", "Pitot heat", "SHIFT+H", C("PITOT_HEAT_TOGGLE", "TOGGLE PITOT HEAT")),

        R("Views", "Cockpit view", "F9 / F10", C("VIEW_COCKPIT_FORWARD", "VIEW COCKPIT FORWARD")),
        R("Views", "External view", "F11 / S", C("CHASE_VIEW_TOGGLE", "CHASE VIEW TOGGLE")),
        R("Views", "Next instrument view (2-D panels)", "W / SHIFT+1..9", C("COCKPIT_CYCLE", "NEXT INSTRUMENT VIEW")),
        R("Views", "Zoom in / out", "= / -", C("ZOOM_IN", "ZOOM IN"), C("ZOOM_OUT", "ZOOM OUT")),
        R("Views", "Look around with the mouse", "hold SPACEBAR", C("COCKPIT_MODE_HOLD", "TOGGLE COCKPIT VIEW FREELOOK (HOLD)")),
        R("Views", "Reset the view", "SHIFT+Num Pad DEL", C("VIEW_RESET", "VIEW RESET")),
    ];
}
