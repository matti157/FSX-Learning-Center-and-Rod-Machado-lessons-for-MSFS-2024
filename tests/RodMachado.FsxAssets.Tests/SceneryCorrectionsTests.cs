using RodMachado.FsxAssets.Activities;
using RodMachado.FsxAssets.Patches;

namespace RodMachado.FsxAssets.Tests;

public class SceneryCorrectionsTests
{
    [Fact]
    public void ShiftsBremertonCoordinatesOnly()
    {
        const string script = "nPoint[0,LAT] = 47.49979;\nnPoint[0,LON] = -122.7554;\nif ( nLon >= -122.73 and x) then\nKRNTLat = 47.6;\nVHFNAV1.Frequency = 111.10;\nnPitchTarget = 10.5;";
        var (text, count) = SceneryCorrections.ShiftKpwtScript(script);
        Assert.Equal(3, count);
        Assert.Contains("nPoint[0,LAT] = 47.497290;", text);
        Assert.Contains("nPoint[0,LON] = -122.757780;", text);
        Assert.Contains("nLon >= -122.732380 and", text);
        Assert.Contains("KRNTLat = 47.6;", text);
        Assert.Contains("111.10", text);
        Assert.True(SceneryCorrections.IsKpwtLesson("student/lesson 7.flt"));
        Assert.False(SceneryCorrections.IsKpwtLesson("priv/lesson 1.flt"));
    }

    [Fact]
    public void CoordinatesRoundTrip()
    {
        var lat = ActivityFlightBuilder.ParseCoordinate("N047° 29' 25.0000\"")!.Value;
        Assert.Equal(47.490278, lat, 5);
        Assert.Equal(-122.764810, ActivityFlightBuilder.ParseCoordinate(ActivityFlightBuilder.FormatCoordinate(-122.76481, false))!.Value, 6);
        Assert.StartsWith("W122° 45' ", ActivityFlightBuilder.FormatCoordinate(-122.76481, false));
    }
}
