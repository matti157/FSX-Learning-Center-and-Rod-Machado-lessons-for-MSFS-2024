using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// "compat vor" (02/12/2026): in ATP 1 the MCP VOR/LOC of the 737 MAX captured the Seattle VOR (green on the FMA) and then
/// flew a steady track 20 degrees off the 161 course, away from it. The tester tries the button by hand in free flight.
/// The probe puts the 737 where ATP 1 needs it: 30 nm north of SEA (116.8) and 3 nm east of the 341 radial, 8,000 ft,
/// 250 kt, heading 190, NAV1 116.80 with course 161, autopilot on (HDG SEL, ALT HOLD, A/T SPD 250), and then only
/// watches for 4 minutes: the pilot presses VOR/LOC by hand. Every 3 s it logs heading, track, the needle, the radial,
/// the station's declination in MSFS (NAV MAGVAR) and the autopilot modes. Nothing is pressed after the setup.
/// </summary>
public sealed partial class CompatibilityProbe
{
    private const double SeaLat = 47.43537772446871, SeaLon = -122.30960860848427;

    private void SetPose(double lat, double lon, double altFeet, double headingTrue, double knotsTrue)
    {
        (string Name, string Unit, double Value)[] vars =
        [
            ("PLANE LATITUDE", "degrees", lat), ("PLANE LONGITUDE", "degrees", lon), ("PLANE ALTITUDE", "feet", altFeet),
            ("PLANE HEADING DEGREES TRUE", "degrees", headingTrue), ("PLANE PITCH DEGREES", "degrees", 0), ("PLANE BANK DEGREES", "degrees", 0),
            ("VELOCITY BODY X", "feet per second", 0), ("VELOCITY BODY Y", "feet per second", 0), ("VELOCITY BODY Z", "feet per second", knotsTrue * 1.68781),
        ];
        var definition = _nextDefinition++;
        foreach (var (name, unit, _) in vars)
            _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, definition, name, unit, SimConnectDataType.Float64, 0, SimConnectNative.Unused), $"Define {name}");
        var bytes = new byte[vars.Length * 8];
        for (var i = 0; i < vars.Length; i++) BitConverter.GetBytes(vars[i].Value).CopyTo(bytes, i * 8);
        _client.Call(h => SimConnectNative.SimConnect_SetDataOnSimObject(h, definition, SimConnectNative.UserAircraft, 0, 0, (uint)bytes.Length, bytes), "Set pose");
    }

    private async Task ProbeVorByHand()
    {
        var title = await ReadString("TITLE") ?? "";
        if (!title.Contains("737", StringComparison.OrdinalIgnoreCase)) { Log($"SKIPPED: '{title}' is not the 737 MAX 8."); return; }
        var onGround = await Read("SIM ON GROUND", "bool");
        if (onGround is null || onGround.Value != 0) { Log("SKIPPED (on the ground): start the free flight in the air (any place)."); return; }

        _inputEventsDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_inputEvents) _inputEvents.Clear();
        _client.Call(h => SimConnectNative.SimConnect_EnumerateInputEvents(h, InputEventsRequest), "EnumerateInputEvents");
        await Task.WhenAny(_inputEventsDone.Task, Task.Delay(5000));
        await Task.Delay(1000);
        Log($"Aircraft '{title}', input events {_inputHashes.Count} (FCC_VOR_LOC {(HasInput("FCC_VOR_LOC") ? "yes" : "NO")}).");

        // 30 nm north of SEA on the 341 radial (due north: SEA declination 19 E in FSX), 3 nm east of it
        var lat = SeaLat + 30.0 / 60;
        var lon = SeaLon + 3.0 / (60 * Math.Cos(lat * Math.PI / 180));
        Log($"--- setup: {lat:0.0000}, {lon:0.0000}, 8,000 ft, heading 190 magnetic, 250 kt, NAV1 116.80 course 161, AP HDG SEL + ALT HOLD, A/T SPD 250");
        var magvar = await Read("MAGVAR", "degrees") ?? 15;
        SetPose(lat, lon, 8000, (190 + magvar + 360) % 360, 283);   // 250 indicated at 8,000 ft is about 283 true
        await Task.Delay(1500);
        var localMagvar = await Read("MAGVAR", "degrees") ?? magvar;
        SetPose(lat, lon, 8000, (190 + localMagvar + 360) % 360, 283);
        Send("GEAR_UP"); Send("FLAPS_SET", 0); Send("SPOILERS_SET", 0); Send("SPOILERS_ARM_OFF");
        if (HasInput("HANDLING_SPEED_BRAKES")) SetInput("HANDLING_SPEED_BRAKES", 0);
        Send("NAV1_RADIO_SET_HZ", 116_800_000);
        Send("VOR1_SET", 161);
        Send("HEADING_BUG_SET", 190);
        Send("AP_ALT_VAR_SET_ENGLISH", 8000);
        if (HasInput("FCC_ALTITUDE_SEL")) SetInput("FCC_ALTITUDE_SEL", 8000);
        if (HasInput("FCC_SPEED_SEL")) SetInput("FCC_SPEED_SEL", 250); else Send("AP_SPD_VAR_SET", 250);
        await Task.Delay(1000);
        if ((await Read("AUTOPILOT MASTER", "bool") ?? 0) == 0) Send("AP_MASTER");
        await Task.Delay(1000);
        if ((await Read("AUTOPILOT HEADING LOCK", "bool") ?? 0) == 0) Send("AP_HDG_HOLD_ON");
        if ((await Read("AUTOPILOT ALTITUDE LOCK", "bool") ?? 0) == 0) Send("AP_ALT_HOLD_ON");
        if ((await Read("AUTOPILOT NAV1 LOCK", "bool") ?? 0) != 0 && HasInput("FCC_VOR_LOC")) SetInput("FCC_VOR_LOC", 1);   // start without NAV
        if (HasInput("FCC_AUTOTHROTTLE")) SetInput("FCC_AUTOTHROTTLE", 1);
        await Task.Delay(1500);
        if (HasInput("FCC_SPEED")) SetInput("FCC_SPEED", 1);
        await Task.Delay(1500);
        var gps = await Read("GPS DRIVES NAV1", "bool");
        var stationMagvar = await Read("NAV MAGVAR:1", "degrees");
        Log($"Setup done. GPS DRIVES NAV1 {F(gps, "0")}, SEA declination in MSFS (NAV MAGVAR:1) {F(stationMagvar, "0.0")}, magnetic variation here {F(localMagvar, "0.0")}.");
        Log(">>> NOW: press VOR/LOC by hand (check COURSE 161 on the left). Watch the FMA and the MCP light. The probe only watches for 4 minutes.");

        string? lastModes = null;
        var end = DateTime.UtcNow.AddMinutes(4);
        while (DateTime.UtcNow < end)
        {
            var hdg = await Read("PLANE HEADING DEGREES MAGNETIC", "degrees");
            var trk = await Read("GPS GROUND MAGNETIC TRACK", "degrees");
            var radial = await Read("NAV RADIAL:1", "degrees");
            var radErr = await Read("NAV RADIAL ERROR:1", "degrees");
            var cdi = await Read("NAV CDI:1", "number");
            var obs = await Read("NAV OBS:1", "degrees");
            var dme = await Read("NAV DME:1", "nautical miles");
            var tofrom = await Read("NAV TOFROM:1", "enum");
            var nav = await Read("AUTOPILOT NAV1 LOCK", "bool");
            var hdgLock = await Read("AUTOPILOT HEADING LOCK", "bool");
            var bug = await Read("AUTOPILOT HEADING LOCK DIR", "degrees");
            var navSel = await Read("AUTOPILOT NAV SELECTED", "number");
            var gpsNow = await Read("GPS DRIVES NAV1", "bool");
            var ias = await Read("AIRSPEED INDICATED", "knots");
            var alt = await Read("INDICATED ALTITUDE", "feet");
            var inputs = await ReadInputs(["FCC_VOR_LOC", "FCC_HDG_SEL"]);
            var modes = $"NAV1 LOCK {F(nav, "0")} HDG LOCK {F(hdgLock, "0")} NAV SELECTED {F(navSel, "0")} GPS {F(gpsNow, "0")}";
            if (modes != lastModes) { Log($"  MODES: {modes}   inputs {string.Join(" ", inputs.Select(kv => $"{kv.Key}={kv.Value ?? "n/a"}"))}"); lastModes = modes; }
            Log($"  hdg {F(hdg, "000")} trk {F(trk, "000")} bug {F(bug, "000")} | OBS {F(obs, "000")} radial {F(radial, "000.0")} radErr {F(radErr, "0.0")} " +
                $"cdi {F(cdi, "0")} {(tofrom == 1 ? "TO" : tofrom == 2 ? "FROM" : "--")} DME {F(dme, "0.0")} | IAS {F(ias, "0")} ALT {F(alt, "0")}");
            await Task.Delay(1500);
        }
        Log("End of the watch. The autopilot and the A/T stay as they are.");
    }
}
