using System.Xml.Linq;
using RodMachado.Msfs;

namespace RodMachado.Msfs.Tests;

public class BridgeInstrumentsTests
{
    private static string BridgeXml()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "msfs", "bridge", "PackageSources", "Bridge", "RML_Bridge.xml");
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException("RML_Bridge.xml not found above the test folder");
    }

    [Fact]
    public void EveryInstrumentHasHighlightAndStopTriggersInTheBridge()
    {
        var document = XDocument.Load(BridgeXml());
        var conditions = document.Descendants("ReversePolishCondition").Select(e => e.Value.Trim()).ToHashSet();
        var parts = document.Descendants("SimMission.FocusInstrumentAction")
            .Select(e => (Part: e.Element("InstrumentPartId")!.Value, On: e.Element("SetHighlight")!.Value))
            .ToList();

        foreach (var instrument in BridgeInstruments.All)
        {
            Assert.Contains($"(L:RML_FOCUS, Number) {instrument.Index} ==", conditions);
            Assert.Contains($"(L:RML_FOCUS, Number) -{instrument.Index} ==", conditions);
            foreach (var part in instrument.PartIds)
            {
                Assert.Contains((part, "True"), parts);
                Assert.Contains((part, "False"), parts);
            }
        }
        Assert.Equal(BridgeInstruments.All.Count(), BridgeInstruments.All.Select(i => i.Index).Distinct().Count());
    }

    /// <summary>A value of L:RML_FOCUS fires every PartId of its instrument (G58 and 737: the template ids, 3/12).</summary>
    [Fact]
    public void OneValueHighlightsEveryPartIdOfTheInstrument()
    {
        var document = XDocument.Load(BridgeXml());
        var partOf = document.Descendants("SimMission.FocusInstrumentAction")
            .ToDictionary(e => e.Attribute("InstanceId")!.Value, e => (Part: e.Element("InstrumentPartId")!.Value, On: e.Element("SetHighlight")!.Value));
        foreach (var instrument in BridgeInstruments.All)
            foreach (var (value, on) in new[] { (instrument.Index, "True"), (-instrument.Index, "False") })
            {
                var trigger = document.Descendants("SimMission.PropertyTrigger")
                    .Single(t => t.Element("ReversePolishCondition")!.Value.Trim() == $"(L:RML_FOCUS, Number) {value} ==");
                var fired = trigger.Descendants("ObjectReference").Select(r => partOf[r.Attribute("InstanceId")!.Value]).ToList();
                Assert.Equal(instrument.PartIds.Select(p => (p, on)), fired);
            }
    }

    [Theory]
    [InlineData("Flaps", null, 8)]
    [InlineData("Flaps", "C172", 8)]
    [InlineData("Flaps", "B737Max8", 31)]
    [InlineData("Flaps Switch", "BaronG58", 21)]
    [InlineData("Autobrake", "B737Max8", 32)]
    [InlineData("Landing Lights", "B737Max8", 33)]
    [InlineData("Main Set", "B737Max8", 34)]
    [InlineData("Gear Lever", "B737Max8", 35)]
    [InlineData("Vertical Speed", "B737Max8", 36)]
    [InlineData("Gear Lights", "BaronG58", 22)]
    [InlineData("33", null, 33)]
    public void FindsTheGaugesOfEachAircraft(string name, string? profile, int index) =>
        Assert.Equal(index, BridgeInstruments.Find(name, profile)!.Index);

    /// <summary>Every gauge the Commercial and ATP scripts highlight that has an MSFS counterpart is mapped (3/12).</summary>
    [Theory]
    [InlineData("BaronG58", "Flaps Switch", "Gear Lights")]                                                         // Commercial 1
    [InlineData("B737Max8", "Flaps", "Autobrake", "Landing Lights", "Main Set", "Gear Lever", "Vertical Speed")]   // ATP 1
    public void TheMultiEngineLessonsFindTheirGauges(string profile, params string[] gauges)
    {
        foreach (var gauge in gauges)
            Assert.Contains(BridgeInstruments.For(profile), i => i.FsxNames.Contains(gauge));
        Assert.Null(BridgeInstruments.Find("RMI", "B737Max8"));                 // no RMI on the MAX
        Assert.Null(BridgeInstruments.Find("Airspeed", "B737Max8"));            // the C172 gauges stay on the C172
    }

    [Theory]
    [InlineData("Airspeed", 1)]
    [InlineData("vertical speed", 4)]
    [InlineData("Heading_Indicator", 5)]
    [InlineData("Vor1", 10)]
    [InlineData("12", 12)]
    public void FindsFsxGaugeNames(string name, int index) =>
        Assert.Equal(index, BridgeInstruments.Find(name)!.Index);
}

public class BridgeClipsTests
{
    [Fact]
    public void ClipsMatchTheBridgeTriggers()
    {
        var path = typeof(BridgeInstrumentsTests).GetMethod("BridgeXml", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .Invoke(null, null) as string;
        var document = System.Xml.Linq.XDocument.Load(path!);
        // Rod's clips (the test dialogs RML_SayTest_n and RML_Hush_n aside)
        var rod = document.Descendants("SimMission.DialogAction").Where(d => d.Attribute("id")!.Value.StartsWith("RML_Say_")).ToList();
        Assert.Equal(BridgeClips.All.Select(clip => VoiceKey(clip).Replace('.', '_') + ".wav"), rod.Select(d => d.Element("SoundFileName")!.Value));
        Assert.Equal(BridgeClips.All.Select(clip => "TT:" + VoiceKey(clip)), rod.Select(d => d.Element("Text")!.Value));
        Assert.Contains($"(L:RML_SAY, Number) {BridgeClips.All.Count} ==",
            document.Descendants("ReversePolishCondition").Select(e => e.Value.Trim()));
    }

    /// <summary>The clips taken from FS2002 must have their trigger too (1/12: sent, never heard, they were not in the bridge).</summary>
    [Fact]
    public void TheFs2002ClipsAreInTheBridge()
    {
        foreach (var clip in RodMachado.FsxAssets.FsxInstallation.Fs2002OnlyClips)
            Assert.NotNull(BridgeClips.Find(clip));
        // appended: the indexes of the FSX clips do not move
        Assert.Equal(1166, BridgeClips.Find("S3-61"));
        Assert.Equal(1172, BridgeClips.Find("s5-15"));
    }

    [Fact]
    public void RodCanBeStopped()
    {
        var path = typeof(BridgeInstrumentsTests).GetMethod("BridgeXml", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .Invoke(null, null) as string;
        var document = System.Xml.Linq.XDocument.Load(path!);
        // L:RML_STOPQ 1: StopObjectActionQueueAction on the queues of every RML_SAY trigger
        var triggers = document.Descendants("SimMission.PropertyTrigger")
            .Where(t => t.Element("ReversePolishCondition")!.Value.StartsWith("(L:RML_SAY, Number)"))
            .Select(t => (Id: t.Attribute("id")!.Value, Guid: t.Attribute("InstanceId")!.Value)).ToList();
        Assert.Equal(BridgeClips.All.Count, triggers.Count);
        var stop = Assert.Single(document.Descendants("SimMission.StopObjectActionQueueAction"));
        Assert.Equal(triggers, stop.Element("ObjectReferenceList")!.Elements("ObjectReference")
            .Select(r => (r.Attribute("id")!.Value, r.Attribute("InstanceId")!.Value)));
        var trigger = Assert.Single(document.Descendants("SimMission.PropertyTrigger"),
            t => t.Element("ReversePolishCondition")!.Value.Trim() == "(L:RML_STOPQ, Number) 1 ==");
        Assert.Equal(stop.Attribute("InstanceId")!.Value, trigger.Descendants("ObjectReference").Single().Attribute("InstanceId")!.Value);
        // tests of 22/11 evening: input filter, fade
        foreach (var (lvar, values) in new[] { ("RML_FILTER", new[] { 1, 3, 9 }), ("RML_FADE", new[] { 1, 2 }) })
            foreach (var n in values) Assert.Contains($"(L:{lvar}, Number) {n} ==", document.Descendants("ReversePolishCondition").Select(e => e.Value.Trim()));
        // the MSFS assistances are left to the pilot (7/12, step 10bis): the instructions say which to switch off
        Assert.Empty(document.Descendants("SimMission.ChangeAssistanceItemAction"));
        // the stop works only with Rod's clips suspendable and skippable (tested 22/11 18:49 and 21:51)
        var rod = document.Descendants("SimMission.DialogAction").Where(d => d.Attribute("id")!.Value.StartsWith("RML_Say_")).ToList();
        Assert.All(rod, d => Assert.Equal(("True", "True"), (d.Element("CanBeSuspended")!.Value, d.Element("Skippable")!.Value)));
        // the pilot's throttle filter: the KEY_ axes that worked, and the throttle keys
        var filter = document.Descendants("SimMission.FilterInputKeyAction").First(a => a.Attribute("id")!.Value == "RML_Filter_1");
        var keys = filter.Elements("DisableInput").Select(e => e.Attribute("InputKey")!.Value).ToList();
        Assert.Contains("KEY_THROTTLE_AXIS_SET_EX1", keys);
        Assert.Contains("KEY_THROTTLE_CUT", keys);
        Assert.DoesNotContain("KEY_THROTTLE1_SET", keys);   // the event Rod uses must not be filtered
    }

    [Fact]
    public void TheBridgeOpensThePanelAndCountsTheReadyToFlyClick()
    {
        var path = typeof(BridgeInstrumentsTests).GetMethod("BridgeXml", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .Invoke(null, null) as string;
        var document = System.Xml.Linq.XDocument.Load(path!);
        var actions = document.Descendants().Where(e => e.Attribute("InstanceId") is not null && e.Name != "ObjectReference")
            .ToDictionary(e => e.Attribute("InstanceId")!.Value, e => e);
        // every reference points at an object of the bridge (or at the player: the RPN's ObjectReferenceList)
        const string player = "{1CCF6D89-BA36-445f-B5C8-47571ABC0773}";
        Assert.All(document.Descendants("ObjectReference"), r => Assert.True(actions.ContainsKey(r.Attribute("InstanceId")!.Value)
            || r.Attribute("InstanceId")!.Value == player, r.ToString()));
        System.Xml.Linq.XElement Action(string lvar, int n) => actions[document.Descendants("SimMission.PropertyTrigger")
            .Single(t => t.Element("ReversePolishCondition")!.Value.Trim() == $"(L:{lvar}, Number) {n} ==")
            .Descendants("ObjectReference").Single().Attribute("InstanceId")!.Value];
        // L:RML_PANEL 1 / 3: our toolbar panel opened and closed (MsfsLessonSim LessonCommand.ShowPanel)
        Assert.Equal("PANEL_RODMACHADO_LESSONS_SHOW", Action("RML_PANEL", 1).Descendants("FlowEvent").Single().Attribute("id")!.Value);
        Assert.Equal("PANEL_RODMACHADO_LESSONS_HIDE", Action("RML_PANEL", 3).Descendants("FlowEvent").Single().Attribute("id")!.Value);
        // the Tutorial mission object did nothing (FreeFlight owns the activity): gone
        Assert.Empty(document.Descendants("SimMission.Tutorial"));
        // flow probe round 2: every RPN runs on the player (round 1 had no ObjectReferenceList and never moved)
        var rpn = document.Descendants("SimMission.ExecuteRPNAction").ToList();
        Assert.Equal(RodMachado.Msfs.FlowWatch.Names.Length + 1, rpn.Count);   // the counters, the ready-to-fly click
        Assert.All(rpn, a => Assert.Equal(player, a.Element("ObjectReferenceList")!.Element("ObjectReference")!.Attribute("InstanceId")!.Value));
        // the counters in the order of FlowWatch.Names: the flow events (the landing probes and the RPN test went on 3/12)
        var flow = document.Descendants("SimMission.FlowEventTrigger").Where(t => t.Element("Descr")!.Value.StartsWith("Probe:")).ToList();
        Assert.Equal(RodMachado.Msfs.FlowWatch.Names.Skip(RodMachado.Msfs.FlowWatch.FirstFlowEvent).Take(RodMachado.Msfs.FlowWatch.FlowEventCount),
            flow.Select(t => t.Descendants("FlowEvent").Single().Attribute("id")!.Value));
        Assert.Empty(document.Descendants().Where(e => e.Name.LocalName.EndsWith("LandingTrigger")));
        Assert.Equal(RodMachado.Msfs.FlowWatch.FirstFlowEvent + RodMachado.Msfs.FlowWatch.FlowEventCount, RodMachado.Msfs.FlowWatch.Names.Length);
        Assert.DoesNotContain(document.Descendants("ReversePolishCondition"), e => e.Value.Contains("RML_TEXT") || e.Value.Contains("RML_RPN"));
        foreach (var (t, i) in flow.Select((t, i) => (t, i)))
        {
            var n = RodMachado.Msfs.FlowWatch.FirstFlowEvent + i + 1;
            Assert.Equal($"(L:RML_EV_{n}, Number) 1 + (>L:RML_EV_{n}, Number)",
                actions[t.Descendants("ObjectReference").Single().Attribute("InstanceId")!.Value].Element("RPNCode")!.Value);
        }
        // Rod flies with the MSFS AI: dropped (23/11), nothing gave the controls back
        Assert.Empty(document.Descendants("SimMission.AITakeControlsAction"));
        // the toolbar panels forced off did nothing from a FlowEventAction (23/11): gone
        Assert.DoesNotContain(document.Descendants("FlowEvent"), e => e.Attribute("id")!.Value.EndsWith("_FORCE_DISABLED"));
        // the ready-to-fly click: END_BRIEFING counts in L:RML_READY (read by the instructor) and opens our panel
        var ready = document.Descendants("SimMission.FlowEventTrigger")
            .Single(t => t.Descendants("FlowEvent").Single().Attribute("id")!.Value == "END_BRIEFING" && t.Descendants("ObjectReference").Count() == 2);
        var readyActions = ready.Descendants("ObjectReference").Select(r => actions[r.Attribute("InstanceId")!.Value]).ToList();
        Assert.Contains(readyActions, a => a.Element("RPNCode")?.Value == "(L:RML_READY, Number) 1 + (>L:RML_READY, Number)");
        Assert.Contains(readyActions, a => a.Descendants("FlowEvent").Any(e => e.Attribute("id")!.Value == "PANEL_RODMACHADO_LESSONS_SHOW"));
        Assert.Empty(document.Descendants("SimMission.FlowStateAction"));
    }

    private static string VoiceKey(string clip) =>
        "RML.CLIP." + System.IO.Path.GetFileNameWithoutExtension(clip).ToUpperInvariant().Replace('-', '_'); // = ActivityPackageBuilder.VoiceKey

    [Theory]
    [InlineData("P1-1")]
    [InlineData("p1-1.wav")]
    public void FindsClipsByFsxName(string name) =>
        Assert.Equal("p1-1.wav", BridgeClips.All[BridgeClips.Find(name)!.Value - 1]);
}

/// <summary>The flight MSFS loads tells the lesson: the activity folder, or a lesson-like file name (solo flights since 4/12).</summary>
public class FlightWatcherLessonIdTests
{
    [Theory]
    [InlineData(@"C:\Community\FsxLearningCenter_by_matti157\Missions\matti157\RodMachadoLessons\Private_Lesson01\Private_Lesson01.FLT", "Private_Lesson01")]
    [InlineData(@"C:\Community\FsxLearningCenter_by_matti157\Missions\matti157\RodMachadoLessons\Solo_ATP_FullIls\Solo_ATP_FullIls.FLT", "Solo_ATP_FullIls")]
    [InlineData(@"C:\Users\x\Saved\Solo_Private_Xwind.FLT", "Solo_Private_Xwind")]
    [InlineData(@"C:\Users\x\Saved\My flight.FLT", null)]
    public void FindsTheLessonOfAFlight(string path, string? id) => Assert.Equal(id, RodMachado.Msfs.FlightWatcher.LessonId(path));
}
