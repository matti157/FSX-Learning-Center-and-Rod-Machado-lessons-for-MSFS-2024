namespace RodMachado.Lessons;

/// <summary>Simulator values read by the lesson scripts, in the units the FSX scripts expect.</summary>
public enum LessonVar
{
    SimTimeSeconds,         // simulation clock (stops while paused)
    IndicatedAirspeedKnots,
    IndicatedAltitudeFeet,
    AltitudeAglFeet,
    VerticalSpeedFpm,
    PitchDegrees,           // nose up positive (FSX lessons)
    BankDegrees,            // right bank positive, left negative (FSX lessons)
    HeadingTrueDegrees,
    TrackTrueDegrees,
    MagneticVariationDegrees, // east positive: magnetic = true - variation
    Latitude,
    Longitude,
    OnGround,
    StallWarning,
    Crashed,
    EngineRpm,
    ManifoldPressureInHg,
    N1Percent,
    Throttle,               // 0..1
    Mixture,                // 0..1
    Propeller,              // 0..1
    CowlFlaps,              // 0..1
    FlapsHandleIndex,       // 0, 1, 2, 3 (C172 notches)
    ElevatorTrim,           // -1..1
    ParkingBrake,
    GearHandle,
    LandingLights,
    MarkerBeacon,           // 0 none, 1 outer, 2 middle, 3 inner
    Nav1Frequency, Nav1Obs, Nav1Dme, Nav1ToFrom, Nav1RadialError, Nav1GlideSlopeError,
    Nav1Cdi,                // needle -127..127, positive = course to the right (aircraft left of course)
    Nav1HasLocalizer, Nav1HasNav, Nav1HasGlideSlope,
    Nav1LocalizerCourse,    // degrees magnetic
    Nav2Frequency, Nav2Obs, Nav2Dme, Nav2ToFrom, Nav2RadialError, Nav2GlideSlopeError,
    AdfFrequency,           // kHz
    AdfBearing,             // relative bearing, degrees
    Com1Frequency,          // MHz
    TransponderCode,        // e.g. 1200
    ApMaster, ApHeadingLock, ApHeadingBug, ApAltitudeLock, ApAltitudeTarget, ApVerticalSpeedHold, ApVerticalSpeedTarget,
    ApNav1Lock, ApApproachHold, ApGlideSlopeHold, ApWingLeveler, GpsDrivesNav1,
    /// <summary>Cockpit switches used in place of the FSX keys Ctrl+[ (taxi light) and Ctrl+] (pitot heat).</summary>
    TaxiLight, PitotHeat,
    /// <summary>GNS 530 CDI on GPS (L:AS530_CDI_Source_1): the MSFS 2024 GNS keeps its own CDI source.</summary>
    Gns530CdiGps,
    /// <summary>GNS 430 (NAV2) CDI on GPS (L:AS430_CDI_Source_1): drives the VOR 2 indicator.</summary>
    Gns430CdiGps,
    /// <summary>NAV1/NAV2 station has DME (diagnostics: the scripts use VHFNAV1.DMEDistance).</summary>
    Nav1HasDme, Nav2HasDme,
    /// <summary>Second engine (Baron, 737): read through <see cref="ILessonSim.ReadEngine"/> with engine index 1.</summary>
    Engine2Rpm, Engine2ManifoldPressureInHg, Engine2N1Percent, Throttle2, Mixture2, Propeller2, CowlFlaps2,
    /// <summary>NAV1 standby frequency, MHz (ATP 2-3: VHFNAV1.StandbyFrequency).</summary>
    Nav1StandbyFrequency,
    /// <summary>MSFS engine failure (ENG FAILED:1 / :2), 1 = failed: the real failure that replaces FSX's mixture cut-off.</summary>
    EngineFailed, Engine2Failed,
    /// <summary>Ambient wind (AMBIENT WIND VELOCITY knots, AMBIENT WIND DIRECTION degrees true): log only.</summary>
    WindKnots, WindDirectionTrue,
    /// <summary>AUTO BRAKE SWITCH CB (FSX/MSFS: 0 RTO, 1 OFF, 2..5 = 1, 2, 3, MAX; to verify on the 737 MAX).</summary>
    AutobrakeSwitch,
    /// <summary>Autopilot modes of the Baron/737 lessons.</summary>
    ApFlightDirector, ApAutothrottleArmed, ApAirspeedHold, ApAirspeedTarget,
    /// <summary>Elevator surface position, -1..1 (log only: how hard the pilot pulls at the takeoff).</summary>
    ElevatorPosition,
    /// <summary>Total weight, pounds (log only).</summary>
    TotalWeightLb,
    /// <summary>Elevator (stabilizer) trim position in degrees, nose-up positive (log only).</summary>
    ElevatorTrimDegrees,
    /// <summary>Centre of gravity, 0..1 of the MAC; angle of attack, degrees; speedbrake handle 0..1; trailing-edge flaps (left), percent (log only).</summary>
    CgPercent, AngleOfAttackDegrees, SpoilersHandle, FlapsLeftPercent,
    /// <summary>MSFS camera state: 2..10 the views of a flight (2 cockpit, 3 external, 4 drone…), 16 the ready-to-fly
    /// screen, 29..35 menus and pause, 31 loading (flowwatch 22/11); 0 = not read yet.</summary>
    CameraState,
    /// <summary>NAV2 receives its station (NAV HAS NAV:2).</summary>
    Nav2HasNav,
    /// <summary>Ready-to-fly clicks counted by the bridge (L:RML_READY, +1 at every END_BRIEFING).</summary>
    ReadyToFlyClicks,
    /// <summary>MSFS "SimStop" system events counted by the simulator layer: the flight ended (back to the main menu,
    /// or another flight loading). The pause menu does not stop the simulation (flowwatch 23/11 19:51).</summary>
    SimStops,
    /// <summary>The simulator's UTC clock (ZULU TIME seconds of the day, ZULU DAY OF YEAR, ZULU YEAR) and the
    /// weather around the aircraft (AMBIENT IN CLOUD, AMBIENT VISIBILITY metres): day, night and instrument time of the
    /// logbook (step 6).</summary>
    ZuluSeconds, ZuluDayOfYear, ZuluYear, InCloud, VisibilityMeters,
}

/// <summary>Simulator commands issued by the lesson runtime (raw: the FSX autopilot model is emulated by <see cref="LessonAutopilot"/>).</summary>
public enum LessonCommand
{
    Nav1Frequency, Nav2Frequency, Nav1Obs, Nav2Obs, AdfFrequency, Com1Frequency, TransponderCode,
    Throttle, Mixture, Propeller, CowlFlaps, ElevatorTrim,
    ApMaster, ApHeadingBug, ApHeadingHold, ApAltitudeTarget, ApAltitudeHold, ApVerticalSpeedTarget, ApVerticalSpeedHold,
    ApWingLeveler,
    /// <summary>Aileron position from the app (single-axis autopilot): -1..1, right roll positive.</summary>
    AileronAxis,
    /// <summary>Presses a KAP140 button (input event): value 1 = NAV, 2 = APR.</summary>
    Kap140Button,
    /// <summary>Sets the GNS 530 CDI source: value 0 = VLOC (NAV1 drives the CDI and the autopilot), 1 = GPS.</summary>
    GpsDrivesNav1,
    /// <summary>Parking brake: value 1 = set, 0 = released (sent only if the brake is not already in that state).</summary>
    ParkingBrake,
    /// <summary>Simulator pause: value 1 = pause (end of the lesson, command center), 0 = resume.</summary>
    SimPause,
    /// <summary>Opens (1) or closes (0) the Rod Machado toolbar panel (bridge L:RML_PANEL).</summary>
    ShowPanel,
    /// <summary>NAV1 standby frequency, MHz.</summary>
    Nav1StandbyFrequency,
    /// <summary>NAV and APR modes with K: events (GFC 700, 737 MCP; the KAP140 uses <see cref="Kap140Button"/>).</summary>
    ApNavHold, ApApproachHold,
    /// <summary>737: flight director on/off, autothrottle arm, speed target (knots) and speed hold.</summary>
    ApFlightDirector, ApAutothrottleArm, ApAirspeedTarget, ApAirspeedHold,
    /// <summary>
    /// The pilot's throttle hardware (axes and keys) ignored while the script holds the throttle: value 1 = locked, 0 =
    /// free (bridge, FilterInputKeyAction; the instructor's own throttle commands still work).
    /// </summary>
    PilotThrottleLock,
    /// <summary>Screen fade: 1 = to black, 0 = back (around the Restart).</summary>
    ScreenFade,
    /// <summary>
    /// Engine failure through <see cref="ILessonSim.CommandEngine"/>: 1 = the engine fails, 0 = repaired. The MSFS event is
    /// a toggle (TOGGLE_ENGINEn_FAILURE): the simulator layer sends it only when ENG FAILED differs.
    /// </summary>
    EngineFailure,
}

/// <summary>Everything the lesson runtime needs from the simulator. Implemented over SimConnect in RodMachado.Msfs.</summary>
public interface ILessonSim
{
    /// <summary>Latest value (the runtime reads a consistent snapshot once per frame).</summary>
    double Read(LessonVar variable);

    void Command(LessonCommand command, double value);

    /// <summary>Plays one of Rod's clips (FSX file name without folder and extension, e.g. "P1-1").</summary>
    void PlayClip(string clip);

    /// <summary>Stops the clip Rod is saying (FSX AdvanceSoundQueue / PlaySound("")). Default: nothing (test simulators).</summary>
    void StopClip() { }

    /// <summary>On-screen text; level 0 normal, 1 warning, 2 error. Empty text clears.</summary>
    void ShowText(string text, int level);

    /// <summary>Highlights (or releases) a cockpit instrument by its FSX gauge name.</summary>
    void Highlight(string gauge, bool on);

    /// <summary>The script ended the lesson (fltThisFlight.End): doneFlag &gt; 0 means a certificate in FSX.</summary>
    void LessonEnded(int doneFlag);

    /// <summary>The aircraft of the lesson (C172 Classic unless the lesson says otherwise).</summary>
    AircraftProfile Profile => AircraftProfile.C172Classic;

    /// <summary>An engine value (<see cref="LessonVar.EngineRpm"/>, <see cref="LessonVar.Throttle"/>...) of engine
    /// <paramref name="engine"/> (0-based, as acMe.Engine(n) in the scripts).</summary>
    double ReadEngine(LessonVar variable, int engine) => Read(engine <= 0 ? variable : EngineVars.Second(variable));

    /// <summary>A lever command (<see cref="LessonCommand.Throttle"/>, Mixture, Propeller, CowlFlaps) for one engine (0-based).</summary>
    void CommandEngine(LessonCommand command, int engine, double value) { if (engine <= 0) Command(command, value); }
}

/// <summary>Engine-1 variables and their engine-2 counterparts.</summary>
public static class EngineVars
{
    public static LessonVar Second(LessonVar engineOne) => engineOne switch
    {
        LessonVar.EngineRpm => LessonVar.Engine2Rpm,
        LessonVar.ManifoldPressureInHg => LessonVar.Engine2ManifoldPressureInHg,
        LessonVar.N1Percent => LessonVar.Engine2N1Percent,
        LessonVar.Throttle => LessonVar.Throttle2,
        LessonVar.Mixture => LessonVar.Mixture2,
        LessonVar.Propeller => LessonVar.Propeller2,
        LessonVar.CowlFlaps => LessonVar.CowlFlaps2,
        LessonVar.EngineFailed => LessonVar.Engine2Failed,
        _ => engineOne,
    };
}
