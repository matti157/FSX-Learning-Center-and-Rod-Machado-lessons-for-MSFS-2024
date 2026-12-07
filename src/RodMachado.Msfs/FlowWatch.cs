using System.Runtime.InteropServices;
using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// Probe of 22/11/2026 (console "flowwatch"): what happens, and when, while an activity loads and the pilot clicks
/// "ready to fly". It logs the bridge's event counters (L:RML_EV_n: loading triggers and flow events, see
/// generate_bridge.py WATCHED_FLOW_EVENTS), the camera state, the simulation time and the SimConnect system events
/// (Sim, SimStart, SimStop, Pause_EX1, Paused, Unpaused, View, FlightLoaded), with the time of each change.
/// Round 2 (23/11): the counters need the ExecuteRPNAction's ObjectReferenceList (round 1 never moved). The RPN test and
/// the MSFS landing probes were removed on 3/12 (landing evaluation out of the project). Started and stopped by the same
/// command: the console stays free for the other tests meanwhile.
/// </summary>
public sealed class FlowWatch : IDisposable
{
    /// <summary>Names of L:RML_EV_1..n (same order as the bridge).</summary>
    public static readonly string[] Names =
    [
        "OnSpawnTrigger", "OnEndLoading full", "OnEndLoading restart", "OnEndLoading flight file", "OnLaunchTrigger",
        "SHOW_MISSION_STARTUP", "HIDE_MISSION_STARTUP", "END_BRIEFING", "SHOW_LOADING", "HIDE_LOADING",
        "PAUSE_SIM", "UNPAUSE_SIM", "SHOW_PAUSEMENU", "HIDE_PAUSEMENU", "RESUMEFROMPAUSE", "SHOW_HUD", "HIDE_HUD",
    ];

    /// <summary>The bridge's flow event triggers: Names[FirstFlowEvent .. FirstFlowEvent + FlowEventCount).</summary>
    public const int FirstFlowEvent = 5, FlowEventCount = 12;

    private static readonly string[] SystemEvents = ["Sim", "SimStart", "SimStop", "Pause_EX1", "Paused", "Unpaused", "View", "Crashed", "CrashReset"];
    /// <summary>The L:vars read: the counters.</summary>
    private static readonly string[] LVars = [.. Names.Select((_, i) => $"L:RML_EV_{i + 1}")];

    private const uint Definition = 9100, Request = 9100, FirstEvent = 9200, FlightLoadedEvent = 9299;

    private readonly SimConnectClient _client;
    private readonly Action<string> _log;
    private readonly DateTime _start = DateTime.Now;
    private double[]? _last;

    public FlowWatch(SimConnectClient client, Action<string> log)
    {
        _client = client;
        _log = log;
        _client.DataReceived += OnData;
        _client.EventReceived += OnEvent;
        _client.MessageReceived += OnMessage;
        foreach (var lvar in LVars)
        {
            var name = lvar;
            _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, Definition, name, "number", SimConnectDataType.Float64, 0, SimConnectNative.Unused), $"AddToDataDefinition({name})");
        }
        foreach (var (name, unit) in new[] { ("CAMERA STATE", "number"), ("SIMULATION TIME", "seconds"), ("SIM ON GROUND", "bool"), ("AIRSPEED INDICATED", "knots") })
            _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, Definition, name, unit, SimConnectDataType.Float64, 0, SimConnectNative.Unused), $"AddToDataDefinition({name})");
        RequestData();
        for (var i = 0; i < SystemEvents.Length; i++)
        {
            var (id, name) = (FirstEvent + (uint)i, SystemEvents[i]);
            _client.Call(h => SimConnectNative.SimConnect_SubscribeToSystemEvent(h, id, name), $"Subscribe {name}");
        }
        _client.Call(h => SimConnectNative.SimConnect_SubscribeToSystemEvent(h, FlightLoadedEvent, "FlightLoaded"), "Subscribe FlightLoaded");
        Log("watching: load a lesson from the MSFS menu, wait on the ready-to-fly screen, click, pause and resume; \"flowwatch\" again stops");
    }

    // every visual frame, also while paused; only when something changed. Asked again when a flight loads or the sim
    // starts: in the menu there is no user aircraft yet.
    private void RequestData() =>
        _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(h, Request, Definition, SimConnectNative.UserAircraft, SimConnectPeriod.VisualFrame, 1, 0, 0, 0), "RequestDataOnSimObject(flow)");

    private void Log(string text) => _log($"  {DateTime.Now:HH:mm:ss.f} (+{(DateTime.Now - _start).TotalSeconds,6:0.0} s)  {text}");

    private void OnData(uint requestId, nint data)
    {
        if (requestId != Request) return;
        var values = new double[LVars.Length + 4];
        Marshal.Copy(data, values, 0, values.Length);
        var last = _last;
        _last = values;
        for (var i = 0; i < Names.Length; i++)
            if (last is null ? values[i] != 0 : values[i] != last[i])
                Log($"bridge: {Names[i]} (L:RML_EV_{i + 1} = {values[i]:0})");
        var n = LVars.Length;
        if (last is null || values[n] != last[n]) Log($"camera state {values[n]:0}");
        if (last is not null && values[n + 2] != last[n + 2])
            Log(values[n + 2] != 0 ? $"MAIN GEAR ON THE GROUND (IAS {values[n + 3]:0} kt)" : $"airborne (IAS {values[n + 3]:0} kt)");
        if (last is null || Math.Abs(values[n + 1] - last[n + 1]) > 2 || values[n + 1] < last[n + 1])
            Log($"simulation time {values[n + 1]:0.0} s (on ground {values[n + 2]:0}, IAS {values[n + 3]:0} kt)");
    }

    private void OnEvent(uint eventId, uint data)
    {
        if (eventId >= FirstEvent && eventId < FirstEvent + SystemEvents.Length)
        {
            Log($"system event {SystemEvents[eventId - FirstEvent]} = {data}");
            if (SystemEvents[eventId - FirstEvent] is "SimStart" or "Sim") RequestData();
        }
    }

    private void OnMessage(uint id, nint data, uint size)
    {
        if (id != (uint)SimConnectRecvId.EventFilename || (uint)Marshal.ReadInt32(data, 16) != FlightLoadedEvent) return;
        Log($"system event FlightLoaded {Marshal.PtrToStringAnsi(data + 24) ?? ""}");
        RequestData();
    }

    public void Dispose()
    {
        _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(h, Request, Definition, SimConnectNative.UserAircraft, SimConnectPeriod.Never, 0, 0, 0, 0), "Stop flow data");
        for (var i = 0; i < SystemEvents.Length; i++)
        {
            var id = FirstEvent + (uint)i;
            _client.Call(h => SimConnectNative.SimConnect_UnsubscribeFromSystemEvent(h, id), "Unsubscribe");
        }
        _client.Call(h => SimConnectNative.SimConnect_UnsubscribeFromSystemEvent(h, FlightLoadedEvent), "Unsubscribe FlightLoaded");
        _client.DataReceived -= OnData;
        _client.EventReceived -= OnEvent;
        _client.MessageReceived -= OnMessage;
    }
}
