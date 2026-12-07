using System.Runtime.InteropServices;
using System.Text;
using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// "compat watch" (21/11/2026): the 737 MAX does not tell its autothrottle state in any SimVar. The input events (the MCP
/// buttons) can be READ with SimConnect_GetInputEvent: this mode sends nothing, it logs which input events change while the
/// user presses the MCP buttons by hand (A/T ARM, SPEED, N1, LVL CHG, HDG SEL, VOR LOC, LNAV, VNAV...).
/// </summary>
public sealed partial class CompatibilityProbe
{
    private const uint GetInputBase = 60_000;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<uint, (int Type, double Number, string Text)> _inputValues = new();

    private void OnGetInputEvent(nint data)
    {
        // SIMCONNECT_RECV (12 bytes) + RequestID + eType + Value (the header is packed to 1 byte)
        var request = (uint)Marshal.ReadInt32(data, 12);
        var type = Marshal.ReadInt32(data, 16);
        double number = double.NaN;
        var text = "";
        if (type == 0) number = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(data, 20));
        else text = Ansi(data + 20, 64);
        _inputValues[request] = (type, number, text);
    }

    /// <summary>The current values of some input events (null = no answer).</summary>
    private async Task<Dictionary<string, string?>> ReadInputs(IReadOnlyList<string> names)
    {
        var requests = new Dictionary<string, uint>();
        var i = 0u;
        foreach (var name in names)
        {
            ulong hash;
            lock (_inputEvents)
                if (!_inputHashes.TryGetValue(name, out hash)) continue;
            var request = GetInputBase + i++;
            _inputValues.TryRemove(request, out _);
            requests[name] = request;
            _client.Call(h => SimConnectNative.SimConnect_GetInputEvent(h, request, hash), $"GetInputEvent({name})");
        }
        for (var wait = 0; wait < 30 && requests.Values.Any(r => !_inputValues.ContainsKey(r)); wait++) await Task.Delay(100);
        return requests.ToDictionary(kv => kv.Key, kv => _inputValues.TryGetValue(kv.Value, out var v)
            ? (v.Type == 0 ? v.Number.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : v.Text)
            : null);
    }

    private async Task ProbeWatchInputs()
    {
        var onGround = await Read("SIM ON GROUND", "bool");
        if (onGround is null || onGround.Value != 0) { Log("SKIPPED (on the ground)."); return; }
        var title = await ReadString("TITLE") ?? "";
        Log($"Aircraft '{title}'. Press the MCP buttons BY HAND, one every ~8 s, in the order the instructions give; nothing is sent from here.");

        _inputEventsDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_inputEvents) _inputEvents.Clear();
        _client.Call(h => SimConnectNative.SimConnect_EnumerateInputEvents(h, InputEventsRequest), "EnumerateInputEvents");
        await Task.WhenAny(_inputEventsDone.Task, Task.Delay(5000));
        await Task.Delay(1000);
        List<string> names;
        lock (_inputEvents) names = _inputEvents.Distinct().OrderBy(n => n).ToList();
        // the MCP/FMC/autopilot related ones: what the buttons are called is not known beforehand
        var watched = names.Where(n => n.StartsWith("FCC_") || n.StartsWith("PROCEDURE_") || n.StartsWith("FMC_") || n.StartsWith("MCP")
            || n.Contains("AUTOTHROTTLE") || n.Contains("AUTOPILOT") || n.Contains("THROTTLE") || n.Contains("CWS") || n.Contains("DISENGAGE")
            || n.Contains("AUTOBRAKE") || n.Contains("TOGA") || n.Contains("FD_")).ToList();
        Log($"Input events: {names.Count}, watched {watched.Count}.");

        var last = await ReadInputs(watched);
        var answered = last.Where(kv => kv.Value is not null).ToList();
        Log($"{answered.Count} of {watched.Count} input events answer GetInputEvent. Initial values:");
        foreach (var chunk in answered.Chunk(4)) Log("  " + string.Join("   ", chunk.Select(kv => $"{kv.Key}={kv.Value}")));
        if (answered.Count == 0) { Log("GetInputEvent gives no value on this aircraft: nothing to watch."); return; }

        var end = DateTime.UtcNow.AddSeconds(150);
        var tick = 0;
        while (DateTime.UtcNow < end)
        {
            await Task.Delay(1500);
            var now = await ReadInputs(watched);
            var changes = now.Where(kv => kv.Value is not null && last.TryGetValue(kv.Key, out var before) && before != kv.Value)
                             .Select(kv => $"{kv.Key} {last[kv.Key] ?? "n/a"} -> {kv.Value}").ToList();
            foreach (var kv in now) if (kv.Value is not null) last[kv.Key] = kv.Value;
            if (changes.Count > 0)
            {
                var lever1 = await Read("GENERAL ENG THROTTLE LEVER POSITION:1", "percent");
                var n1 = await Read("TURB ENG N1:1", "percent");
                var ias = await Read("AIRSPEED INDICATED", "knots");
                var spd = await Read("AUTOPILOT AIRSPEED HOLD VAR", "knots");
                Log($"CHANGED: {string.Join("; ", changes)}   [lever 1 {F(lever1, "0.0")} %, N1 {F(n1, "0.0")} %, IAS {F(ias, "0")}, MCP speed {F(spd, "0")}]");
            }
            if (++tick % 20 == 0) Log($"  ... {(int)(end - DateTime.UtcNow).TotalSeconds} s left");
        }
        Log("End of the watch.");
    }
}
