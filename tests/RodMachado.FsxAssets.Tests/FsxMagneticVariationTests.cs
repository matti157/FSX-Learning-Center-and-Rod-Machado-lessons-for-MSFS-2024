using RodMachado.FsxAssets.Navigation;

namespace RodMachado.FsxAssets.Tests;

public class FsxMagneticVariationTests
{
    [Fact]
    public void ReadsTheGridLongitudeMajorEastPositive()
    {
        var data = new byte[0x88 + 2 * 360 * 181];
        BitConverter.GetBytes((ushort)360).CopyTo(data, 0x80);
        BitConverter.GetBytes((ushort)181).CopyTo(data, 0x82);
        void Set(int lon, int lat, double deg) =>
            BitConverter.GetBytes((short)Math.Round(deg * 65536 / 360)).CopyTo(data, 0x88 + 2 * (lon * 181 + lat + 90));
        Set(237, 47, 17); Set(238, 47, 17); Set(237, 48, 18); Set(238, 48, 18);   // around 47.5 N 122.5 W
        Set(359, 0, 179); Set(0, 0, -179);                                          // wraps at +/-180
        var m = FsxMagneticVariation.Parse(data);
        Assert.Equal(17.5, m.At(47.5, -122.5), 1);
        Assert.Equal(17.0, m.At(47, 237), 1);
        Assert.True(Math.Abs(Math.Abs(m.At(0, -0.5)) - 180) < 0.5);
    }

    /// <summary>The user's FSX file (needs FSX_ROOT or the Steam folder).</summary>
    [Fact]
    public void FsxValuesNearSeattleMatchTheLessonFlights()
    {
        var root = new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(r => !string.IsNullOrEmpty(r) && Directory.Exists(r));
        if (root is null || FsxMagneticVariation.Load(root) is not { } m) return;
        // Private 3 flight: true heading 17.36 with the FSX heading bug on 000 (AP heading hold)
        Assert.InRange(m.At(47.7937, -122.3468), 16.9, 17.6);
        Assert.InRange(m.At(51.5, 0), -2.5, -1.0);      // London, 2006
        Assert.InRange(m.At(40.7, -74), -14.5, -13);    // New York
    }
}
