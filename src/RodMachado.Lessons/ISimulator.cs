namespace RodMachado.Lessons;

/// <summary>
/// Snapshot of the aircraft state read once per frame, mirroring what
/// FSX's stdHousekeeping.abl collected (nIASNow, nPitch, nRoll, nYaw, ...).
/// </summary>
public sealed record SimState(
    double IndicatedAirspeedKnots,
    double PressureAltitudeFeet,
    double AltitudeAglFeet,
    double VerticalSpeedFpm,
    double PitchDegrees,
    double BankDegrees,
    double HeadingMagneticDegrees,
    double EngineRpm,
    double ThrottlePercent,
    bool OnGround,
    bool StallWarning);

/// <summary>
/// Everything the lesson runtime needs from the simulator.
/// Implemented over SimConnect in RodMachado.Msfs; a fake implementation
/// lets the lesson logic be unit-tested without MSFS running.
/// </summary>
public interface ISimulator
{
    /// <summary>Reads the current aircraft state.</summary>
    SimState ReadState();

    /// <summary>Shows the instructor's text and plays a voice clip (MSFS DialogAction).</summary>
    void Say(string text, string? soundFile);

    /// <summary>Highlights a cockpit instrument (MSFS FocusInstrumentAction), FSX GaugeDisplay "Hilight".</summary>
    void HighlightInstrument(string instrumentId, TimeSpan duration);

    /// <summary>Engages or releases the autopilot, as FSX lessons did with AP.Master.</summary>
    void SetAutopilotMaster(bool engaged);

    /// <summary>Holds the throttle at a fixed lever position (0..1), or releases it when null.</summary>
    void HoldThrottle(double? leverPosition);
}
