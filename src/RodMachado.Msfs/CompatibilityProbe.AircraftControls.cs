using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// "compat aircraft", second part (21/11/2026, after the first run with the Baron G58 and the 737 MAX 8): the questions the
/// first log left open. Everything is restored right after each test. Project document esito-sonda-aircraft-g58-737.md.
/// <list type="bullet">
/// <item>NAV and APR did not engage on either aircraft with the K: events: CDI on VLOC first (the G1000 follows the GPS), then
///   the aircraft's own buttons (G58: GFC 700 "AS1000_AUTOPILOT_*"; 737: "FCC_*").</item>
/// <item>737: AUTO_THROTTLE_ARM and AP_AIRSPEED_ON had no effect: the A/T and SPD buttons of the MCP.</item>
/// <item>737: THROTTLE2_SET put the lever at 66 % instead of 78 %: how do the lever events map?</item>
/// <item>G58: do the cowl flaps exist and move? (the input events ENGINE_COWLFLAPS_LEFT/RIGHT are there)</item>
/// <item>737: values of AUTO BRAKE SWITCH CB; FLAPS_SET against the handle index.</item>
/// </list>
/// </summary>
public sealed partial class CompatibilityProbe
{
    private bool HasInput(string name)
    {
        lock (_inputEvents) return _inputHashes.ContainsKey(name);
    }

    /// <summary>Presses/sets an input event of the aircraft (a double, as the lessons do for the KAP140).</summary>
    private bool SetInput(string name, double value)
    {
        ulong hash;
        lock (_inputEvents)
            if (!_inputHashes.TryGetValue(name, out hash)) return false;
        var bytes = BitConverter.GetBytes(value);
        _client.Call(h => SimConnectNative.SimConnect_SetInputEvent(h, hash, (uint)bytes.Length, bytes), $"SetInputEvent({name})");
        return true;
    }

    private async Task ProbeAircraftControls()
    {
        var onGround = await Read("SIM ON GROUND", "bool");
        if (onGround is null || onGround.Value != 0)
        {
            Log("SKIPPED (on the ground): these tests need the aircraft in level flight.");
            return;
        }
        var title = await ReadString("TITLE") ?? "";
        var jet = title.Contains("737", StringComparison.OrdinalIgnoreCase);
        var ias = await Read("AIRSPEED INDICATED", "knots") ?? 0;
        var engines = (int)(await Read("NUMBER OF ENGINES", "number") ?? 1);
        Log($"Aircraft '{title}' ({(jet ? "jet" : "piston")}), {engines} engines, IAS {F(ias, "0")} kt. Do not touch the controls for about 2 minutes.");

        var master0 = await Read("AUTOPILOT MASTER", "bool");
        var nav1Before = await Read("NAV ACTIVE FREQUENCY:1", "MHz");
        var gps0 = await Read("GPS DRIVES NAV1", "bool");

        // ---- 1. throttle lever 2: how the events map to the lever (737: THROTTLE2_SET 78 -> 66 % in the first run)
        Log("--- throttle lever 2: THROTTLE2_SET and THROTTLE2_AXIS_SET_EX1 against the lever position and N1/RPM");
        var thr0 = await Read("GENERAL ENG THROTTLE LEVER POSITION:2", "percent");
        if (thr0 is not null)
        {
            foreach (var target in new[] { thr0.Value - 15, thr0.Value - 5, Math.Min(100, thr0.Value + 5) }.Select(t => Math.Clamp(t, 5, 100)))
            {
                Send("THROTTLE2_SET", (uint)Math.Round(target / 100 * 16383));
                await Task.Delay(2500);
                var lever = await Read("GENERAL ENG THROTTLE LEVER POSITION:2", "percent");
                var n1 = await Read("TURB ENG N1:2", "percent");
                var rpm = await Read("GENERAL ENG RPM:2", "rpm");
                Log($"THROTTLE2_SET value {Math.Round(target / 100 * 16383):0} (target {target:0.#} %) -> lever {F(lever, "0.0")} %, N1 {F(n1, "0.0")}, RPM {F(rpm, "0")}");
            }
            // THROTTLE2_AXIS_SET_EX1: -16383..16383 (the negative half is the reverse range of the jets: never in flight)
            foreach (var axis in new[] { 8000, 12000, 16000 })
            {
                Send("THROTTLE2_AXIS_SET_EX1", unchecked((uint)axis));
                await Task.Delay(2500);
                var lever = await Read("GENERAL ENG THROTTLE LEVER POSITION:2", "percent");
                var n1 = await Read("TURB ENG N1:2", "percent");
                Log($"THROTTLE2_AXIS_SET_EX1 {axis} -> lever {F(lever, "0.0")} %, N1 {F(n1, "0.0")}");
            }
            Send("THROTTLE2_SET", (uint)Math.Round(thr0.Value / 100 * 16383));
            await Task.Delay(2500);
            Log($"throttle 2 back to {F(thr0, "0.0")} %: lever now {F(await Read("GENERAL ENG THROTTLE LEVER POSITION:2", "percent"), "0.0")} %");
        }

        // ---- 2. cowl flaps (G58)
        if (!jet)
        {
            Log("--- cowl flaps (RECIP ENG COWL FLAP POSITION:1 against COWLFLAP1_SET and the input events)");
            var cf0 = await Read("RECIP ENG COWL FLAP POSITION:1", "percent");
            Send("COWLFLAP1_SET", 16383);
            await Task.Delay(4000);
            var cfOpen = await Read("RECIP ENG COWL FLAP POSITION:1", "percent");
            Send("COWLFLAP1_SET", 0);
            await Task.Delay(4000);
            var cfClosed = await Read("RECIP ENG COWL FLAP POSITION:1", "percent");
            Log($"{(cfOpen is > 50 ? "ok     " : "NO EFFECT")} COWLFLAP1_SET 16383 -> {F(cf0)} -> {F(cfOpen)} -> {F(cfClosed)} % (0 sent)");
            foreach (var name in new[] { "ENGINE_COWLFLAPS_LEFT", "ENGINE_COWLFLAPS_RIGHT" })
            {
                if (!HasInput(name)) { Log($"input event {name}: not on this aircraft"); continue; }
                var left = name.EndsWith("LEFT", StringComparison.Ordinal);
                var var1 = $"RECIP ENG COWL FLAP POSITION:{(left ? 1 : 2)}";
                var before = await Read(var1, "percent");
                foreach (var value in new[] { 1.0, 0.0 })
                {
                    SetInput(name, value);
                    await Task.Delay(4000);
                    Log($"input {name} = {value:0}: {var1} {F(before)} -> {F(await Read(var1, "percent"))} %");
                    before = await Read(var1, "percent");
                }
            }
            if (cf0 is not null) Send("COWLFLAP1_SET", (uint)Math.Round(cf0.Value / 100 * 16383));
            await Task.Delay(1000);
        }

        // ---- 3. autobrake (737)
        if (jet)
        {
            Log("--- autobrake: values of AUTO BRAKE SWITCH CB against SET_AUTOBRAKE_CONTROL and the pedestal switch");
            var ab0 = await Read("AUTO BRAKE SWITCH CB", "number");
            var restore = -1;
            for (var p = 0; p <= 5; p++)
            {
                Send("SET_AUTOBRAKE_CONTROL", (uint)p);
                await Task.Delay(1500);
                var v = await Read("AUTO BRAKE SWITCH CB", "number");
                Log($"SET_AUTOBRAKE_CONTROL {p} -> AUTO BRAKE SWITCH CB = {F(v)}");
                if (restore < 0 && v == ab0) restore = p;
            }
            if (HasInput("FWD_PDSTL_AUTOBRAKE"))
                for (var v = 0; v <= 5; v++)
                {
                    SetInput("FWD_PDSTL_AUTOBRAKE", v);
                    await Task.Delay(1500);
                    Log($"input FWD_PDSTL_AUTOBRAKE = {v} -> AUTO BRAKE SWITCH CB = {F(await Read("AUTO BRAKE SWITCH CB", "number"))}");
                }
            else Log("input event FWD_PDSTL_AUTOBRAKE: not on this aircraft");
            if (restore >= 0) Send("SET_AUTOBRAKE_CONTROL", (uint)restore);
            await Task.Delay(1500);
            Log($"autobrake back: AUTO BRAKE SWITCH CB = {F(await Read("AUTO BRAKE SWITCH CB", "number"))} (it was {F(ab0)})");
        }

        // ---- 4. flaps: FLAPS_SET against the handle index (the Restart puts the flaps back with it)
        Log("--- flaps: FLAPS_SET (0..16383 over the handle positions) against FLAPS HANDLE INDEX");
        var notches = (int)(await Read("FLAPS NUM HANDLE POSITIONS", "number") ?? 0) + 1;
        var idx0 = (int)(await Read("FLAPS HANDLE INDEX", "number") ?? 0);
        if (notches < 2) Log("no flap handle positions: skipped");
        else if (ias > (jet ? 220 : 130) && idx0 == 0) Log($"IAS {F(ias, "0")} kt is too high to extend the flaps safely: skipped");
        else
        {
            var targets = idx0 > 0 ? new[] { 0 } : jet ? new[] { 1, 3 } : new[] { 1 };
            foreach (var idx in targets.Where(i => i < notches))
            {
                Send("FLAPS_SET", (uint)Math.Round(idx * 16383.0 / (notches - 1)));
                await Task.Delay(3000);
                var read = await Read("FLAPS HANDLE INDEX", "number");
                Log($"{(read == idx ? "ok     " : "WRONG  ")} FLAPS_SET {Math.Round(idx * 16383.0 / (notches - 1)):0} (index {idx} of {notches}) -> FLAPS HANDLE INDEX = {F(read)}");
            }
            Send("FLAPS_SET", (uint)Math.Round(idx0 * 16383.0 / (notches - 1)));
            await Task.Delay(3000);
            Log($"flaps back: FLAPS HANDLE INDEX = {F(await Read("FLAPS HANDLE INDEX", "number"))} (it was {idx0})");
        }

        // ---- 5. NAV and APR with the CDI on VLOC, then with the aircraft's own buttons
        Log("--- NAV and APR: CDI on VLOC, K: events, then the aircraft's own input events");
        var gpsNow = gps0;
        if (gps0 == 1)
        {
            Send("TOGGLE_GPS_DRIVES_NAV1");
            await Task.Delay(1500);
            gpsNow = await Read("GPS DRIVES NAV1", "bool");
            Log($"{(gpsNow == 0 ? "ok     " : "NO EFFECT")} TOGGLE_GPS_DRIVES_NAV1: GPS DRIVES NAV1 {F(gps0)} -> {F(gpsNow)} (restored at the end)");
        }
        else Log($"GPS DRIVES NAV1 = {F(gps0)}: the CDI is already on VLOC");
        Send("AUTOPILOT_ON");
        await Task.Delay(1500);

        var navButtons = new[] { "AS1000_AUTOPILOT_NAVIGATION_PFD", "AS1000_AUTOPILOT_NAVIGATION_MFD", "FCC_VOR_LOC" };
        var aprButtons = new[] { "AS1000_AUTOPILOT_APPROACH_PFD", "AS1000_AUTOPILOT_APPROACH_MFD", "FCC_APP" };
        await TryAutopilotMode("NAV", 116_800_000, "AP_NAV1_HOLD_ON", "AP_NAV1_HOLD_OFF", "AUTOPILOT NAV1 LOCK", navButtons);
        await TryAutopilotMode("APPROACH", 111_100_000, "AP_APR_HOLD_ON", "AP_APR_HOLD_OFF", "AUTOPILOT APPROACH HOLD", aprButtons);

        // ---- 6. 737: autothrottle and speed hold buttons of the MCP
        if (jet)
        {
            Log("--- autothrottle and SPD: the MCP buttons (THROTTLE ARM / AIRSPEED HOLD against the input events)");
            Send("AP_SPD_VAR_SET", (uint)Math.Round(ias));   // so that SPD holds the current speed: no thrust change when it engages
            await Task.Delay(1000);
            foreach (var name in new[] { "FCC_AUTOTHROTTLE", "PROCEDURE_AUTOTHROTTLE_MASTER", "FCC_SPEED", "FCC_SPEED_SEL" })
            {
                if (!HasInput(name)) { Log($"input event {name}: not on this aircraft"); continue; }
                var arm0 = await Read("AUTOPILOT THROTTLE ARM", "bool");
                var hold0 = await Read("AUTOPILOT AIRSPEED HOLD", "bool");
                SetInput(name, 1);
                await Task.Delay(3000);
                var arm1 = await Read("AUTOPILOT THROTTLE ARM", "bool");
                var hold1 = await Read("AUTOPILOT AIRSPEED HOLD", "bool");
                var thr = await Read("GENERAL ENG THROTTLE LEVER POSITION:1", "percent");
                Log($"{(arm1 != arm0 || hold1 != hold0 ? "ok     " : "NO EFFECT")} input {name} = 1: THROTTLE ARM {F(arm0)} -> {F(arm1)}, AIRSPEED HOLD {F(hold0)} -> {F(hold1)}, throttle 1 {F(thr, "0.0")} %");
                if (arm1 != arm0 || hold1 != hold0)
                {
                    SetInput(name, 1);   // the same button again: toggles it back
                    await Task.Delay(3000);
                    var arm2 = await Read("AUTOPILOT THROTTLE ARM", "bool");
                    var hold2 = await Read("AUTOPILOT AIRSPEED HOLD", "bool");
                    Log($"  pressed again: THROTTLE ARM {F(arm2)}, AIRSPEED HOLD {F(hold2)}{(arm2 != arm0 || hold2 != hold0 ? "   <-- NOT RESTORED: check the MCP by hand" : "")}");
                }
            }
        }

        // ---- restore
        if (nav1Before is not null) Send("NAV1_RADIO_SET_HZ", (uint)Math.Round(nav1Before.Value * 1_000_000));
        if (gps0 == 1 && gpsNow == 0) Send("TOGGLE_GPS_DRIVES_NAV1");
        Send(master0 == 1 ? "AUTOPILOT_ON" : "AUTOPILOT_OFF");
        await Task.Delay(1500);
        Log($"restored: CDI GPS DRIVES NAV1 = {F(await Read("GPS DRIVES NAV1", "bool"))} (it was {F(gps0)}), autopilot master {F(await Read("AUTOPILOT MASTER", "bool"))} (it was {F(master0)}), NAV1 {F(nav1Before)} MHz");
    }

    /// <summary>One autopilot mode: the K: event first, then each input event of the aircraft that exists, until one engages it.</summary>
    private async Task TryAutopilotMode(string mode, uint frequencyHz, string on, string off, string stateVar, string[] buttons, bool buttonsAnyway = false, bool skipKEvent = false)
    {
        Send("NAV1_RADIO_SET_HZ", frequencyHz);
        await Task.Delay(2500);
        var signal = $"NAV1 signal {F(await Read("NAV HAS NAV:1", "bool"))}, localizer {F(await Read("NAV HAS LOCALIZER:1", "bool"))}, glide slope {F(await Read("NAV HAS GLIDE SLOPE:1", "bool"))}, CDI GPS {F(await Read("GPS DRIVES NAV1", "bool"))}";
        if (skipKEvent)
        {
            // 737 (compat 21/11): the K: events leave the MCP button lit and the aircraft does not turn it off again: buttons only
            var s0 = await Read(stateVar, "bool");
            Log($"        {mode,-9} initial {stateVar} = {F(s0)}   ({signal})");
            if (s0 == 1) { Log($"        {stateVar} is already on: turn the button off by hand and run the probe again"); return; }
        }
        else Send(on);
        if (!skipKEvent) await Task.Delay(3000);
        var state = skipKEvent ? 0 : await Read(stateVar, "bool");
        var gs = mode == "APPROACH" ? $", GLIDESLOPE HOLD = {F(await Read("AUTOPILOT GLIDESLOPE HOLD", "bool"))}" : "";
        if (!skipKEvent)
        {
            Log($"{(state == 1 ? "ok     " : "NOT ON ")} {mode,-9} K:{on} -> {stateVar} = {F(state)}{gs}   ({signal})");
            Send(off);
            await Task.Delay(1500);
        }
        if (state == 1 && !buttonsAnyway) return;

        foreach (var name in buttons)
        {
            if (!HasInput(name)) { Log($"        input event {name}: not on this aircraft"); continue; }
            SetInput(name, 1);
            await Task.Delay(3000);
            var s = await Read(stateVar, "bool");
            var gsButton = mode == "APPROACH" ? $", GLIDESLOPE HOLD = {F(await Read("AUTOPILOT GLIDESLOPE HOLD", "bool"))}, NAV1 LOCK = {F(await Read("AUTOPILOT NAV1 LOCK", "bool"))}" : "";
            Log($"{(s == 1 ? "ok     " : "NOT ON ")} {mode,-9} input {name} = 1 -> {stateVar} = {F(s)}{gsButton}");
            if (s == 1)
            {
                if (!skipKEvent) { Send(off); await Task.Delay(1500); }
                if (await Read(stateVar, "bool") == 1)
                {
                    SetInput(name, 1);   // a toggle button: press it again
                    await Task.Delay(2000);
                }
                Log($"        switched off: {stateVar} = {F(await Read(stateVar, "bool"))}");
                return;
            }
            // not engaged: if it armed something, take it away again
            if (!skipKEvent) { Send(off); await Task.Delay(1000); }
        }
    }
}
