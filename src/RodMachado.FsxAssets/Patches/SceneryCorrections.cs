using System.Globalization;
using System.Text.RegularExpressions;

namespace RodMachado.FsxAssets.Patches;

/// <summary>
/// Places where the MSFS 2024 scenery differs from FSX, and how the lessons are moved to match it.
/// Bremerton (KPWT): the MSFS runway 02/20 is 1826 m long and its centre is 330 m south-west of the FSX
/// runway (compatibility probe, 16/11/2026: FSX polygon centre 47.49276,-122.76243, MSFS 47.49026,-122.76481).
/// The ground starts, the runway polygons, the threshold points and the pattern boundaries of the lessons
/// flown there are shifted by the same amount, so they keep their place relative to the runway.
/// </summary>
public static class SceneryCorrections
{
    public const double KpwtShiftLat = 47.49026 - 47.49276;
    public const double KpwtShiftLon = -122.76481 - -122.76243;

    /// <summary>Lessons flown at Bremerton (FSX "lessons" relative paths, without extension).</summary>
    public static readonly IReadOnlySet<string> KpwtLessons = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "student/Lesson 5", "student/lesson 6a", "student/lesson 6b", "student/lesson 7", "priv/Lesson 4", "priv/Private Pilot checkride",
        // Commercial 1, its checkride and two solo flights start at KPWT as in FSX
        "comm/lesson 1", "comm/commercial checkride", "Solo/Solo-Private-Traffic Pattern", "Solo/Solo-Private-Xwind",
    };

    public static bool IsKpwtLesson(string relativePath) =>
        KpwtLessons.Contains(Path.ChangeExtension(relativePath.Replace('\\', '/'), null)!);

    /// <summary>True for a point within about 6 km of Bremerton.</summary>
    public static bool NearKpwt(double lat, double lon) => lat is > 47.44 and < 47.54 && lon is > -122.84 and < -122.68;

    /// <summary>
    /// Shifts the Bremerton coordinates written as numbers in a lesson script (latitudes 47.46..47.53,
    /// longitudes -122.80..-122.70). Returns the new text and how many numbers were moved.
    /// </summary>
    public static (string Text, int Count) ShiftKpwtScript(string text)
    {
        var count = 0;
        var result = Regex.Replace(text, @"(?<![\w.])(-?)(\d+\.\d+)(?![\w.])", m =>
        {
            var value = double.Parse(m.Groups[1].Value + m.Groups[2].Value, CultureInfo.InvariantCulture);
            double shifted;
            if (value is >= 47.46 and <= 47.53) shifted = value + KpwtShiftLat;
            else if (value is >= -122.80 and <= -122.70) shifted = value + KpwtShiftLon;
            else return m.Value;
            count++;
            return shifted.ToString("0.000000", CultureInfo.InvariantCulture);
        });
        return (result, count);
    }
}

/// <summary>
/// Runway polygons of the scripts (four nPoint corners, fnAtRunway in stdChkTolerances.abl) set on the MSFS 2024
/// runways (compatibility probe 21/11/2026, "Runway polygons of the scripts vs MSFS runways"):
/// <list type="bullet">
/// <item>Paine (KPAE) 16R/34L: the FSX polygons are 2749 m long and their centre is 195 m (or 66 m) south of the MSFS
/// runway (2865 x 45 m): the first 250 m after the threshold of 16R were "off the runway".</item>
/// <item>KPAE 11/29: closed, not in MSFS. Its polygons become the 16R/34L one (the scripts try three runways in a row:
/// trying 16R twice is harmless, and a landing on grass or taxiways there is no longer "on the runway").</item>
/// <item>Harvey Field (S43), "Runway 14" of the Commercial checkride: the FSX polygon (602 x 11 m) lies on the axis of the
/// MSFS paved runway 15L/33R (824 x 18 m), 36 m along it.</item>
/// <item>Boeing Field (KBFI) 14R/32L (ATP 3): FSX 2803 x 60 m, centre 121 m from the MSFS runway (3047 x 60 m).</item>
/// </list>
/// Seattle (KSEA) 16L/34R of ATP 1 and 2 stays: the FSX polygon (3604 x 38 m, centre 3 m away) lies inside the 54 m wide
/// MSFS runway.
/// Each polygon takes the corners of the MSFS runway on whose axis it lies, in the order that keeps fnAtRunway true on
/// the runway and false 100 m beside it (the test uses the slopes of the sides: corner order and orientation matter).
/// Only the lessons not flown with the old polygons are corrected.
/// </summary>
public static class RunwayPolygons
{
    public sealed record MsfsRunway(string Airport, string Name, double Lat, double Lon, double HeadingTrue, double Length, double Width);

    public static readonly IReadOnlyList<MsfsRunway> Runways =
    [
        new("KPAE", "16R/34L", 47.90954, -122.28560, 179.2, 2865, 45),
        new("KPAE", "16L/34R", 47.90232, -122.27166, 179.6, 915, 23),
        new("S43", "15L/33R", 47.90476, -122.10226, 165.1, 824, 18),
        new("S43", "15R/33L", 47.90439, -122.10255, 165.0, 667, 25),
        new("KBFI", "14R/32L", 47.52864, -122.30129, 150.2, 3047, 60),
        new("KBFI", "14L/32R", 47.53361, -122.30374, 150.3, 1131, 31),
        new("KSEA", "16L/34R", 47.44749, -122.30793, 180.3, 3624, 54),
        new("KSEA", "16C/34C", 47.45088, -122.31113, 180.3, 2871, 54),
        new("KSEA", "16R/34L", 47.45215, -122.31800, 180.3, 2589, 54),
    ];

    /// <summary>Polygons of runways that MSFS does not have, near an airport: they become this runway.</summary>
    private static readonly (double Lat, double Lon, double RadiusM, string Airport, string Name)[] Closed =
    [
        (47.906, -122.280, 2500, "KPAE", "16R/34L"),   // 11/29
    ];

    public static readonly IReadOnlySet<string> Lessons = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "comm/lesson 3", "comm/commercial checkride", "atp/lesson 3", "atp/atp checkride",
    };

    public static bool Applies(string relativePath) => Lessons.Contains(Path.ChangeExtension(relativePath.Replace('\\', '/'), null)!);

    private static readonly Regex Block = new(
        @"nPoint\[0,LAT\]\s*=\s*(-?\d+\.\d+)\s*;(\s*)nPoint\[0,LON\]\s*=\s*(-?\d+\.\d+)\s*;(\s*)" +
        @"nPoint\[1,LAT\]\s*=\s*(-?\d+\.\d+)\s*;(\s*)nPoint\[1,LON\]\s*=\s*(-?\d+\.\d+)\s*;(\s*)" +
        @"nPoint\[2,LAT\]\s*=\s*(-?\d+\.\d+)\s*;(\s*)nPoint\[2,LON\]\s*=\s*(-?\d+\.\d+)\s*;(\s*)" +
        @"nPoint\[3,LAT\]\s*=\s*(-?\d+\.\d+)\s*;(\s*)nPoint\[3,LON\]\s*=\s*(-?\d+\.\d+)\s*;",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Replaces the runway polygons of a script; returns the new text and one line per polygon replaced.</summary>
    public static (string Text, IReadOnlyList<string> Changes) Correct(string text)
    {
        var changes = new List<string>();
        var result = Block.Replace(text, m =>
        {
            var fsx = new (double Lat, double Lon)[4];
            for (var i = 0; i < 4; i++)
                fsx[i] = (Num(m.Groups[1 + i * 4].Value), Num(m.Groups[3 + i * 4].Value));
            if (Target(fsx) is not { } runway) return m.Value;
            if (Order(Corners(runway), fsx) is not { } c) { changes.Add($"{runway.Airport} {runway.Name}: no corner order passes fnAtRunway, kept"); return m.Value; }
            var g = m.Groups;
            string F(double v) => v.ToString("0.000000", CultureInfo.InvariantCulture);
            changes.Add($"{runway.Airport} {runway.Name} (FSX centre {fsx.Average(p => p.Lat):0.00000},{fsx.Average(p => p.Lon):0.00000})");
            return $"nPoint[0,LAT] = {F(c[0].Lat)};{g[2].Value}nPoint[0,LON] = {F(c[0].Lon)};{g[4].Value}" +
                   $"nPoint[1,LAT] = {F(c[1].Lat)};{g[6].Value}nPoint[1,LON] = {F(c[1].Lon)};{g[8].Value}" +
                   $"nPoint[2,LAT] = {F(c[2].Lat)};{g[10].Value}nPoint[2,LON] = {F(c[2].Lon)};{g[12].Value}" +
                   $"nPoint[3,LAT] = {F(c[3].Lat)};{g[14].Value}nPoint[3,LON] = {F(c[3].Lon)};";
        });
        return (result, changes);
    }

    private static double Num(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>The MSFS runway on whose axis the polygon lies (same heading within 10 deg), or the one replacing a closed runway.</summary>
    private static MsfsRunway? Target((double Lat, double Lon)[] fsx)
    {
        var lat = fsx.Average(p => p.Lat);
        var lon = fsx.Average(p => p.Lon);
        var side01 = Meters(fsx[0], fsx[1]);
        var side12 = Meters(fsx[1], fsx[2]);
        var (a, b) = side12 > side01 ? (fsx[1], fsx[2]) : (fsx[0], fsx[1]);
        var axis = Bearing(a, b) % 180;
        var best = Runways
            .Where(r => Math.Abs(((r.HeadingTrue % 180) - axis + 270) % 180 - 90) < 10)
            .Select(r => (r, ac: AlongCross(r, lat, lon)))
            .Where(x => Math.Abs(x.ac.Along) < x.r.Length / 2 && Math.Abs(x.ac.Cross) < 60)
            .OrderBy(x => Math.Abs(x.ac.Cross))
            .Select(x => x.r).FirstOrDefault();
        if (best is not null) return best;
        foreach (var c in Closed)
            if (Meters((lat, lon), (c.Lat, c.Lon)) < c.RadiusM)
                return Runways.First(r => r.Airport == c.Airport && r.Name == c.Name);
        return null;
    }

    /// <summary>The four corners of an MSFS runway (unordered).</summary>
    public static (double Lat, double Lon)[] Corners(MsfsRunway r)
    {
        var h = r.HeadingTrue * Math.PI / 180;
        var (alongN, alongE) = (Math.Cos(h), Math.Sin(h));
        var (rightN, rightE) = (-Math.Sin(h), Math.Cos(h));
        var mLat = 111195.0;
        var mLon = 111320.0 * Math.Cos(r.Lat * Math.PI / 180);
        (double, double) P(double along, double right) =>
            (r.Lat + (along * alongN + right * rightN) / mLat, r.Lon + (along * alongE + right * rightE) / mLon);
        return [P(-r.Length / 2, -r.Width / 2), P(-r.Length / 2, r.Width / 2), P(r.Length / 2, r.Width / 2), P(r.Length / 2, -r.Width / 2)];
    }

    /// <summary>
    /// The ring order of <paramref name="corners"/> (4 rotations x 2 directions) for which the script's fnAtRunway is
    /// true at the runway centre and false 100 m either side, closest to the FSX corners; null if none.
    /// </summary>
    private static (double Lat, double Lon)[]? Order((double Lat, double Lon)[] corners, (double Lat, double Lon)[] fsx)
    {
        var center = (Lat: corners.Average(c => c.Lat), Lon: corners.Average(c => c.Lon));
        // 100 m beside the runway: from the centre, across the long axis
        var mid01 = Mid(corners[0], corners[1]);
        var mid23 = Mid(corners[2], corners[3]);
        var across = Meters(corners[0], corners[1]) < Meters(corners[1], corners[2]) ? (Mid(corners[1], corners[2]), Mid(corners[3], corners[0])) : (mid01, mid23);
        (double Lat, double Lon) Beside((double Lat, double Lon) edge)
        {
            var d = Meters(center, edge);
            var k = (d + 100) / d;
            return (center.Lat + (edge.Lat - center.Lat) * k, center.Lon + (edge.Lon - center.Lon) * k);
        }
        var outside = new[] { Beside(across.Item1), Beside(across.Item2) };
        (double Lat, double Lon)[]? best = null;
        var bestCost = double.MaxValue;
        for (var dir = 0; dir < 2; dir++)
            for (var rot = 0; rot < 4; rot++)
            {
                var ring = Enumerable.Range(0, 4).Select(i => corners[dir == 0 ? (i + rot) % 4 : (rot - i + 4) % 4]).ToArray();
                if (!AtRunway(ring, center) || outside.Any(o => AtRunway(ring, o))) continue;
                var cost = ring.Select((p, i) => Meters(p, fsx[i])).Sum();
                if (cost < bestCost) (best, bestCost) = (ring, cost);
            }
        return best;
    }

    /// <summary>fnAtRunway of stdChkTolerances.abl.</summary>
    public static bool AtRunway((double Lat, double Lon)[] p, (double Lat, double Lon) at)
    {
        double S(int a, int b) => at.Lat - p[a].Lat - (p[b].Lat - p[a].Lat) / (p[b].Lon - p[a].Lon) * (at.Lon - p[a].Lon);
        return S(0, 1) < 0 && S(1, 2) < 0 && S(2, 3) > 0 && S(3, 0) > 0;
    }

    private static (double Lat, double Lon) Mid((double Lat, double Lon) a, (double Lat, double Lon) b) => ((a.Lat + b.Lat) / 2, (a.Lon + b.Lon) / 2);

    private static (double Along, double Cross) AlongCross(MsfsRunway r, double lat, double lon)
    {
        var dN = (lat - r.Lat) * 111195;
        var dE = (lon - r.Lon) * 111320 * Math.Cos(r.Lat * Math.PI / 180);
        var h = r.HeadingTrue * Math.PI / 180;
        return (dN * Math.Cos(h) + dE * Math.Sin(h), -dN * Math.Sin(h) + dE * Math.Cos(h));
    }

    private static double Meters((double Lat, double Lon) a, (double Lat, double Lon) b)
    {
        var dN = (b.Lat - a.Lat) * 111195;
        var dE = (b.Lon - a.Lon) * 111320 * Math.Cos(a.Lat * Math.PI / 180);
        return Math.Sqrt(dN * dN + dE * dE);
    }

    private static double Bearing((double Lat, double Lon) a, (double Lat, double Lon) b)
    {
        var dN = (b.Lat - a.Lat) * 111195;
        var dE = (b.Lon - a.Lon) * 111320 * Math.Cos(a.Lat * Math.PI / 180);
        return (Math.Atan2(dE, dN) * 180 / Math.PI + 360) % 360;
    }
}
