using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>The logbook (step 6): day and night by the sun, instrument time, landings, airports, deleting.</summary>
public class LogbookTests
{
    [Fact]
    public void TheSunIsUpAtNoonAndDownAtMidnightInSeattle()
    {
        // 7 December, Seattle (UTC-8): noon local = 20:00 UTC, midnight local = 08:00 UTC
        Assert.InRange(SimClock.SunElevation(new DateTime(2026, 12, 7, 20, 10, 0, DateTimeKind.Utc), 47.5, -122.3), 15, 22);
        Assert.InRange(SimClock.SunElevation(new DateTime(2026, 12, 7, 8, 0, 0, DateTimeKind.Utc), 47.5, -122.3), -70, -60);
        Assert.False(SimClock.IsNight(new DateTime(2026, 12, 7, 20, 0, 0, DateTimeKind.Utc), 47.5, -122.3));
        Assert.True(SimClock.IsNight(new DateTime(2026, 12, 8, 2, 0, 0, DateTimeKind.Utc), 47.5, -122.3));     // 18:00 local
        Assert.False(SimClock.IsNight(new DateTime(2026, 12, 8, 0, 40, 0, DateTimeKind.Utc), 47.5, -122.3));   // 16:40, civil twilight
    }

    private static List<TrackPoint> Pattern(int seconds, Func<int, bool>? imc = null)
    {
        // on the ground 60 s, a circuit in the air, a bounce, on the ground 60 s
        var points = new List<TrackPoint>();
        for (var t = 0; t <= seconds; t += 2)
        {
            var ground = t < 60 || t > seconds - 60 || (t >= seconds - 120 && t < seconds - 118);
            points.Add(new TrackPoint(47.53 + t * 0.00001, -122.3, ground ? 20 : 1500, t, 0, ground ? 0 : 100, 20, ground, !ground && (imc?.Invoke(t) ?? false)));
        }
        return points;
    }

    [Fact]
    public void NightInstrumentTimeAndLandingsComeFromThePath()
    {
        var track = Pattern(3600, t => t is > 600 and < 1500);
        // starting at 17:30 local in Seattle in December: the first part in the evening twilight, then night
        var stats = FlightStats.Of(track, new DateTime(2026, 12, 8, 1, 30, 0, DateTimeKind.Utc));
        Assert.True(stats.Timed);
        Assert.Equal(1, stats.Landings);                       // the bounce of 2 s is not a landing
        Assert.InRange(stats.InstrumentSeconds, 880, 905);
        Assert.InRange(stats.NightSeconds, 2200, 3600);        // night after about 17:00 + civil twilight
        Assert.InRange(FlightStats.Of(track).NightSeconds, 0, 0);   // without the simulator's clock: day
        Assert.False(FlightStats.Of(track).Timed);
    }

    [Fact]
    public void ALessonGetsItsAirportsFromTheEndsOfItsPathAndDeleteRemovesFileAndLine()
    {
        var root = Path.Combine(Path.GetTempPath(), "rml-logbook-" + Guid.NewGuid().ToString("N"));
        var log = new FlightLog(Path.Combine(root, "flights"));
        var previous = FlightLog.NearestAirport;
        FlightLog.NearestAirport = (lat, lon) => lat < 47.54 ? "KBFI" : "KPAE";
        try
        {
            var track = Pattern(1200);
            var flight = new SavedFlight(FlightLog.CurrentFormat, "Private_Lesson01", "Private Pilot Lesson 1", new DateTime(2026, 12, 7, 10, 0, 0),
                new DateTime(2026, 12, 7, 10, 20, 0), "Normal", "completed", "Lesson completed", "", 1200, [], [], [], track,
                Aircraft: "Cessna Skyhawk", SimUtcStart: new DateTime(2026, 12, 7, 18, 0, 0, DateTimeKind.Utc));
            var id = log.Save(flight);
            var line = Assert.Single(log.Logbook.Entries);
            Assert.Equal("KBFI", line.Departure);
            Assert.Equal("KPAE", line.Arrival);
            Assert.Equal(1, line.Landings);
            Assert.Equal("Cessna Skyhawk", line.Aircraft);
            Assert.Equal(0, line.Stats!.NightSeconds);          // 10:00 local: day

            Assert.True(log.Delete(id));
            Assert.Empty(log.Logbook.Entries);
            Assert.Empty(log.List());
            Assert.Equal(0, log.ImportIntoLogbook());           // nothing comes back at the next start
            Assert.False(log.Delete(id));
        }
        finally
        {
            FlightLog.NearestAirport = previous;
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
