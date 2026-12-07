using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// "compat jet" (21/11/2026, after the second 737 log): the 737 MAX moves its throttle levers on its own and ignores
/// THROTTLE2_SET, but none of the SimVars the K: events use (AUTOPILOT THROTTLE ARM, AUTOPILOT AIRSPEED HOLD) changes.
/// Which SimVar tells the state of the autothrottle? Does the lever follow the app once the A/T is off? Do the MCP buttons
/// FCC_VOR_LOC and FCC_APP engage NAV and APR on a real ILS? Project document esito-sonda-v2-737.md.
/// Fly the 737 north of KPWT, heading 200, about 8 nm out, 3000-4000 ft, level, 190-210 kt.
/// </summary>
public sealed partial class CompatibilityProbe
{
    private static readonly (string Name, string Unit)[] JetAutothrottleVars =
    [
        ("AUTOTHROTTLE ACTIVE", "bool"),
        ("AUTOPILOT MANAGED THROTTLE ACTIVE", "bool"),
        ("GENERAL ENG THROTTLE MANAGED MODE:1", "number"),
        ("GENERAL ENG THROTTLE MANAGED MODE:2", "number"),
        ("AUTOPILOT THROTTLE ARM", "bool"),
        ("AUTOPILOT AIRSPEED HOLD", "bool"),
        ("AUTOPILOT MAX SPEED HOLD", "bool"),
        ("AUTOPILOT THROTTLE MAX THRUST", "bool"),
        ("AUTOPILOT TAKEOFF POWER ACTIVE", "bool"),
        ("AUTOPILOT FLIGHT LEVEL CHANGE", "bool"),
        ("AUTOPILOT AIRSPEED HOLD VAR", "knots"),
        ("GENERAL ENG THROTTLE LEVER POSITION:1", "percent"),
        ("GENERAL ENG THROTTLE LEVER POSITION:2", "percent"),
        ("TURB ENG N1:1", "percent"),
        ("TURB ENG N1:2", "percent"),
    ];

    private async Task ProbeJet()
    {
        var onGround = await Read("SIM ON GROUND", "bool");
        if (onGround is null || onGround.Value != 0)
        {
            Log("SKIPPED (on the ground): this test needs the 737 in level flight.");
            return;
        }
        var title = await ReadString("TITLE") ?? "";
        if (!title.Contains("737", StringComparison.OrdinalIgnoreCase))
        {
            Log($"SKIPPED: '{title}' is not the 737 MAX 8.");
            return;
        }
        var ias = await Read("AIRSPEED INDICATED", "knots") ?? 0;
        var master0 = await Read("AUTOPILOT MASTER", "bool");
        var nav1Before = await Read("NAV ACTIVE FREQUENCY:1", "MHz");
        Log($"Aircraft '{title}', IAS {F(ias, "0")} kt. Do not touch any control for about 3 minutes.");

        // the input events of the aircraft (the 21/11 02:45 run skipped this: every FCC_* button was "not on this aircraft")
        _inputEventsDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_inputEvents) _inputEvents.Clear();
        _client.Call(h => SimConnectNative.SimConnect_EnumerateInputEvents(h, InputEventsRequest), "EnumerateInputEvents");
        await Task.WhenAny(_inputEventsDone.Task, Task.Delay(5000));
        await Task.Delay(1000);
        Log($"Input events: {_inputHashes.Count} (FCC_AUTOTHROTTLE {(HasInput("FCC_AUTOTHROTTLE") ? "yes" : "NO")}, FCC_VOR_LOC {(HasInput("FCC_VOR_LOC") ? "yes" : "NO")}, FCC_APP {(HasInput("FCC_APP") ? "yes" : "NO")})");

        // ---- 1. which SimVars exist (each unknown name costs 3 s)
        Log("--- candidate SimVars for the autothrottle state (n/a = the sim does not answer)");
        var vars = new List<(string Name, string Unit)>();
        foreach (var (name, unit) in JetAutothrottleVars)
        {
            var v = await Read(name, unit);
            Log($"  {name,-42} {F(v)} {unit}");
            if (v is not null) vars.Add((name, unit));
        }

        async Task<string> Snapshot()
        {
            var parts = new List<string>();
            foreach (var (name, unit) in vars)
            {
                var v = await Read(name, unit);
                var shortName = name.Replace("GENERAL ENG THROTTLE LEVER POSITION", "LEVER").Replace("GENERAL ENG THROTTLE MANAGED MODE", "MANAGED")
                    .Replace("AUTOPILOT ", "AP ").Replace("TURB ENG ", "");
                parts.Add($"{shortName}={F(v, "0.0")}");
            }
            return string.Join(" ", parts);
        }

        // does lever 2 move with THROTTLE2_SET? (02:45 run: the lever follows with a gain of about 0.885, it does not hold the command)
        double leverGain = 1;
        async Task<string> LeverTest()
        {
            var l0 = await Read("GENERAL ENG THROTTLE LEVER POSITION:2", "percent");
            if (l0 is null) return "lever test n/a";
            var target = Math.Clamp(l0.Value - 8, 5, 100);
            Send("THROTTLE2_SET", (uint)Math.Round(target / 100 * 16383));
            await Task.Delay(2500);
            var l1 = await Read("GENERAL ENG THROTTLE LEVER POSITION:2", "percent");
            var moved = l1 is not null && Math.Abs(l1.Value - l0.Value) > 2;
            if (moved) leverGain = Math.Clamp(l1!.Value / target, 0.3, 3);
            Send("THROTTLE2_SET", (uint)Math.Round(Math.Min(100, l0.Value / leverGain) / 100 * 16383));   // back where it was
            await Task.Delay(2500);
            var l2 = await Read("GENERAL ENG THROTTLE LEVER POSITION:2", "percent");
            return $"THROTTLE2_SET {F(l0, "0.0")} -> command {F(target, "0.0")}: lever {(moved ? "MOVES" : "does NOT move")} ({F(l1, "0.0")}, gain {F(l1 / target, "0.00")}), back: {F(l2, "0.0")}";
        }

        // ---- 2. hands off: does the A/T move the levers by itself?
        Log("--- hands off, 4 readings 2 s apart");
        for (var i = 0; i < 4; i++)
        {
            Log($"  {await Snapshot()}");
            await Task.Delay(2000);
        }
        Log($"  baseline: {await LeverTest()}");

        // ---- 3. the buttons, one press at a time, state and lever test after each
        Send("AP_SPD_VAR_SET", (uint)Math.Round(ias));   // SPD would hold the current speed: no thrust jump
        await Task.Delay(1000);
        Log("--- A/T and SPD buttons: after each press the state SimVars and the lever test");
        var presses = new (string Label, string? Input, string? Event)[]
        {
            ("K: AUTO_THROTTLE_ARM", null, "AUTO_THROTTLE_ARM"),
            ("FCC_AUTOTHROTTLE (1st)", "FCC_AUTOTHROTTLE", null),
            ("FCC_AUTOTHROTTLE (2nd)", "FCC_AUTOTHROTTLE", null),
            ("PROCEDURE_AUTOTHROTTLE_MASTER (1st)", "PROCEDURE_AUTOTHROTTLE_MASTER", null),
            ("PROCEDURE_AUTOTHROTTLE_MASTER (2nd)", "PROCEDURE_AUTOTHROTTLE_MASTER", null),
            ("FCC_SPEED (1st)", "FCC_SPEED", null),
            ("FCC_SPEED (2nd)", "FCC_SPEED", null),
        };
        foreach (var (label, input, evt) in presses)
        {
            if (input is not null && !HasInput(input)) { Log($"{label}: input event not on this aircraft"); continue; }
            if (input is not null) SetInput(input, 1); else Send(evt!);
            await Task.Delay(3000);
            Log($"{label,-40} {await Snapshot()}");
            Log($"{"",-40} {await LeverTest()}");
        }
        Log("The A/T may not be in its initial state now: look at the MCP and the FMA (A/T switch, SPD).");

        // ---- 4. NAV and APR with the MCP buttons on a real ILS (IPWT 111.1, runway 20)
        Log("--- NAV and APR with the MCP buttons (VOR SEA 116.8, then the IPWT ILS 111.1)");
        Send("AUTOPILOT_ON");
        await Task.Delay(1500);
        await TryAutopilotMode("NAV", 116_800_000, "AP_NAV1_HOLD_ON", "AP_NAV1_HOLD_OFF", "AUTOPILOT NAV1 LOCK", ["FCC_VOR_LOC"], buttonsAnyway: true, skipKEvent: true);
        await TryAutopilotMode("APPROACH", 111_100_000, "AP_APR_HOLD_ON", "AP_APR_HOLD_OFF", "AUTOPILOT APPROACH HOLD", ["FCC_APP"], buttonsAnyway: true, skipKEvent: true);

        // ---- restore
        Send("AP_SPD_VAR_SET", (uint)Math.Round(ias));
        if (nav1Before is not null) Send("NAV1_RADIO_SET_HZ", (uint)Math.Round(nav1Before.Value * 1_000_000));
        Send(master0 == 1 ? "AUTOPILOT_ON" : "AUTOPILOT_OFF");
        await Task.Delay(1500);
        Log($"restored: autopilot master {F(await Read("AUTOPILOT MASTER", "bool"))} (it was {F(master0)}), NAV1 {F(nav1Before)} MHz. Check the MCP by hand (A/T, SPD, NAV, APP).");
    }
}
