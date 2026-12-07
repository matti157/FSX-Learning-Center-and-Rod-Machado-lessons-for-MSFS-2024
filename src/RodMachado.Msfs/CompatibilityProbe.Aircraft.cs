using System.Runtime.InteropServices;
using System.Text;
using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// "compat aircraft": what the Commercial (Baron G58) and ATP (737 MAX 8) lessons need from the loaded aircraft
/// (project document analisi-commercial-atp-solo.md, section 7). Run it in flight with the aircraft loaded.
/// Changes are restored right after each test; the engine-failure test runs only if the user says yes.
/// </summary>
public sealed partial class CompatibilityProbe
{
    private static readonly (string Name, string Unit, string UsedFor)[] LessonAircraftVars =
    [
        ("NUMBER OF ENGINES", "number", "acMe.NumEngines (scripts set nEngineCount = 2)"),
        ("GENERAL ENG RPM:1", "rpm", "eMotors[0].RPM"), ("GENERAL ENG RPM:2", "rpm", "eMotors[1].RPM"),
        ("RECIP ENG MANIFOLD PRESSURE:1", "inHg", "Baron: MP 25/15 in the scripts"), ("RECIP ENG MANIFOLD PRESSURE:2", "inHg", "Baron"),
        ("TURB ENG N1:1", "percent", "737: N1 tolerances"), ("TURB ENG N1:2", "percent", "737 checkride: eMotors[1].N1"),
        ("GENERAL ENG THROTTLE LEVER POSITION:1", "percent", "ecEngines[0].Throttle"), ("GENERAL ENG THROTTLE LEVER POSITION:2", "percent", "ecEngines[1].Throttle"),
        ("GENERAL ENG MIXTURE LEVER POSITION:1", "percent", "ecEngines[0].Mixture"), ("GENERAL ENG MIXTURE LEVER POSITION:2", "percent", "ecEngines[1].Mixture"),
        ("GENERAL ENG PROPELLER LEVER POSITION:1", "percent", "ecEngines[0].Prop"), ("GENERAL ENG PROPELLER LEVER POSITION:2", "percent", "ecEngines[1].Prop"),
        ("RECIP ENG COWL FLAP POSITION:1", "percent", "Commercial 1 / checkride: cowl flaps (does the G58 have them?)"),
        ("RECIP ENG COWL FLAP POSITION:2", "percent", "cowl flaps engine 2"),
        ("ENG FAILED:1", "bool", "engine failure (Commercial 3, solo Engine Failure)"), ("ENG FAILED:2", "bool", "engine failure"),
        ("GENERAL ENG COMBUSTION:1", "bool", "engine running"), ("GENERAL ENG COMBUSTION:2", "bool", "engine running"),
        ("FLAPS HANDLE INDEX", "number", "cpOffice.FlapsHandlePos (737: 3 = flaps 5, 7 = flaps 30)"),
        ("FLAPS NUM HANDLE POSITIONS", "number", "AircraftProfile.FlapNotches - 1"),
        ("GEAR HANDLE POSITION", "bool", "cpOffice.LandingGearHandlePos"),
        ("AUTO BRAKE SWITCH CB", "number", "AP.AutoBrake (FSX: 0 RTO, 1 OFF, 2..5 = 1, 2, 3, MAX)"),
        ("SPOILERS ARMED", "bool", "737: 'arm the spoilers' (only spoken)"),
        ("TURB ENG REVERSE NOZZLE PERCENT:1", "percent", "737: thrust reversers (F2, only spoken)"),
        ("AUTOPILOT FLIGHT DIRECTOR ACTIVE", "bool", "AP.FlightDirectorOn"),
        ("AUTOPILOT THROTTLE ARM", "bool", "AP.ArmAutoThrottle"),
        ("AUTOPILOT AIRSPEED HOLD", "bool", "AP.AirspeedHold"),
        ("AUTOPILOT AIRSPEED HOLD VAR", "knots", "AP.Airspeed"),
        ("NAV STANDBY FREQUENCY:1", "MHz", "VHFNAV1.StandbyFrequency"),
        ("ELEVATOR TRIM PCT", "percent over 100", "trim (start templates)"),
        ("GPS DRIVES NAV1", "bool", "G1000: CDI on VLOC for NAV/APR"),
    ];

    private static readonly string[] LessonAircraftEvents =
    [
        "THROTTLE2_SET", "MIXTURE2_SET", "PROP_PITCH2_SET", "COWLFLAP1_SET", "COWLFLAP2_SET", "FLAPS_SET", "NAV1_STBY_SET_HZ",
        "TOGGLE_FLIGHT_DIRECTOR", "AUTO_THROTTLE_ARM", "AP_SPD_VAR_SET", "AP_AIRSPEED_ON", "AP_AIRSPEED_OFF",
        "AP_NAV1_HOLD_ON", "AP_APR_HOLD_ON", "SET_AUTOBRAKE_CONTROL", "TOGGLE_ENGINE1_FAILURE", "TOGGLE_ENGINE2_FAILURE",
        "TOGGLE_GPS_DRIVES_NAV1",
    ];

    /// <summary>Input-event names worth knowing for the lessons (KAP140 lesson: NAV/APR worked only with input events).</summary>
    private static readonly string[] InputKeywords =
        ["AP", "AUTOPILOT", "FD", "FLIGHT_DIRECTOR", "ATHR", "AUTOTHROTTLE", "A_T", "SPD", "SPEED", "HDG", "ALT", "NAV", "APR", "LOC", "VS",
         "AUTOBRAKE", "AUTO_BRAKE", "SPOILER", "CDI", "COWL", "FLAPS", "GEAR", "MIXTURE", "PROP", "FMC", "MCP", "FGCP", "GFC"];

    private const uint InputEventsRequest = 49_900;
    private readonly List<string> _inputEvents = [];
    private readonly Dictionary<string, ulong> _inputHashes = new(StringComparer.Ordinal);
    private TaskCompletionSource<bool>? _inputEventsDone;

    private void OnInputEvents(nint data)
    {
        var count = Marshal.ReadInt32(data, 16);
        lock (_inputEvents)
            for (var i = 0; i < count; i++)
            {
                var bytes = new byte[64];
                Marshal.Copy(data + 28 + i * 76, bytes, 0, 64);
                var end = Array.IndexOf(bytes, (byte)0);
                var name = Encoding.ASCII.GetString(bytes, 0, end < 0 ? 64 : end);
                _inputEvents.Add(name);
                _inputHashes[name] = (ulong)Marshal.ReadInt64(data + 28 + i * 76 + 64);
            }
        _inputEventsDone?.TrySetResult(true);
    }

    private async Task ProbeLessonAircraft()
    {
        var title = await ReadString("TITLE") ?? "";
        Log($"Loaded aircraft: '{title}' (expected: Baron G58 for Commercial, 737 MAX 8 for ATP)");
        var onGround = await Read("SIM ON GROUND", "bool");

        foreach (var (name, unit, usedFor) in LessonAircraftVars)
        {
            var v = await Read(name, unit);
            Log($"{(v is null ? "MISSING" : "ok     ")} {name,-40} {F(v),12} {unit,-17} <- {usedFor}");
        }

        foreach (var name in LessonAircraftEvents)
        {
            var before = _exceptions.Count;
            var id = _nextEvent++;
            _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, id, name), $"Map {name}");
            await Task.Delay(250);
            Log($"{(_exceptions.Count == before ? "ok     " : "MISSING")} event {name} (mapped only)");
        }

        // input events of the aircraft (names only)
        _inputEventsDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_inputEvents) _inputEvents.Clear();
        _client.Call(h => SimConnectNative.SimConnect_EnumerateInputEvents(h, InputEventsRequest), "EnumerateInputEvents");
        await Task.WhenAny(_inputEventsDone.Task, Task.Delay(5000));
        await Task.Delay(1000);   // the list may come in several messages
        List<string> names;
        lock (_inputEvents) names = _inputEvents.Distinct().OrderBy(n => n).ToList();
        var useful = names.Where(n => InputKeywords.Any(k => n.Contains(k, StringComparison.OrdinalIgnoreCase))).ToList();
        Log($"Input events: {names.Count}, of which {useful.Count} about autopilot/levers/flaps/brakes:");
        foreach (var chunk in useful.Chunk(6)) Log("  " + string.Join("  ", chunk));

        if (onGround is null || onGround.Value != 0)
        {
            Log("SKIPPED (on the ground): flight director, autothrottle, speed, standby and lever tests need the aircraft in flight.");
            return;
        }

        // flight director and autothrottle (toggles: each test toggles twice)
        foreach (var (simEvent, simVar) in new[] { ("TOGGLE_FLIGHT_DIRECTOR", "AUTOPILOT FLIGHT DIRECTOR ACTIVE"), ("AUTO_THROTTLE_ARM", "AUTOPILOT THROTTLE ARM") })
        {
            var a = await Read(simVar, "bool");
            Send(simEvent);
            await Task.Delay(1500);
            var b = await Read(simVar, "bool");
            Send(simEvent);
            await Task.Delay(1500);
            var c = await Read(simVar, "bool");
            Log($"{(a != b && a == c ? "ok     " : "NO EFFECT")} {simEvent}: {simVar} {F(a)} -> {F(b)} -> {F(c)} (restored)");
        }

        // speed target
        var spd = await Read("AUTOPILOT AIRSPEED HOLD VAR", "knots");
        Send("AP_SPD_VAR_SET", 250);
        await Task.Delay(1500);
        var spd2 = await Read("AUTOPILOT AIRSPEED HOLD VAR", "knots");
        if (spd is not null) Send("AP_SPD_VAR_SET", (uint)Math.Round(spd.Value));
        Log($"{(spd2 is > 249 and < 251 ? "ok     " : "NO EFFECT")} AP_SPD_VAR_SET 250: {F(spd)} -> {F(spd2)} (restored)");

        // NAV1 standby
        var stby = await Read("NAV STANDBY FREQUENCY:1", "MHz");
        Send("NAV1_STBY_SET_HZ", 113_400_000);
        await Task.Delay(1500);
        var stby2 = await Read("NAV STANDBY FREQUENCY:1", "MHz");
        if (stby is not null) Send("NAV1_STBY_SET_HZ", (uint)Math.Round(stby.Value * 1_000_000));
        Log($"{(stby2 is > 113.39 and < 113.41 ? "ok     " : "NO EFFECT")} NAV1_STBY_SET_HZ 113.40: {F(stby)} -> {F(stby2)} (restored)");

        // second engine levers: a small throttle move, then back
        var thr2 = await Read("GENERAL ENG THROTTLE LEVER POSITION:2", "percent");
        if (thr2 is not null)
        {
            var target = Math.Clamp(thr2.Value / 100 + (thr2.Value > 50 ? -0.05 : 0.05), 0, 1);
            Send("THROTTLE2_SET", (uint)Math.Round(target * 16383));
            await Task.Delay(1500);
            var thr2b = await Read("GENERAL ENG THROTTLE LEVER POSITION:2", "percent");
            Send("THROTTLE2_SET", (uint)Math.Round(thr2.Value / 100 * 16383));
            Log($"{(thr2b is not null && Math.Abs(thr2b.Value - target * 100) < 2 ? "ok     " : "NO EFFECT")} THROTTLE2_SET: {F(thr2)} -> {F(thr2b)} % (target {target * 100:0}, restored). With a hardware throttle the lever may jump back.");
        }

        // engine failure: only on request (it really fails the engine for a few seconds). Both engines of the twin: Commercial 3
        // and the Commercial checkride fail them one at a time and then both.
        var answer = _ask("Test the engine failure event now? It fails each engine for 5 s, then repairs it (y/N)");
        if (answer?.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase) == true)
        {
            var engines = (int)(await Read("NUMBER OF ENGINES", "number") ?? 1);
            for (var n = 1; n <= Math.Min(engines, 2); n++)
            {
                var f0 = await Read($"ENG FAILED:{n}", "bool");
                Send($"TOGGLE_ENGINE{n}_FAILURE");
                await Task.Delay(5000);
                var f1 = await Read($"ENG FAILED:{n}", "bool");
                var rpm = await Read($"GENERAL ENG RPM:{n}", "rpm");
                var n1 = await Read($"TURB ENG N1:{n}", "percent");
                Send($"TOGGLE_ENGINE{n}_FAILURE");
                await Task.Delay(3000);
                var f2 = await Read($"ENG FAILED:{n}", "bool");
                Log($"{(f1 == 1 && f2 == f0 ? "ok     " : "NO EFFECT")} TOGGLE_ENGINE{n}_FAILURE: ENG FAILED:{n} {F(f0)} -> {F(f1)} (RPM {F(rpm, "0")}, N1 {F(n1, "0")}) -> {F(f2)} after the second toggle");
            }
        }
        else Log("engine failure test skipped by the user");
    }
}
