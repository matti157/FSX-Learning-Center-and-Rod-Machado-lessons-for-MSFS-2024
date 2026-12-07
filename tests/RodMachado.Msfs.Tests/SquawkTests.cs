using RodMachado.Msfs;

namespace RodMachado.Msfs.Tests;

public class SquawkTests
{
    [Theory]
    [InlineData(0x1200, 1200)]   // BCO16 as MSFS may report it
    [InlineData(1200, 1200)]     // already a plain code
    [InlineData(0x4521, 4521)]
    public void TransponderCodeAsTheScriptsCompareIt(double raw, double code) =>
        Assert.Equal(code, MsfsLessonSim.Squawk(raw));
}
