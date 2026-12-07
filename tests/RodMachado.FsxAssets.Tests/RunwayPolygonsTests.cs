using System.Globalization;
using System.Text.RegularExpressions;
using RodMachado.FsxAssets.Patches;

namespace RodMachado.FsxAssets.Tests;

public class RunwayPolygonsTests
{
    private static string? FsxRoot() =>
        new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(Path.Combine(p!, "lessons")));

    private static List<(double Lat, double Lon)[]> Polygons(string text)
    {
        var n = @"\s*=\s*(-?\d+\.\d+)\s*;\s*";
        var m = Regex.Matches(text, $@"nPoint\[0,LAT\]{n}nPoint\[0,LON\]{n}nPoint\[1,LAT\]{n}nPoint\[1,LON\]{n}nPoint\[2,LAT\]{n}nPoint\[2,LON\]{n}nPoint\[3,LAT\]{n}nPoint\[3,LON\]{n}", RegexOptions.IgnoreCase);
        double D(Match x, int g) => double.Parse(x.Groups[g].Value, CultureInfo.InvariantCulture);
        return m.Select(x => Enumerable.Range(0, 4).Select(i => (D(x, 1 + i * 2), D(x, 2 + i * 2))).ToArray()).ToList();
    }

    [Theory]
    [InlineData("comm/lesson 3.abl", "KPAE 16R/34L", "KPAE 16L/34R")]
    [InlineData("comm/commercial checkride.abl", "S43 15L/33R", "KPAE 16R/34L")]
    [InlineData("atp/lesson 3.abl", "KBFI 14R/32L", null)]
    [InlineData("atp/atp checkride.abl", "KPAE 16R/34L", null)]
    public void EveryRunwayPolygonLiesOnAnMsfsRunway(string file, string expected, string? alsoExpected)
    {
        if (FsxRoot() is not { } root) return;
        Assert.True(RunwayPolygons.Applies(file));
        var text = File.ReadAllText(Path.Combine(root, "lessons", file));
        var before = Polygons(text);
        var (corrected, changes) = RunwayPolygons.Correct(text);
        var after = Polygons(corrected);
        Assert.Equal(before.Count, after.Count);
        Assert.Equal(before.Count, changes.Count);                     // every polygon of the script replaced
        Assert.DoesNotContain(changes, c => c.Contains("kept"));
        Assert.Contains(changes, c => c.StartsWith(expected));
        if (alsoExpected is not null) Assert.Contains(changes, c => c.StartsWith(alsoExpected));
        foreach (var poly in after)
        {
            // fnAtRunway true at the centre of the MSFS runway it was set on
            var runway = RunwayPolygons.Runways.Single(r => RunwayPolygons.AtRunway(poly, (r.Lat, r.Lon)) &&
                                                            RunwayPolygons.Corners(r).All(c => Math.Abs(c.Lat - poly.Average(p => p.Lat)) < 0.03));
            Assert.NotNull(runway);
        }
    }

    [Fact]
    public void KpaeRunway16RIsOnTheRunwayFromItsThreshold()
    {
        if (FsxRoot() is not { } root) return;
        var text = File.ReadAllText(Path.Combine(root, "lessons", "atp/atp checkride.abl"));
        var r = RunwayPolygons.Runways.First(x => x.Name == "16R/34L");
        var threshold = (Lat: r.Lat + 1400 / 111195.0, Lon: r.Lon);   // 30 m after the 16R threshold (runway 2865 m)
        Assert.DoesNotContain(Polygons(text), p => RunwayPolygons.AtRunway(p, threshold));   // FSX: "off the runway"
        Assert.Contains(Polygons(RunwayPolygons.Correct(text).Text), p => RunwayPolygons.AtRunway(p, threshold));
        Assert.False(RunwayPolygons.Applies("comm/lesson 1.abl"));
        Assert.False(RunwayPolygons.Applies("atp/lesson 2.abl"));   // KSEA: the FSX polygon is inside the MSFS runway
    }
}
