using RodMachado.FsxAssets.Patches;
using Xunit;

namespace RodMachado.FsxAssets.Tests;

public class StartCorrectionsTests
{
    [Fact]
    public void InstrumentTwoStartsFurtherBack()
    {
        Assert.Equal(2.5, StartCorrections.MoveBack("instr/Lesson 2.FLT"));
        Assert.Equal(1.5, StartCorrections.MoveBack("priv/Lesson 3.FLT"));
        Assert.Equal(3.0, StartCorrections.MoveBack("instr/Lesson 1.flt"));
        Assert.Equal(2.5, StartCorrections.MoveBack(@"instr\lesson 2.flt"));
        Assert.Equal(0, StartCorrections.MoveBack("instr/Lesson 3.flt"));
    }

    [Fact]
    public void BackGoesAgainstTheHeading()
    {
        // heading 090: 1 nm back is 1 nm west, same latitude
        var (lat, lon) = StartCorrections.Back(47.0, -122.0, 90, 1);
        Assert.Equal(47.0, lat, 6);
        Assert.Equal(-122.0 - 1.0 / 60 / Math.Cos(47.0 * Math.PI / 180), lon, 6);
        // heading 105 (Instrument 2): further west and a little north
        var (lat2, lon2) = StartCorrections.Back(47.69, -122.506, 105, 2.5);
        Assert.True(lat2 > 47.69 && lon2 < -122.506);
    }

    [Fact]
    public void StudentFiveStartsOnTheMsfsTaxiway()
    {
        var place = StartCorrections.Place(@"student\lesson 5.flt");
        Assert.NotNull(place);
        // on the connector at the runway 20 end of KPWT, west of the runway (MSFS taxiway data, 18/11)
        Assert.InRange(place!.Value.Lat, 47.4970, 47.4978);
        Assert.InRange(place.Value.Lon, -122.7595, -122.7585);
        Assert.Null(StartCorrections.Place("student/lesson 7.flt"));
    }

    [Fact]
    public void CommercialTwoStartsOnTheMsfsRunwayOf8S2()
    {
        // MSFS 8S2 07/25 (compat 21/11): center 47.51475, -120.48467, heading 090 true, 548 x 15 m
        var place = StartCorrections.Place(@"comm\lesson 2.flt");
        Assert.NotNull(place);
        var cross = (place!.Value.Lat - 47.51475) * 111195;
        var along = (place.Value.Lon + 120.48467) * 111320 * Math.Cos(47.51475 * Math.PI / 180);
        Assert.InRange(cross, -2, 2);          // on the centerline (FSX: 9 m north, on the grass)
        Assert.InRange(along, -270, -250);     // inside the runway, at the runway 07 end (FSX: 275 m, beyond it)
    }
}
