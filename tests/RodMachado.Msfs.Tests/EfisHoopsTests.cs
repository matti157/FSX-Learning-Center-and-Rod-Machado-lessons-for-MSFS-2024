using RodMachado.Lessons;
using RodMachado.Msfs;

namespace RodMachado.Msfs.Tests;

public class EfisHoopsTests
{
    // IPWT (KPWT ILS) from the FSX navdata: localizer antenna, glide slope antenna, true course 212.75, 3 degrees
    private const double LocLat = 47.48100, LocLon = -122.77359, GsLat = 47.49423, GsLon = -122.75934, GsAltM = 133.8;

    [Fact]
    public void HoopsLieOnTheLocalizerCentrelineAndTheGlidePath()
    {
        var hoops = EfisHoops.Path(LocLat, LocLon, GsLat, GsLon, GsAltM, 212.75, 3.0);
        Assert.True(hoops.Count > 30);
        foreach (var h in hoops)
        {
            // on the approach side: the localizer antenna is straight ahead along the landing course
            Assert.InRange(Geo.BearingTrue(h.Lat, h.Lon, LocLat, LocLon), 212.6, 212.9);
            Assert.Equal(212.75, h.HeadingTrue);
            Assert.Equal((GsAltM + h.DistanceM * Math.Tan(3 * Math.PI / 180)) / 0.3048, h.AltFeet, 3);
        }
        // spacing 300 m, rising about 52 ft per hoop
        Assert.Equal(300, Geo.DistanceNm(hoops[0].Lat, hoops[0].Lon, hoops[1].Lat, hoops[1].Lon) * 1852, 0);
        Assert.Equal(51.6, hoops[1].AltFeet - hoops[0].AltFeet, 1);
    }

    [Fact]
    public void TrueCourseIsTheCandidateClosestToTheAntennas()
    {
        var alignment = Geo.BearingTrue(GsLat, GsLon, LocLat, LocLon);   // about 216: the GS antenna stands beside the runway
        Assert.Equal(212.75, EfisHoops.TrueCourse(192.75, 20, 15, alignment), 2);   // magnetic + station declination
        Assert.Equal(212.75, EfisHoops.TrueCourse(212.75, 0, 0, alignment), 2);     // already true
    }
}
