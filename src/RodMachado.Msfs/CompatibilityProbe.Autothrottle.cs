using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// "compat at" (01/12/2026): can the app engage the autothrottle of the 737 MAX 8 the way a pilot does it? In the lessons the
/// A/T never engaged (ATP 2 28/11, ATP 3 01/12: "A/T 0"). the author's sequence, one step every ~8 s, with a snapshot after
/// each step and a 30 s watch of the levers at the end:
/// 1. MCP speed set with the speed knob (input event FCC_SPEED_SEL = target; K:AP_SPD_VAR_SET if the knob does not follow),
/// 2. autopilot on (CMD; heading bug and MCP altitude first set to the current heading and altitude),
/// 3. SPD pressed (FCC_SPEED),
/// 4. A/T arm switch on (FCC_AUTOTHROTTLE = 1),
/// 5. SPD pressed again (the A/T may need SPD after the arm switch, as in the real 737).
/// Nothing is switched off at the end: the pilot takes over. 737 MAX 8 in level flight, no lesson running.
/// </summary>
public sealed partial class CompatibilityProbe
{
    private static readonly string[] AtInputs =
        ["FCC_AUTOTHROTTLE", "PROCEDURE_AUTOTHROTTLE_MASTER", "FCC_SPEED_SEL", "FCC_SPEED", "PROCEDURE_AUTOPILOT_MASTER", "FCC_N1"];

    private async Task ProbeAutothrottleSequence()
    {
        var onGround = await Read("SIM ON GROUND", "bool");
        if (onGround is null || onGround.Value != 0) { Log("SKIPPED (on the ground): this test needs the 737 in level flight."); return; }
        var title = await ReadString("TITLE") ?? "";
        if (!title.Contains("737", StringComparison.OrdinalIgnoreCase)) { Log($"SKIPPED: '{title}' is not the 737 MAX 8."); return; }

        // the input events of the loaded aircraft
        _inputEventsDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_inputEvents) _inputEvents.Clear();
        _client.Call(h => SimConnectNative.SimConnect_EnumerateInputEvents(h, InputEventsRequest), "EnumerateInputEvents");
        await Task.WhenAny(_inputEventsDone.Task, Task.Delay(5000));
        await Task.Delay(1000);
        List<string> names;
        lock (_inputEvents) names = _inputEvents.Distinct().OrderBy(n => n).ToList();
        Log($"Aircraft '{title}'. Input events: {names.Count}. " + string.Join(", ", AtInputs.Select(n => $"{n} {(HasInput(n) ? "yes" : "NO")}")));
        var apCandidates = names.Where(n => n.Contains("CMD") || n.Contains("AUTOPILOT") || n.Contains("A_P") || n.Contains("DISENGAGE")).ToList();
        Log("Autopilot input events: " + (apCandidates.Count == 0 ? "none" : string.Join(", ", apCandidates)));

        var watched = AtInputs.Where(HasInput).Concat(apCandidates).Distinct().ToList();
        async Task Snapshot(string label)
        {
            var inputs = await ReadInputs(watched);
            var ias = await Read("AIRSPEED INDICATED", "knots");
            var mcp = await Read("AUTOPILOT AIRSPEED HOLD VAR", "knots");
            var master = await Read("AUTOPILOT MASTER", "bool");
            var arm = await Read("AUTOPILOT THROTTLE ARM", "bool");
            var hold = await Read("AUTOPILOT AIRSPEED HOLD", "bool");
            var lever1 = await Read("GENERAL ENG THROTTLE LEVER POSITION:1", "percent");
            var lever2 = await Read("GENERAL ENG THROTTLE LEVER POSITION:2", "percent");
            var n1 = await Read("TURB ENG N1:1", "percent");
            Log($"  [{label}] IAS {F(ias, "0")} MCP {F(mcp, "0")} AP {F(master, "0")} (SimVar A/T arm {F(arm, "0")}, spd hold {F(hold, "0")}) " +
                $"levers {F(lever1, "0.0")}/{F(lever2, "0.0")} % N1 {F(n1, "0.0")} %");
            Log("      inputs: " + string.Join("  ", inputs.Select(kv => $"{kv.Key}={kv.Value ?? "n/a"}")));
        }

        var iasNow = await Read("AIRSPEED INDICATED", "knots") ?? 250;
        var target = Math.Clamp(Math.Round(iasNow / 10) * 10 + 20, 160, 320);
        Log($"Target speed {target:0} kt (20 kt above the current {iasNow:0}: the A/T has to push the levers forward). " +
            "Hands off the throttle and the yoke for about 2 minutes; watch the MCP and the FMA.");
        await Snapshot("before");

        // 1. MCP speed with the knob
        Log($"--- 1. MCP speed {target:0} kt with the speed knob (FCC_SPEED_SEL)");
        if (SetInput("FCC_SPEED_SEL", target))
        {
            await Task.Delay(1500);
            var mcp = await Read("AUTOPILOT AIRSPEED HOLD VAR", "knots");
            Log($"  MCP speed after the knob: {F(mcp, "0")}");
            if (mcp is null || Math.Abs(mcp.Value - target) > 1)
            {
                Log("  the knob did not give the target: K:AP_SPD_VAR_SET");
                Send("AP_SPD_VAR_SET", (uint)target);
            }
        }
        else { Log("  FCC_SPEED_SEL not on this aircraft: K:AP_SPD_VAR_SET"); Send("AP_SPD_VAR_SET", (uint)target); }
        await Task.Delay(6000);
        await Snapshot("after 1");

        // 2. autopilot on, holding the current heading and altitude
        Log("--- 2. autopilot on (heading bug and MCP altitude on the current values first)");
        var heading = await Read("PLANE HEADING DEGREES MAGNETIC", "degrees") ?? 0;
        var altitude = await Read("INDICATED ALTITUDE", "feet") ?? 0;
        Send("HEADING_BUG_SET", (uint)Math.Round((heading % 360 + 360) % 360));
        Send("AP_ALT_VAR_SET_ENGLISH", (uint)(Math.Round(altitude / 100) * 100));
        await Task.Delay(1000);
        if ((await Read("AUTOPILOT MASTER", "bool") ?? 0) != 0) Log("  the autopilot is already on");
        else
        {
            var cmd = new[] { "FCC_CMD_A", "FCC_AP_CMD_A", "FCC_CMD_A_ENGAGE" }.FirstOrDefault(HasInput);
            if (cmd is not null) { Log($"  input event {cmd} = 1"); SetInput(cmd, 1); }
            else { Log("  no CMD A input event: K:AP_MASTER"); Send("AP_MASTER"); }
            await Task.Delay(2000);
            if ((await Read("AUTOPILOT MASTER", "bool") ?? 0) == 0 && cmd is not null) { Log("  still off: K:AP_MASTER"); Send("AP_MASTER"); }
        }
        await Task.Delay(5000);
        await Snapshot("after 2");

        // 3. SPD
        Log("--- 3. SPD pressed (FCC_SPEED = 1)");
        if (!SetInput("FCC_SPEED", 1)) Log("  FCC_SPEED not on this aircraft");
        await Task.Delay(8000);
        await Snapshot("after 3");

        // 4. A/T arm switch
        Log("--- 4. A/T arm switch on (FCC_AUTOTHROTTLE = 1)");
        if (!SetInput("FCC_AUTOTHROTTLE", 1)) Log("  FCC_AUTOTHROTTLE not on this aircraft");
        for (var i = 0; i < 5; i++) { await Task.Delay(3000); await Snapshot($"after 4, {3 * (i + 1)} s"); }

        // 5. SPD again, now that the A/T is armed
        Log("--- 5. SPD pressed again (FCC_SPEED = 1), with the arm switch on");
        if (!SetInput("FCC_SPEED", 1)) Log("  FCC_SPEED not on this aircraft");
        for (var i = 0; i < 10; i++) { await Task.Delay(3000); await Snapshot($"after 5, {3 * (i + 1)} s"); }

        Log("End. Nothing is switched off: take the controls back (A/T arm switch, CMD) as you like.");
        Log("Please write down what the MCP lights and the FMA (the green text above the attitude indicator) showed after steps 3, 4 and 5.");
    }
}
