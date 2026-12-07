using System.Xml.Linq;
using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>Step 9: a saved flight as GPX and KML.</summary>
public class FlightExportTests
{
    internal static SavedFlight Flight(string kind = FlightKinds.Lesson, DateTime? simUtc = null, int points = 3) =>
        new(2, "Private_Lesson01", "Private Pilot Lesson 1: Stalls", new DateTime(2026, 12, 7, 18, 30, 0, DateTimeKind.Local),
            new DateTime(2026, 12, 7, 19, 0, 0, DateTimeKind.Local), "Normal", "completed", "Completed", "Well done.", 1800,
            ["Nice stall recovery."], [new WarningCount("Watch your altitude", 2)], [],
            Enumerable.Range(0, points).Select(i => new TrackPoint(47.5 + i * 0.01, -122.3, 1000 + i * 100, 100 + i * 2, 0, 90, 20)).ToList(),
            kind, "Cessna Skyhawk", null, null, 0, null, simUtc);

    [Fact]
    public void GpxHasTheTrackInMetresWithTheSimulatorTime()
    {
        var gpx = XDocument.Parse(System.Text.Encoding.UTF8.GetString(FlightExport.Gpx(Flight(simUtc: new DateTime(2026, 12, 8, 1, 30, 0)), "KPWT", "KPWT")));
        XNamespace ns = "http://www.topografix.com/GPX/1/1";
        Assert.Equal("1.1", gpx.Root!.Attribute("version")!.Value);
        Assert.Equal(ModInfo.LongName, gpx.Root.Attribute("creator")!.Value);
        var points = gpx.Descendants(ns + "trkpt").ToList();
        Assert.Equal(3, points.Count);
        Assert.Equal("47.5100000", points[1].Attribute("lat")!.Value);
        Assert.Equal("335.3", points[1].Element(ns + "ele")!.Value);                  // 1100 ft
        Assert.Equal("2026-12-08T01:30:02Z", points[1].Element(ns + "time")!.Value);   // sim UTC + 2 s from the first point
        Assert.Contains("KPWT - KPWT", gpx.Descendants(ns + "desc").First().Value);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", System.Text.Encoding.UTF8.GetString(FlightExport.Gpx(Flight())));
    }

    [Fact]
    public void WithoutTheSimulatorClockThePcClockAtTheStart()
    {
        var f = Flight();
        Assert.Equal(f.Started.ToUniversalTime().AddSeconds(4), FlightExport.PointTimeUtc(f, f.Track[2]));
    }

    [Fact]
    public void KmlHasThePathAtItsAltitudeAndTheEnds()
    {
        var kml = XDocument.Parse(System.Text.Encoding.UTF8.GetString(FlightExport.Kml(Flight(), "KPWT", null)));
        XNamespace ns = "http://www.opengis.net/kml/2.2";
        Assert.Equal("-122.3000000,47.5000000,304.8", kml.Descendants(ns + "coordinates").First().Value.Split(' ')[0]);
        Assert.Equal("absolute", kml.Descendants(ns + "altitudeMode").First().Value);
        Assert.Equal(["Private Pilot Lesson 1: Stalls", "Start KPWT", "End"], kml.Descendants(ns + "Placemark").Select(p => p.Element(ns + "name")!.Value));
    }

    [Fact]
    public void FileNamesAreSortableAndValid()
    {
        Assert.Equal("2026-12-07 1830 - Private Pilot Lesson 1 Stalls.gpx", FlightExport.FileName(Flight(), "gpx"));
        var free = Flight(FlightKinds.Free) with { ResultTitle = "Free flight KBFI - KPAE" };
        Assert.Equal("2026-12-07 1830 - Free flight KBFI - KPAE.kml", FlightExport.FileName(free, "kml"));
        Assert.Equal("Free flight KBFI - KPAE", FlightExport.NameOf(free));
    }
}
