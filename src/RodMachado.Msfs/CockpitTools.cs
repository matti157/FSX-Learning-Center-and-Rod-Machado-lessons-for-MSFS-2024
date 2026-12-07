using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// Developer tools for the compatibility checks: MSFS 2024 input events (cockpit buttons such as the
/// KAP140 NAV/APR keys), raw K: events, autopilot state and the KBFI ILS test flight. Every line goes to
/// the console and to a log file.
/// </summary>
public sealed class CockpitTools : IDisposable
{
    private const uint EnumerateRecvId = 34; // SIMCONNECT_RECV_ID_ENUMERATE_INPUT_EVENTS
    private readonly SimConnectClient _client;
    private readonly StreamWriter _log;
    private readonly ConcurrentDictionary<string, ulong> _inputs = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<uint, TaskCompletionSource<byte[]>> _reads = new();
    private readonly Dictionary<string, uint> _events = new();
    private TaskCompletionSource<bool>? _enumerated;
    // One data definition per simvar, reused: SimConnect has a cap on definitions (TOO_MANY_OBJECTS)
    private readonly Dictionary<(string Name, string Unit), uint> _definitions = new();
    private uint _nextDefinition = 2000, _nextRequest = 2000, _nextEvent = 2000;

    public CockpitTools(SimConnectClient client, string logPath)
    {
        _client = client;
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        _log = new StreamWriter(logPath, append: true, Encoding.UTF8) { AutoFlush = true };
        LogPath = logPath;
        _client.MessageReceived += OnMessage;
        _client.DataReceived += OnData;
    }

    public string LogPath { get; }

    public void Log(string line)
    {
        var text = $"{DateTime.Now:HH:mm:ss} {line}";
        Console.WriteLine(text);
        _log.WriteLine(text);
    }

    private void OnMessage(uint id, nint data, uint size)
    {
        if (id != EnumerateRecvId) return;
        var count = Marshal.ReadInt32(data, 16);
        var entry = Marshal.ReadInt32(data, 20);
        var outOf = Marshal.ReadInt32(data, 24);
        for (var i = 0; i < count; i++)
        {
            var p = data + 28 + i * 76;
            var bytes = new byte[64];
            Marshal.Copy(p, bytes, 0, 64);
            var end = Array.IndexOf(bytes, (byte)0);
            var name = Encoding.ASCII.GetString(bytes, 0, end < 0 ? 64 : end);
            _inputs[name] = (ulong)Marshal.ReadInt64(p + 64);
        }
        if (entry + 1 >= outOf) _enumerated?.TrySetResult(true);
    }

    private void OnData(uint requestId, nint data)
    {
        if (!_reads.TryRemove(requestId, out var tcs)) return;
        var bytes = new byte[8];
        Marshal.Copy(data, bytes, 0, 8);
        tcs.TrySetResult(bytes);
    }

    // ------------------------------------------------------------ input events

    public async Task<IReadOnlyList<(string Name, ulong Hash)>> InputEventsAsync(string? filter)
    {
        if (_inputs.IsEmpty)
        {
            _enumerated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var request = _nextRequest++;
            _client.Call(h => SimConnectNative.SimConnect_EnumerateInputEvents(h, request), "EnumerateInputEvents");
            await Task.WhenAny(_enumerated.Task, Task.Delay(5000));
        }
        return _inputs.Where(kv => filter is null || kv.Key.Contains(filter, StringComparison.OrdinalIgnoreCase))
                      .OrderBy(kv => kv.Key).Select(kv => (kv.Key, kv.Value)).ToList();
    }

    public async Task<bool> SetInputEventAsync(string name, double value)
    {
        await InputEventsAsync(null);
        if (!_inputs.TryGetValue(name, out var hash)) { Log($"input event '{name}' not found"); return false; }
        var bytes = BitConverter.GetBytes(value);
        _client.Call(h => SimConnectNative.SimConnect_SetInputEvent(h, hash, (uint)bytes.Length, bytes), $"SetInputEvent({name})");
        Log($"input event {name} = {value.ToString(CultureInfo.InvariantCulture)}");
        return true;
    }

    // ------------------------------------------------------------ K: events and simvars

    public void Transmit(string simEvent, uint value = 0)
    {
        if (!_events.TryGetValue(simEvent, out var id))
        {
            id = _nextEvent++;
            var eventId = id;
            _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, eventId, simEvent), $"Map {simEvent}");
            _events[simEvent] = id;
        }
        _client.Call(h => SimConnectNative.SimConnect_TransmitClientEvent(h, SimConnectNative.UserAircraft, id, value,
            SimConnectNative.GroupPriorityHighest, SimConnectNative.EventFlagGroupIdIsPriority), $"Transmit {simEvent}");
        Log($"K:{simEvent} {value}");
    }

    public async Task<double?> ReadAsync(string name, string unit)
    {
        var definition = Definition(name, unit);
        var request = _nextRequest++;
        var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _reads[request] = tcs;
        _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(h, request, definition, SimConnectNative.UserAircraft, SimConnectPeriod.Once, 0, 0, 0, 0), $"Read {name}");
        var done = await Task.WhenAny(tcs.Task, Task.Delay(2000));
        _reads.TryRemove(request, out _);
        return done == tcs.Task ? BitConverter.ToDouble(tcs.Task.Result, 0) : null;
    }

    /// <summary>Moves the user aircraft (developer tools: chartdata reads the facilities of MSFS around each lesson).</summary>
    public void Teleport(double lat, double lon, double altFeet)
    {
        Write("PLANE LATITUDE", "degrees", lat);
        Write("PLANE LONGITUDE", "degrees", lon);
        Write("PLANE ALTITUDE", "feet", altFeet);
    }

    private void Write(string name, string unit, double value)
    {
        var definition = Definition(name, unit);
        var bytes = BitConverter.GetBytes(value);
        _client.Call(h => SimConnectNative.SimConnect_SetDataOnSimObject(h, definition, SimConnectNative.UserAircraft, 0, 0, (uint)bytes.Length, bytes), $"Write {name}");
    }

    private uint Definition(string name, string unit)
    {
        if (_definitions.TryGetValue((name, unit), out var definition)) return definition;
        definition = _nextDefinition++;
        var id = definition;
        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, id, name, unit, SimConnectDataType.Float64, 0, SimConnectNative.Unused), $"Define {name}");
        _definitions[(name, unit)] = definition;
        return definition;
    }

    /// <summary>Tunes ADF1 (kHz, e.g. 362): ADF_ACTIVE_SET wants the BCD of Hz x 10 (compatibility probe).</summary>
    public void SetAdf(double khz)
    {
        uint value = (uint)Math.Round(khz * 10_000), bcd = 0;
        for (var shift = 0; value > 0; shift += 4, value /= 10) bcd |= (value % 10) << shift;
        Transmit("ADF_ACTIVE_SET", bcd);
    }

    private static readonly (string Label, string Var)[] ApVars =
    [
        ("MASTER", "AUTOPILOT MASTER"), ("HDG", "AUTOPILOT HEADING LOCK"), ("ALT", "AUTOPILOT ALTITUDE LOCK"),
        ("VS", "AUTOPILOT VERTICAL HOLD"), ("NAV", "AUTOPILOT NAV1 LOCK"), ("APR", "AUTOPILOT APPROACH HOLD"),
        ("GS", "AUTOPILOT GLIDESLOPE HOLD"), ("BC", "AUTOPILOT BACKCOURSE HOLD"), ("APR ARM", "AUTOPILOT APPROACH ARM"),
        ("GS ARM", "AUTOPILOT GLIDESLOPE ARM"), ("NAV1 SIGNAL", "NAV HAS NAV:1"), ("LOC", "NAV HAS LOCALIZER:1"),
    ];

    public async Task<string> ApStateAsync()
    {
        var parts = new List<string>();
        foreach (var (label, v) in ApVars)
        {
            var value = await ReadAsync(v, "bool");
            parts.Add($"{label} {(value is null ? "?" : value.Value.ToString("0", CultureInfo.InvariantCulture))}");
        }
        var freq = await ReadAsync("NAV ACTIVE FREQUENCY:1", "MHz");
        parts.Add($"NAV1 {freq?.ToString("0.00", CultureInfo.InvariantCulture) ?? "?"}");
        var line = string.Join(" | ", parts);
        Log($"AP: {line}");
        return line;
    }

    // ------------------------------------------------------------ ILS test (KBFI 14R, former 13R of the FSX lessons)

    // KBFI 14R/32L in MSFS 2024 (compatibility probe, 16/11/2026): center, true heading, length.
    private const double RunwayLat = 47.52864, RunwayLon = -122.30129, RunwayHeading = 150.2, RunwayLength = 3047;

    /// <summary>
    /// Puts the aircraft 10 nm out on the KBFI 14R localizer at 2200 ft, 100 kt, KAP140 HDG/ALT, NAV1 110.90,
    /// and logs once a second the localizer/glideslope needles, DME and marker beacons until 1 nm from the
    /// threshold (or Enter). The pilot can try the KAP140 APR key meanwhile.
    /// </summary>
    public async Task IlsTestAsync()
    {
        var thresholdNorth = -Math.Cos(RunwayHeading * Math.PI / 180) * RunwayLength / 2;
        var thresholdEast = -Math.Sin(RunwayHeading * Math.PI / 180) * RunwayLength / 2;
        var mPerDegLon = 111_320 * Math.Cos(RunwayLat * Math.PI / 180);
        var thrLat = RunwayLat + thresholdNorth / 111_320;
        var thrLon = RunwayLon + thresholdEast / mPerDegLon;
        var back = 10 * 1852.0;
        var startLat = thrLat - Math.Cos(RunwayHeading * Math.PI / 180) * back / 111_320;
        var startLon = thrLon - Math.Sin(RunwayHeading * Math.PI / 180) * back / mPerDegLon;

        Log($"ILS test KBFI 14R: threshold {thrLat:0.00000},{thrLon:0.00000}; start 10 nm out {startLat:0.00000},{startLon:0.00000}, 2200 ft");
        Transmit("NAV1_RADIO_SET_HZ", 110_900_000);
        SetAdf(362); // NOLLA (BF), FSX NDB restored by the RML_Navaids scenery, on the final 6.4 nm from the threshold
        Write("PLANE LATITUDE", "degrees", startLat);
        Write("PLANE LONGITUDE", "degrees", startLon);
        Write("PLANE ALTITUDE", "feet", 2200);
        Write("PLANE HEADING DEGREES TRUE", "degrees", RunwayHeading);
        Write("VELOCITY BODY Z", "feet per second", 100 * 1.68781);
        await Task.Delay(1500);
        var magvar = await ReadAsync("MAGVAR", "degrees") ?? 15;
        var hdgMag = (RunwayHeading - magvar + 360) % 360;
        Transmit("AUTOPILOT_ON");
        Transmit("HEADING_BUG_SET", (uint)Math.Round(hdgMag));
        Transmit("AP_HDG_HOLD_ON");
        Transmit("AP_ALT_VAR_SET_ENGLISH", 2200);
        Transmit("AP_ALT_HOLD_ON");
        Log($"Heading bug {hdgMag:0} magnetic. Try the KAP140 APR key now if you like (watch the log). Enter stops the test.");

        var markers = new HashSet<int>();
        while (!(Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.Enter))
        {
            var lat = await ReadAsync("PLANE LATITUDE", "degrees");
            var lon = await ReadAsync("PLANE LONGITUDE", "degrees");
            if (lat is null || lon is null) break;
            var dn = (lat.Value - thrLat) * 111_320;
            var de = (lon.Value - thrLon) * mPerDegLon;
            var distNm = Math.Sqrt(dn * dn + de * de) / 1852;
            var cdi = await ReadAsync("NAV CDI:1", "number");
            var gsi = await ReadAsync("NAV GSI:1", "number");
            var loc = await ReadAsync("NAV HAS LOCALIZER:1", "bool");
            var gs = await ReadAsync("NAV HAS GLIDE SLOPE:1", "bool");
            var dme = await ReadAsync("NAV DME:1", "nautical miles");
            var marker = await ReadAsync("MARKER BEACON STATE", "number");
            var alt = await ReadAsync("INDICATED ALTITUDE", "feet");
            var adfSignal = await ReadAsync("ADF SIGNAL:1", "number");
            var adfBearing = await ReadAsync("ADF RADIAL:1", "degrees");
            var apr = await ReadAsync("AUTOPILOT APPROACH HOLD", "bool");
            var gsHold = await ReadAsync("AUTOPILOT GLIDESLOPE HOLD", "bool");
            var nav = await ReadAsync("AUTOPILOT NAV1 LOCK", "bool");
            if (marker is { } m && m > 0) markers.Add((int)m);
            Log(string.Create(CultureInfo.InvariantCulture,
                $"{distNm,5:0.00} nm  alt {alt,6:0} ft  LOC {loc:0} CDI {cdi,5:0}  GS {gs:0} GSI {gsi,5:0}  DME {dme,5:0.0}  marker {marker:0}  ADF sig {adfSignal:0} brg {adfBearing,4:0}  AP nav {nav:0} apr {apr:0} gs {gsHold:0}"));
            if (distNm < 1) break;
            await Task.Delay(1000);
        }
        Log($"RESULT ILS test: marker states seen {(markers.Count == 0 ? "none" : string.Join(",", markers.OrderBy(x => x)))} (1 outer, 2 middle, 3 inner)");
    }

    public void Dispose()
    {
        _client.MessageReceived -= OnMessage;
        _client.DataReceived -= OnData;
        _log.Dispose();
    }
}
