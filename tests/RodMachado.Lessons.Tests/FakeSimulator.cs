using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>In-memory simulator used to test lesson logic without MSFS.</summary>
public sealed class FakeSimulator : ISimulator
{
    public SimState State { get; set; } = new(
        IndicatedAirspeedKnots: 100, PressureAltitudeFeet: 4500, AltitudeAglFeet: 3500,
        VerticalSpeedFpm: 0, PitchDegrees: 0, BankDegrees: 0, HeadingMagneticDegrees: 200,
        EngineRpm: 2300, ThrottlePercent: 75, OnGround: false, StallWarning: false);

    public List<(string Text, string? Sound)> Dialogs { get; } = [];
    public bool AutopilotMaster { get; private set; }
    public double? HeldThrottle { get; private set; }

    public SimState ReadState() => State;
    public void Say(string text, string? soundFile) => Dialogs.Add((text, soundFile));
    public void HighlightInstrument(string instrumentId, TimeSpan duration) { }
    public void SetAutopilotMaster(bool engaged) => AutopilotMaster = engaged;
    public void HoldThrottle(double? leverPosition) => HeldThrottle = leverPosition;
}

public class FakeSimulatorTests
{
    [Fact]
    public void RecordsInstructorDialogs()
    {
        var sim = new FakeSimulator();

        sim.Say("Fly straight and level.", "p1-23.wav");

        Assert.Single(sim.Dialogs);
        Assert.Equal("p1-23.wav", sim.Dialogs[0].Sound);
    }
}
