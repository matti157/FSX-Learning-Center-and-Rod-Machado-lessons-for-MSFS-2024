using RodMachado.FsxAssets.Patches;

namespace RodMachado.FsxAssets.Tests;

public class AblPatcherTests
{
    // Synthetic script shaped like the original (no Microsoft content).
    private const string Script = """
        const
        	KPAETower       = 120.200;
        code
        	if (Diff (Comm1.Frequency,KPAETower) < 0.001) then
        		nState = 1;
        	endif;
        """;

    [Fact]
    public void AppliesTheKpaeTowerPatch()
    {
        var (text, results) = AblPatcher.Apply("priv\\lesson 5.abl", Script);

        Assert.True(results.Single(r => r.Patch.Id == "priv-5-kpae-tower").Applied);
        Assert.Contains("KPAETowerAlt    = 132.950;", text);
        Assert.Contains("(Diff (Comm1.Frequency,KPAETowerAlt) < 0.001)", text);
    }

    [Fact]
    public void SkipsThePatchWhenTheFileDoesNotMatch()
    {
        var original = Script.Replace("120.200", "132.950");

        var (text, results) = AblPatcher.Apply("priv/lesson 5.abl", original);

        Assert.False(results.Single(r => r.Patch.Id == "priv-5-kpae-tower").Applied);
        Assert.DoesNotContain("KPAETowerAlt", text);
    }

    [Fact]
    public void IgnoresOtherFiles() =>
        Assert.Empty(AblPatcher.Apply("priv/lesson 99.abl", Script).Results);

    [Fact]
    public void ReservePatchesAreNotInstalledButMatchTheFsxScripts()
    {
        Assert.NotEmpty(KnownPatches.Reserve);
        Assert.DoesNotContain(KnownPatches.Reserve, r => KnownPatches.All.Any(a => a.Id == r.Id));

        var root = new[] { Environment.GetEnvironmentVariable("FSX_ROOT"), @"C:\Program Files (x86)\Steam\steamapps\common\FSX" }
            .FirstOrDefault(r => !string.IsNullOrEmpty(r) && Directory.Exists(r));
        if (root is null) return;
        foreach (var patch in KnownPatches.Reserve)
        {
            var path = FsxInstallation.ResolveCaseInsensitive(Path.Combine(root, "lessons"), patch.File);
            Assert.True(path is not null, $"{patch.Id}: {patch.File} not found");
            var patched = patch.TryApply(File.ReadAllText(path!));
            Assert.NotNull(patched);
            Assert.Contains(patch.Id, patched);
        }
    }
}

// Lesson bench 30/11/2026: the three new patches, on synthetic scripts written like the FSX ones.
public class BenchPatchesTests
{
    [Fact]
    public void CommercialOneTurnsTheRunwayCheckOnInCaseFinal3()
    {
        const string script = "case CaseFinal3:\n\tnSpeedTarget = 105;\n\tfnSQ_NormalMsg(s101,0);\n\tfnSQ_Play(\"C1-101\");\nendcase;\n";
        var (text, results) = AblPatcher.Apply("comm/lesson 1.abl", script);
        Assert.True(results.Single(r => r.Patch.Id == "comm-1-runway-check-on-final").Applied);
        Assert.Contains("fnSQ_NormalMsg(s101,0);\n\t\t\tif not bRunwayCheck then fnTolerance(TF_RUNWAY,ON,0); endif;", text);
    }

    [Fact]
    public void AtpOneInterceptsTheSeattleCourseOnHeading210()
    {
        // 2/12 23:23: 20 degrees more than Rod's 190, the 161 course reached sooner
        const string script = "case CaseFinal1:\n\t\t\t\tnVORSelect \t\t\t= 1;\n\t\t\t\tAP.Altitude\t\t\t= 8000;\n\t\t\t\tAP.Airspeed\t\t\t= 250;\n"
                            + "\t\t\t\tAP.Heading \t\t\t= 190;\n\t\t\t\tVHFNAV1.OBS \t\t= 161;\nendcase;\ncase CaseFinal1_1:\n\t\t\t\tAP.Heading \t\t\t= 161;\nendcase;\n";
        var (text, results) = AblPatcher.Apply("atp/lesson 1.abl", script);
        Assert.True(results.Single(r => r.Patch.Id == "atp-1-intercept-heading").Applied);
        Assert.Contains("AP.Heading \t\t\t= 210;", text);
        Assert.Contains("AP.Heading \t\t\t= 161;", text);
        Assert.DoesNotContain("= 190;", text);
    }

    [Fact]
    public void CommercialCheckrideClimbsAt25And2500()
    {
        const string script = "case CaseClimb1_1:\n\tnMPTarget = 22;\n\tnRPMTarget = 2300;\nendcase;\ncase CaseClimb1_3:\n\tnMPTarget = 22;\n\tnRPMTarget = 2300;\nendcase;\n";
        var (text, results) = AblPatcher.Apply("comm/commercial checkride.abl", script);
        Assert.True(results.Single(r => r.Patch.Id == "comm-checkride-climb-power").Applied);
        var climb = text[..text.IndexOf("case CaseClimb1_3", StringComparison.Ordinal)];
        Assert.Contains("nMPTarget = 25;", climb);
        Assert.Contains("nRPMTarget = 2500;", climb);
        Assert.Contains("nMPTarget = 22;", text[text.IndexOf("case CaseClimb1_3", StringComparison.Ordinal)..]);
    }

    [Fact]
    public void InstrumentOneAcceptsBothSidesOfTheOutboundCourse()
    {
        const string script = "case CaseTOD1_1:\n\tif (abs(nLocalizer + 180) <= 2) then\n\tendif;\nendcase;\n";
        var (text, results) = AblPatcher.Apply("instr/Lesson 1.abl", script);
        Assert.True(results.Single(r => r.Patch.Id == "instr-1-outbound-either-side").Applied);
        Assert.Contains("abs(abs(nLocalizer) - 180) <= 2", text);
    }
}
