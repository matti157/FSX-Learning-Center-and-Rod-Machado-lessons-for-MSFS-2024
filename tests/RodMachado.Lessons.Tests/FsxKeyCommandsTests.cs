using System.Text.RegularExpressions;
using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>Key Commands FSX -> MSFS (step 4): every row names MSFS controls by their localization key, never a key.</summary>
public class FsxKeyCommandsTests
{
    [Fact]
    public void EveryRowHasAnMsfsControlOrANote()
    {
        Assert.True(FsxKeyCommands.All.Count > 60);
        foreach (var row in FsxKeyCommands.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(row.FsxKeys), row.Function);
            Assert.True(row.Msfs.Count > 0 || row.Note is not null, row.Function);
            foreach (var c in row.Msfs)
            {
                // the keys were checked on 7/12 against the en-US.locPak of MSFS 2024 (all 109 are there)
                Assert.Matches(new Regex("^INPUT\\.KEY_[A-Z0-9_]+$"), c.Key);
                Assert.False(string.IsNullOrWhiteSpace(c.English), c.Key);
                Assert.DoesNotMatch(new Regex(@"\b(F\d{1,2}|CTRL|SHIFT|Num Pad)\b"), c.English);
            }
        }
        Assert.Equal(FsxKeyCommands.All.Count, FsxKeyCommands.All.Select(r => r.Group + "|" + r.Function).Distinct().Count());
    }

    [Fact]
    public void TheCommandsOfTheLessonTipsAreThere()
    {
        var keys = FsxKeyCommands.All.SelectMany(r => r.Msfs).Select(c => c.Key).ToHashSet();
        foreach (var k in new[] { "INPUT.KEY_FLAPS_INCR", "INPUT.KEY_FLAPS_DECR", "INPUT.KEY_GEARS_TOGGLE", "INPUT.KEY_BRAKES", "INPUT.KEY_PAUSE_TOGGLE",
                     "INPUT.KEY_THROTTLE_CUT", "INPUT.KEY_THROTTLE_FULL", "INPUT.KEY_THROTTLE_REVERSE_THRUST_HOLD", "INPUT.KEY_SPOILERS_ARM_TOGGLE", "INPUT.KEY_LANDING_LIGHTS_TOGGLE" })
            Assert.Contains(k, keys);
    }
}
