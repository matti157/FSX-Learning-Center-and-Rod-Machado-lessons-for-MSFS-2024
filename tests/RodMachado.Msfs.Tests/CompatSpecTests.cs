using System.Runtime.CompilerServices;
using System.Collections;
using System.Reflection;
using RodMachado.Msfs;

namespace RodMachado.Msfs.Tests;

/// <summary>The embedded compat-spec.json loads in the probe and covers every lesson level (ported or not).</summary>
public class CompatSpecTests
{
    private static List<object> Spec()
    {
        var load = typeof(CompatibilityProbe).GetMethod("LoadSpec", BindingFlags.NonPublic | BindingFlags.Static)!;
        return ((IEnumerable)load.Invoke(null, null)!).Cast<object>().ToList();
    }

    private static T Get<T>(object o, string name) => (T)o.GetType().GetProperty(name)!.GetValue(o)!;

    [Fact]
    public void SpecCoversAllLevels()
    {
        var spec = Spec();
        var levels = spec.Select(l => Get<string>(l, "Level")).Distinct().ToHashSet();
        foreach (var level in new[] { "student", "priv", "instr", "comm", "atp", "solo" })
            Assert.Contains(level, levels);
        Assert.All(spec.Where(l => Get<string>(l, "Level") is "student" or "priv" or "instr"), l => Assert.True(Get<bool>(l, "Ported")));
        Assert.All(spec.Where(l => Get<string>(l, "Level") is "comm" or "atp"), l => Assert.False(Get<bool>(l, "Ported")));
    }

    [Fact]
    public void SpecHasTheChecksFoundSoFar()
    {
        var spec = Spec();
        object Lesson(string id) => spec.Single(l => Get<string>(l, "Id") == id);

        // Private 5: the KPAE tower frequency the script waits for (FSX 120.200, the bug fixed by priv-5-kpae-tower)
        var radios = Get<IEnumerable>(Lesson("priv/Lesson 5"), "Radios").Cast<ITuple>().Select(t => ((double)t[0]!, (string)t[1]!)).ToList();
        Assert.Contains((120.2, "COM"), radios);
        // KPAE runway polygons (case-insensitive nPoint[3,Lon], fixed 18/11)
        Assert.NotEmpty(Get<IList>(Lesson("priv/Lesson 5"), "Polygons"));
        Assert.NotEmpty(Get<IList>(Lesson("instr/Lesson 1"), "Polygons"));
        // Instrument 2 reads the marker beacons (instr-2-middle-marker)
        Assert.True(Get<bool>(Lesson("instr/Lesson 2"), "UsesMarkers"));
        // Student 7 boundaries (Bremerton pattern limits)
        Assert.NotEmpty(Get<IList>(Lesson("student/lesson 7"), "Boundaries"));
        // aircraft of the not-yet-ported levels
        Assert.Equal("Beech Baron 58", Get<string>(Lesson("comm/lesson 1"), "Aircraft"));
        Assert.Equal("Boeing 737-800", Get<string>(Lesson("atp/lesson 1"), "Aircraft"));
    }
}
