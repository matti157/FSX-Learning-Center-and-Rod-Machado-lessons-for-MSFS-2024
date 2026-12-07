using System.Text.Json;
using RodMachado.Lessons;

namespace RodMachado.LessonBench;

/// <summary>Which radio coverage the bench simulates.</summary>
public enum Coverage
{
    /// <summary>FSX ranges (msfs/compat/fsx-navaids.json): the lessons as they were written.</summary>
    Fsx,
    /// <summary>
    /// MSFS-like ranges: FSX range × <see cref="BenchWorld.MsfsRangeFactor"/>, except the VORs our navaid package
    /// redefines with their FSX range (ShortRangeVors). Measured in MSFS (ATP 2, 28-29/11): Paine 39 of FSX's 60 nm,
    /// Spokane lost at 125-129.5 of FSX's 195 nm: both about 0.65. An assumption for the other stations.
    /// </summary>
    Msfs,
}

public sealed record Navaid(string Kind, string Ident, double Freq, double Lat, double Lon, double AltFt, double RangeNm,
                            double Declination, bool Dme, double LocCourseTrue, double GsLat, double GsLon, double GsAltFt,
                            double GsPitch);

public sealed record Runway(string Airport, string Name, double Lat, double Lon, double LengthM, double WidthM, double HeadingTrue);

/// <summary>The FSX world of the lessons around Seattle: navaids with their FSX ranges, airport elevations, MSFS runways.</summary>
public sealed class BenchWorld
{
    public const double MsfsRangeFactor = 0.65;

    public IReadOnlyList<Navaid> Navaids { get; }
    public IReadOnlyList<(string Ident, double Lat, double Lon, double ElevFt)> Airports { get; }
    public IReadOnlyList<Runway> Runways { get; }
    /// <summary>FSX marker beacons (type 0 inner, 1 middle, 2 outer): our navaid package puts them in MSFS.</summary>
    public IReadOnlyList<(double Lat, double Lon, int Type)> Markers { get; }

    /// <summary>MARKER BEACON STATE over a marker (0 none, 1 outer, 2 middle, 3 inner): a cone of about 0.4 nm.</summary>
    public int MarkerAt(double lat, double lon, double aglFt)
    {
        foreach (var m in Markers)
            if (Geo.DistanceNm(lat, lon, m.Lat, m.Lon) < 0.15 + aglFt / 6076 * 0.7)
                return m.Type switch { 2 => 1, 1 => 2, 0 => 3, _ => 0 };
        return 0;
    }
    public Coverage Coverage { get; init; } = Coverage.Fsx;

    public BenchWorld(string fsxNavaidsJson, string? msfsMapDataJson)
    {
        var navaids = new List<Navaid>();
        var airports = new List<(string, double, double, double)>();
        var markers = new List<(double, double, int)>();
        using (var doc = JsonDocument.Parse(File.ReadAllText(fsxNavaidsJson)))
            foreach (var n in doc.RootElement.EnumerateArray())
            {
                var kind = n.GetProperty("kind").GetString()!;
                double D(string p) => n.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
                var magvar = D("magvar");
                var declination = magvar > 180 ? 360 - magvar : -magvar;   // FSX 341 = 19 deg east
                var altFt = D("alt_m") * 3.28084;
                var ident = n.TryGetProperty("ident", out var id) ? id.GetString() ?? "" : "";
                if (kind == "APT") { airports.Add((ident, D("lat"), D("lon"), altFt)); continue; }
                if (kind == "MKR") { markers.Add((D("lat"), D("lon"), (int)D("type"))); continue; }
                if (kind is not ("VOR" or "ILS" or "NDB")) continue;
                navaids.Add(new Navaid(kind, ident, D("freq"), D("lat"), D("lon"), altFt, D("range_m") / 1852, declination,
                    n.TryGetProperty("dme_lat", out _), D("loc_heading"), D("gs_lat"), D("gs_lon"), D("gs_alt_m") * 3.28084,
                    D("gs_pitch")));
            }
        Navaids = navaids;
        Airports = airports;
        Markers = markers;

        var runways = new List<Runway>();
        if (msfsMapDataJson is not null && File.Exists(msfsMapDataJson))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(msfsMapDataJson));
            foreach (var a in doc.RootElement.GetProperty("airports").EnumerateArray())
                foreach (var r in a.GetProperty("runways").EnumerateArray())
                    runways.Add(new Runway(a.GetProperty("icao").GetString()!, $"{r.GetProperty("primary").GetString()}/{r.GetProperty("secondary").GetString()}",
                        r.GetProperty("lat").GetDouble(), r.GetProperty("lon").GetDouble(), r.GetProperty("lengthM").GetDouble(),
                        r.GetProperty("widthM").GetDouble(), r.GetProperty("headingTrue").GetDouble()));
        }
        Runways = runways;

        // MSFS positions where the MSFS map data has the station (the scenery is MSFS's: Bremerton's ILS follows the MSFS
        // runway, 330 m from FSX's); the FSX range stays
        if (msfsMapDataJson is not null && File.Exists(msfsMapDataJson))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(msfsMapDataJson));
            var list = navaids;
            foreach (var m in doc.RootElement.GetProperty("navaids").EnumerateArray())
            {
                var ident = m.GetProperty("ident").GetString();
                var kind = m.GetProperty("kind").GetString();
                var i = list.FindIndex(n => n.Ident == ident && n.Kind == kind);
                if (i < 0) continue;
                double D(string p, double fallback) => m.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : fallback;
                var n = list[i];
                list[i] = n with
                {
                    Lat = D("lat", n.Lat), Lon = D("lon", n.Lon), LocCourseTrue = D("locCourseTrue", n.LocCourseTrue),
                    GsLat = D("gsLat", n.GsLat), GsLon = D("gsLon", n.GsLon), GsAltFt = D("gsAltM", n.GsAltFt / 3.28084) * 3.28084,
                    GsPitch = D("gsPitch", n.GsPitch),
                };
            }
        }
    }

    /// <summary>Elevation of the nearest airport (feet), 0 over the water and far from airports.</summary>
    public double GroundElevation(double lat, double lon)
    {
        var best = double.MaxValue;
        double elevation = 0;
        foreach (var a in Airports)
        {
            var d = Geo.DistanceNm(lat, lon, a.Lat, a.Lon);
            if (d < best) { best = d; elevation = a.ElevFt; }
        }
        // no terrain: the airport's elevation on and around it, sea level elsewhere (the lessons fly over the Sound)
        return best < 1.5 ? elevation : 0;
    }

    /// <summary>The range the bench gives a station in the chosen coverage.</summary>
    public double RangeNm(Navaid n)
    {
        if (Coverage == Coverage.Fsx) return n.RangeNm;
        if (n.Kind == "VOR" && ShortRangeVors.At(n.Freq) is { } ours && ours.Ident.Equals(n.Ident, StringComparison.OrdinalIgnoreCase))
            return ours.FsxRangeNm;   // our navaid package: FSX range
        return n.RangeNm * MsfsRangeFactor;
    }

    /// <summary>The station a radio tuned to <paramref name="freq"/> receives here (the nearest one in range), or null.</summary>
    public (Navaid Station, double DistanceNm, Navaid? OutOfRange)? Tune(double freq, double lat, double lon, bool adf)
    {
        Navaid? best = null, nearestAny = null;
        double bestD = double.MaxValue, anyD = double.MaxValue;
        foreach (var n in Navaids)
        {
            if (adf != (n.Kind == "NDB") || Math.Abs(n.Freq - freq) > (adf ? 0.6 : 0.006)) continue;
            var d = Geo.DistanceNm(lat, lon, n.Lat, n.Lon);
            if (d < anyD) { anyD = d; nearestAny = n; }
            // two ILS on one frequency (KBFI 14R/32L): the one whose front course faces the aircraft
            var score = d;
            if (n.Kind == "ILS")
            {
                var fromAntenna = Geo.BearingTrue(n.Lat, n.Lon, lat, lon);
                var behind = Math.Abs(BenchSim.Norm(fromAntenna - (n.LocCourseTrue + 180))) > 90;
                if (behind) score += 1000;
            }
            if (d <= RangeNm(n) && score < bestD) { bestD = score; best = n; }
        }
        if (best is not null) return (best, Geo.DistanceNm(lat, lon, best.Lat, best.Lon), null);
        return nearestAny is null ? null : (nearestAny, anyD, nearestAny);
    }

    private static readonly Dictionary<string, string> Places = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Bremerton"] = "KPWT", ["Paine"] = "KPAE", ["Boeing"] = "KBFI", ["Harvey"] = "S43", ["Cashmere"] = "8S2",
        ["Olympia"] = "KOLM", ["Seattle"] = "KSEA", ["Tacoma"] = "KTIW",
    };

    /// <summary>An airport named in Rod's texts (center of its MSFS runways).</summary>
    public (string Icao, double Lat, double Lon)? Airport(string place)
    {
        if (!Places.TryGetValue(place, out var icao)) return null;
        var rw = Runways.Where(r => r.Airport == icao).ToList();
        return rw.Count == 0 ? null : (icao, rw.Average(r => r.Lat), rw.Average(r => r.Lon));
    }

    /// <summary>The MSFS runway whose centerline passes nearest to the point, and whose heading is within 45 deg (or any).</summary>
    public Runway? NearestRunway(double lat, double lon, double? headingTrue = null)
    {
        Runway? best = null;
        var bestD = double.MaxValue;
        foreach (var r in Runways)
        {
            var d = Geo.DistanceNm(lat, lon, r.Lat, r.Lon);
            if (d < bestD) { bestD = d; best = r; }
        }
        return best;
    }
}
