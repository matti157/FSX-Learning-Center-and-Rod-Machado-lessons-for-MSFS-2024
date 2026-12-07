using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>Free flights and the keeping of the saved flights (step 5, 7/12).</summary>
public class FreeFlightTests
{
    private sealed class Sim : ILessonSim
    {
        public readonly Dictionary<LessonVar, double> V = new()
        {
            [LessonVar.Latitude] = 47.53, [LessonVar.Longitude] = -122.30, [LessonVar.OnGround] = 1, [LessonVar.IndicatedAltitudeFeet] = 20,
            [LessonVar.AltitudeAglFeet] = 0, [LessonVar.IndicatedAirspeedKnots] = 0, [LessonVar.SimTimeSeconds] = 1000,
        };
        public double Read(LessonVar v) => V.GetValueOrDefault(v);
        public void Command(LessonCommand command, double value) { }
        public void PlayClip(string clip) { }
        public void ShowText(string text, int level) { }
        public void Highlight(string gauge, bool on) { }
        public void LessonEnded(int doneFlag) { }
    }

    private static (FreeFlightRecorder Recorder, Sim Sim, FlightLog Log, LessonConsole Console, List<string> Lines, string Root) Make()
    {
        var root = Path.Combine(Path.GetTempPath(), "rml-free-" + Guid.NewGuid().ToString("N"));
        var log = new FlightLog(Path.Combine(root, "flights"));
        var sim = new Sim();
        var console = new LessonConsole();
        var lines = new List<string>();
        var recorder = new FreeFlightRecorder(sim, log, console,
            (lat, lon) => lat < 47.7 ? "KBFI" : "KPAE", () => "Cessna Skyhawk", lines.Add);
        return (recorder, sim, log, console, lines, root);
    }

    // seconds of simulator time, one tick every 0.5 s
    private static void Run(FreeFlightRecorder r, Sim sim, double seconds, Action<double>? each = null)
    {
        for (var t = 0.0; t < seconds; t += 0.5)
        {
            sim.V[LessonVar.SimTimeSeconds] += 0.5;
            each?.Invoke(t);
            r.Tick(DateTime.Now);
        }
    }

    [Fact]
    public void AFlightWithATakeoffAndALandingIsSavedWithItsSummary()
    {
        var (r, sim, log, console, lines, root) = Make();
        try
        {
            r.Start(new DateTime(2026, 12, 7, 10, 15, 0));
            Assert.True(console.Snapshot().FreeFlight);
            Run(r, sim, 30);                                                    // taxi
            sim.V[LessonVar.OnGround] = 0; sim.V[LessonVar.AltitudeAglFeet] = 500; sim.V[LessonVar.IndicatedAirspeedKnots] = 100;
            Run(r, sim, 600, t => sim.V[LessonVar.Latitude] += 0.0004);       // north, into Paine Field's area
            sim.V[LessonVar.OnGround] = 1; sim.V[LessonVar.AltitudeAglFeet] = 0; sim.V[LessonVar.IndicatedAirspeedKnots] = 0;
            Run(r, sim, 0.5);
            sim.V[LessonVar.OnGround] = 0;                                     // a bounce: not a landing
            Run(r, sim, 1);
            sim.V[LessonVar.OnGround] = 1;
            Run(r, sim, 20);
            Assert.True(r.TookOff);
            Assert.Equal(1, r.Landings);
            Assert.True(console.Snapshot().TrackCount > 300);

            var id = r.Finish(new DateTime(2026, 12, 7, 10, 30, 0), "test");
            Assert.EndsWith("_FreeFlight", id);                                // started at the first point recorded
            Assert.False(console.Snapshot().FreeFlight);
            var f = log.Load(id!)!;
            Assert.Equal(FlightKinds.Free, f.Kind);
            Assert.Equal("KBFI", f.Departure);
            Assert.Equal("KPAE", f.Arrival);
            Assert.Equal("Free flight KBFI - KPAE", f.ResultTitle);
            Assert.Equal("Cessna Skyhawk", f.Aircraft);
            Assert.Contains("1 landing,", f.Detail);
            Assert.True(f.Stats!.DistanceNm > 10);
            var info = Assert.Single(log.List());
            Assert.Equal("free", info.Kind);
            Assert.Equal(id, Assert.Single(log.Logbook.Entries).Id);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void WithoutATakeoffItIsKeptUnderTwoMinutesItIsNot()
    {
        var (r, sim, log, _, lines, root) = Make();
        try
        {
            r.Start(new DateTime(2026, 12, 7, 9, 0, 0));
            Run(r, sim, 600);                                                  // ten minutes of taxi at Boeing Field: kept
            var taxi = log.Load(r.Finish(new DateTime(2026, 12, 7, 9, 10, 0), "test")!)!;
            Assert.Equal("Free flight KBFI - KBFI", taxi.ResultTitle);
            Assert.StartsWith("No takeoff. ", taxi.Detail);

            r.Start(new DateTime(2026, 12, 7, 9, 20, 0));
            sim.V[LessonVar.OnGround] = 0;                                     // an air start, then a landing near Paine Field
            sim.V[LessonVar.Latitude] = 47.8;
            Run(r, sim, 300);
            sim.V[LessonVar.OnGround] = 1;
            Run(r, sim, 30);
            var air = log.Load(r.Finish(new DateTime(2026, 12, 7, 9, 30, 0), "test")!)!;
            Assert.Equal("Free flight to KPAE", air.ResultTitle);
            Assert.Equal(1, air.Landings);
            Assert.StartsWith("Air start. ", air.Detail);

            r.Start(DateTime.Now);
            Run(r, sim, 10);
            sim.V[LessonVar.OnGround] = 0;
            Run(r, sim, 60);                                                   // a takeoff, then a minute: not kept
            Assert.Null(r.Finish(DateTime.Now, "test"));
            Assert.Contains(lines, l => l.Contains("less than 2 minutes"));
            Assert.Equal(2, lines.Count(l => l.StartsWith("free flight saved")));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void TheMenuIsNotRecordedAndGoingBackToItEndsTheFlight()
    {
        var (r, sim, log, console, lines, root) = Make();
        try
        {
            r.Start(DateTime.Now);
            sim.V[LessonVar.CameraState] = 32;                                  // a menu: the clock may run, nothing is recorded
            Run(r, sim, 300);
            Assert.Equal(0, console.Snapshot().TrackCount);
            sim.V[LessonVar.CameraState] = 2;                                   // the cockpit
            Run(r, sim, 300);
            Assert.True(console.Snapshot().TrackCount > 100);
            sim.V[LessonVar.SimStops] = 1;                                      // MSFS "SimStop": back to the main menu
            r.Tick(DateTime.Now);
            Assert.False(r.Active);
            Assert.Contains(lines, l => l.Contains("back to the menu"));
            Assert.Single(log.List());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void WhereMsfsKeepsTheAircraftWhileLoadingIsNotAPoint()
    {
        // 7/12: a free flight from KBFI began at 0°/90° E, and its path crossed the world
        var (r, sim, _, console, _, root) = Make();
        try
        {
            r.Start(DateTime.Now);
            sim.V[LessonVar.Latitude] = 0; sim.V[LessonVar.Longitude] = 90;
            Run(r, sim, 20);
            sim.V[LessonVar.Latitude] = -0.00001; sim.V[LessonVar.Longitude] = 0;
            Run(r, sim, 20);
            Assert.Equal(0, console.Snapshot().TrackCount);
            sim.V[LessonVar.Latitude] = 47.53; sim.V[LessonVar.Longitude] = -122.30;
            Run(r, sim, 20);
            Assert.All(r.Track, p => Assert.False(TrackPoint.IsNowhere(p.Lat, p.Lon)));
            Assert.NotEmpty(r.Track);
            Assert.False(TrackPoint.IsNowhere(0.5, 90));   // a real place on the equator is a point
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void AJumpAtTheStartOfThePathStartsItAgain()
    {
        // 7/12, 23:31: the loading place was near 0°/90° E but not on it; and any other place MSFS may use
        var (r, sim, _, console, lines, root) = Make();
        try
        {
            r.Start(DateTime.Now);
            sim.V[LessonVar.Latitude] = -0.003; sim.V[LessonVar.Longitude] = 90.004;   // within 0.01°: not a point
            Run(r, sim, 10);
            Assert.Equal(0, console.Snapshot().TrackCount);
            sim.V[LessonVar.Latitude] = 10; sim.V[LessonVar.Longitude] = 10;             // somewhere else, for a few seconds
            Run(r, sim, 10);
            Assert.True(console.Snapshot().TrackCount > 0);
            sim.V[LessonVar.Latitude] = 47.53; sim.V[LessonVar.Longitude] = -122.30;     // the aircraft is placed at KBFI
            Run(r, sim, 60);
            Assert.All(r.Track, p => Assert.True(p.Lat > 47));
            Assert.Contains(lines, l => l.Contains("the path starts again"));
            // later in the flight a jump (the pilot moves the aircraft on the map) does not erase the path
            Run(r, sim, 60);
            var count = r.Track.Count;
            sim.V[LessonVar.Latitude] = 48.5;
            Run(r, sim, 4);
            Assert.True(r.Track.Count > count);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void PausedTheClockStopsAndNothingIsRecorded()
    {
        var (r, sim, _, console, _, root) = Make();
        try
        {
            r.Start(DateTime.Now);
            Run(r, sim, 10);
            var count = console.Snapshot().TrackCount;
            for (var i = 0; i < 100; i++) r.Tick(DateTime.Now);                 // the clock does not move
            Assert.Equal(count, console.Snapshot().TrackCount);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void LessonsAreKeptTwelveMonthsFreeFlightsThreeAndTheLogbookForever()
    {
        var root = Path.Combine(Path.GetTempPath(), "rml-keep-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "flights");
        try
        {
            Directory.CreateDirectory(folder);
            var now = new DateTime(2026, 12, 7, 12, 0, 0);
            // files of format 1 (lessons only, no Kind): as saved before step 5, not yet in the logbook
            void Old(string id) => File.WriteAllText(Path.Combine(folder, id + ".json"),
                "{\"formatVersion\":1,\"lessonId\":\"Student_Lesson07\",\"title\":\"Student Pilot Lesson 7\",\"started\":\"" +
                DateTime.ParseExact(id[..15], "yyyyMMdd-HHmmss", null).ToString("s") + "\",\"ended\":\"2026-01-01T00:00:00\"," +
                "\"difficulty\":\"Normal\",\"result\":\"completed\",\"resultTitle\":\"Completed\",\"detail\":\"\",\"durationSeconds\":600," +
                "\"rodLines\":[],\"warnings\":[],\"messages\":[],\"track\":[]}");
            Old("20251201-100000_Student_Lesson07");                           // 12 months and 6 days: goes
            Old("20251210-100000_Student_Lesson07");                           // 11 months and 27 days: stays
            Old("20260901-100000_FreeFlight");                                 // 3 months and 6 days: goes
            Old("20260910-100000_FreeFlight");                                 // stays
            var log = new FlightLog(folder);
            Assert.Equal(2, log.Cleanup(now));
            Assert.Equal(["20260910-100000_FreeFlight", "20251210-100000_Student_Lesson07"], log.List().Select(f => f.Id));
            Assert.Equal("lesson", log.Load("20251210-100000_Student_Lesson07")!.Kind);   // format 1 read with the defaults
            // the logbook got every flight before the old ones went
            Assert.Equal(4, log.Logbook.Entries.Count);
            Assert.Equal(0, log.Cleanup(now));
            Assert.Equal(4, log.Logbook.Entries.Count);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
