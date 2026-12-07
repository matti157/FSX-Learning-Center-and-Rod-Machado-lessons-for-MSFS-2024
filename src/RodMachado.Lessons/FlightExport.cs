using System.Globalization;
using System.Text;
using System.Xml;

namespace RodMachado.Lessons;

/// <summary>
/// Step 9 (7/12): a saved flight as GPX (GPS programs, Garmin, maps) and KML (Google Earth), written to
/// Documents\FSX Learning Center\Flights. The times of the points are the simulator's UTC when the flight has it
/// (<see cref="SavedFlight.SimUtcStart"/>, from step 6), otherwise the PC's clock at the start.
/// </summary>
public static class FlightExport
{
    private const double FeetToMeters = 0.3048;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>"2026-12-07 1830 - Private Pilot Lesson 1 Stalls.gpx": sortable, without the characters Windows refuses.</summary>
    public static string FileName(SavedFlight f, string extension)
    {
        var title = f.Kind == FlightKinds.Free ? f.ResultTitle : f.Title;
        var clean = new string(title.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || ch is ':' or '/' or '\\' ? ' ' : ch).ToArray());
        clean = string.Join(' ', clean.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length > 80) clean = clean[..80].TrimEnd();
        return $"{f.Started.ToString("yyyy-MM-dd HHmm", Inv)} - {(clean.Length == 0 ? "Flight" : clean)}.{extension}";
    }

    /// <summary>The name of the flight in the files: the lesson, or "Free flight KBFI - KPAE".</summary>
    public static string NameOf(SavedFlight f) => f.Kind == FlightKinds.Free ? f.ResultTitle : f.Title;

    public static DateTime PointTimeUtc(SavedFlight f, TrackPoint p)
    {
        var start = f.SimUtcStart is { } utc ? DateTime.SpecifyKind(utc, DateTimeKind.Utc) : f.Started.ToUniversalTime();
        var first = f.Track.Count > 0 ? f.Track[0].Seconds : 0;
        return start.AddSeconds(Math.Max(0, p.Seconds - first));
    }

    public static string Description(SavedFlight f, string? departure, string? arrival)
    {
        var parts = new List<string>
        {
            f.Started.ToString("yyyy-MM-dd HH:mm", Inv),
            f.Kind == FlightKinds.Free ? "free flight" : $"{f.ResultTitle} ({f.Difficulty})",
        };
        if (f.Aircraft is { Length: > 0 } aircraft) parts.Add(aircraft);
        if (departure is not null || arrival is not null) parts.Add($"{departure ?? "?"} - {arrival ?? "?"}");
        parts.Add("FSX Learning Center for MSFS 2024");
        return string.Join(", ", parts);
    }

    public static byte[] Gpx(SavedFlight f, string? departure = null, string? arrival = null)
    {
        return Write(w =>
        {
            const string ns = "http://www.topografix.com/GPX/1/1";
            w.WriteStartElement("gpx", ns);
            w.WriteAttributeString("version", "1.1");
            w.WriteAttributeString("creator", ModInfo.LongName);
            w.WriteStartElement("metadata", ns);
            w.WriteElementString("name", ns, NameOf(f));
            w.WriteElementString("desc", ns, Description(f, departure, arrival));
            w.WriteElementString("time", ns, Iso(f.Track.Count > 0 ? PointTimeUtc(f, f.Track[0]) : f.Started.ToUniversalTime()));
            w.WriteEndElement();
            w.WriteStartElement("trk", ns);
            w.WriteElementString("name", ns, NameOf(f));
            w.WriteElementString("desc", ns, Description(f, departure, arrival));
            w.WriteStartElement("trkseg", ns);
            foreach (var p in f.Track)
            {
                w.WriteStartElement("trkpt", ns);
                w.WriteAttributeString("lat", p.Lat.ToString("0.0000000", Inv));
                w.WriteAttributeString("lon", p.Lon.ToString("0.0000000", Inv));
                w.WriteElementString("ele", ns, (p.AltFeet * FeetToMeters).ToString("0.0", Inv));
                w.WriteElementString("time", ns, Iso(PointTimeUtc(f, p)));
                w.WriteEndElement();
            }
            w.WriteEndElement();
            w.WriteEndElement();
            w.WriteEndElement();
        });
    }

    /// <summary>Google Earth: the path at its altitude, red as in the Flight analysis, with a curtain to the ground and the start and end.</summary>
    public static byte[] Kml(SavedFlight f, string? departure = null, string? arrival = null)
    {
        return Write(w =>
        {
            const string ns = "http://www.opengis.net/kml/2.2";
            w.WriteStartElement("kml", ns);
            w.WriteStartElement("Document", ns);
            w.WriteElementString("name", ns, NameOf(f));
            w.WriteElementString("description", ns, Description(f, departure, arrival));
            w.WriteStartElement("Style", ns);
            w.WriteAttributeString("id", "path");
            w.WriteStartElement("LineStyle", ns);
            w.WriteElementString("color", ns, "ff1818e0");   // aabbggrr: the red of the map
            w.WriteElementString("width", ns, "3");
            w.WriteEndElement();
            w.WriteStartElement("PolyStyle", ns);
            w.WriteElementString("color", ns, "401818e0");
            w.WriteEndElement();
            w.WriteEndElement();
            w.WriteStartElement("Placemark", ns);
            w.WriteElementString("name", ns, NameOf(f));
            w.WriteElementString("styleUrl", ns, "#path");
            w.WriteStartElement("LineString", ns);
            w.WriteElementString("extrude", ns, "1");
            w.WriteElementString("tessellate", ns, "1");
            w.WriteElementString("altitudeMode", ns, "absolute");
            w.WriteElementString("coordinates", ns, string.Join(" ", f.Track.Select(Coordinates)));
            w.WriteEndElement();
            w.WriteEndElement();
            if (f.Track.Count > 0)
            {
                Point(w, ns, departure is null ? "Start" : $"Start {departure}", f.Track[0]);
                Point(w, ns, arrival is null ? "End" : $"End {arrival}", f.Track[^1]);
            }
            w.WriteEndElement();
            w.WriteEndElement();
        });
    }

    private static void Point(XmlWriter w, string ns, string name, TrackPoint p)
    {
        w.WriteStartElement("Placemark", ns);
        w.WriteElementString("name", ns, name);
        w.WriteStartElement("Point", ns);
        w.WriteElementString("altitudeMode", ns, "absolute");
        w.WriteElementString("coordinates", ns, Coordinates(p));
        w.WriteEndElement();
        w.WriteEndElement();
    }

    private static string Coordinates(TrackPoint p) =>
        $"{p.Lon.ToString("0.0000000", Inv)},{p.Lat.ToString("0.0000000", Inv)},{(p.AltFeet * FeetToMeters).ToString("0.0", Inv)}";

    private static string Iso(DateTime utc) => utc.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv);

    // UTF-8 without BOM, declared as such (a StringBuilder would declare UTF-16)
    private static byte[] Write(Action<XmlWriter> body)
    {
        using var stream = new MemoryStream();
        using (var w = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) })) body(w);
        return stream.ToArray();
    }
}
