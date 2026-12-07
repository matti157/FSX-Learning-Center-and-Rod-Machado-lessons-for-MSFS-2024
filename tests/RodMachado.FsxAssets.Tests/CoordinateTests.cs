using RodMachado.FsxAssets.Activities;
using Xunit;

namespace RodMachado.FsxAssets.Tests;

public class CoordinateTests
{
    [Theory]
    [InlineData("N047° 51.26' 24.2224\"", "N047° 51' 39.8224\"")]   // FSX instr Lesson 3
    [InlineData("W122° 18.75' 47.3433\"", "W122° 19' 32.3433\"")]
    [InlineData("N047* 29.84'", "N047° 29' 50.4000\"")]                  // FSX student Lesson 5
    [InlineData("N047° 48' 48.9283\"", "N047° 48' 48.9283\"")]      // already standard
    public void NormalizesFsxCoordinates(string fsx, string msfs) =>
        Assert.Equal(msfs, ActivityFlightBuilder.NormalizeCoordinate(fsx));
}
