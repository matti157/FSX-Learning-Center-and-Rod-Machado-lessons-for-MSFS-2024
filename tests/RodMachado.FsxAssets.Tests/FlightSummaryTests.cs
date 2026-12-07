using RodMachado.FsxAssets;
using RodMachado.Lessons;

namespace RodMachado.FsxAssets.Tests;

/// <summary>Step 9: the printable summary of a flight.</summary>
public class FlightSummaryTests
{
    private static SavedFlight Flight(int rodLines) =>
        new(2, "Private_Lesson01", "Private Pilot Lesson 1: Stalls", new DateTime(2026, 12, 7, 18, 30, 0), new DateTime(2026, 12, 7, 19, 0, 0),
            "Normal", "completed", "Completed", "Well done.", 1800,
            Enumerable.Range(0, rodLines).Select(i => $"Line {i}: keep the ball centred with the rudder while you pull the yoke back slowly toward the stall.").ToList(),
            [new WarningCount("Watch your altitude", 2)], [],
            Enumerable.Range(0, 200).Select(i => new TrackPoint(47.5 + Math.Sin(i / 20.0) * 0.05, -122.3 + i * 0.001, 1000 + i * 10, i * 2, 0, 90, 20, i < 5)).ToList(),
            FlightKinds.Lesson, "Cessna Skyhawk");

    private static int Pages(byte[] pdf) =>
        System.Text.RegularExpressions.Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/Type\s*/Page\b").Count;

    [Fact]
    public void APdfWithTheFlightAndMorePagesWhenRodSaysALot()
    {
        var map = new MapData { Airports = [new MapAirport("KPWT", "Bremerton", 47.49, -122.76, [])] };
        var shortOne = FlightSummary.Render(Flight(3), null, "Jane Doe", map);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(shortOne, 0, 4));
        Assert.Equal(1, Pages(shortOne));
        Assert.True(Pages(FlightSummary.Render(Flight(120), null, null, null)) >= 3);
    }
}
