using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// One-off compatibility probe: checks in a running MSFS 2024 everything the Rod Machado lessons need
/// and that cannot be verified from the files: all levels, ported (Student, Private, Instrument) and
/// still to port (Commercial, ATP, solo flights). Navdata (VOR/ILS/NDB, waypoints,
/// airport COM frequencies), airports and runways, named points and boundaries of the scripts, lesson
/// aircraft available in MSFS, SimVars and events behind every script member, autopilot modes, radios,
/// keys, on-screen text, mission result. Run it from the Instructor ("compat") while flying Private
/// Lesson 1 (air start, Seattle area). Everything goes to a text log.
/// </summary>
public sealed partial class CompatibilityProbe
{
    private const uint VorDefinition = 900, NdbDefinition = 901, AirportDefinition = 902, TaxiDefinition = 903;
    private const uint InputGroup = 10;
    private const double SearchRadiusKm = 160;

    private readonly SimConnectClient _client;
    private readonly MsfsSimulator _sim;
    private readonly StreamWriter _log;
    private readonly Func<string, string?> _ask;
    private readonly CultureInfo _inv = CultureInfo.InvariantCulture;

    private uint _nextDefinition = 500, _nextRequest = 500, _nextEvent = 7000, _nextFacilityRequest = 10000;
    private readonly ConcurrentDictionary<uint, (TaskCompletionSource<byte[]> Tcs, int Size)> _reads = new();
    private readonly ConcurrentDictionary<uint, List<(uint Type, byte[] Data)>> _facilityData = new();
    private readonly ConcurrentDictionary<uint, TaskCompletionSource<bool>> _facilityDone = new();
    private readonly ConcurrentDictionary<uint, List<Minimal>> _lists = new();
    private readonly ConcurrentDictionary<uint, TaskCompletionSource<bool>> _listDone = new();
    private readonly Dictionary<string, uint> _events = new();
    private readonly ConcurrentQueue<(DateTime When, uint EventId)> _keyEvents = new();
    private readonly ConcurrentQueue<SimConnectExceptionInfo> _exceptions = new();
    private readonly Dictionary<uint, string> _keyNames = new();
    private readonly ConcurrentDictionary<uint, int> _messageCounts = new();
    private readonly ConcurrentQueue<(string Kind, string Ident, string Region, double Lat, double Lon, double Freq, uint Flags)> _bubble = new();

    public CompatibilityProbe(SimConnectClient client, MsfsSimulator sim, string logPath, Func<string, string?> ask)
    {
        _client = client;
        _sim = sim;
        _ask = ask;
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        _log = new StreamWriter(logPath, append: false, Encoding.UTF8) { AutoFlush = true };
        LogPath = logPath;
    }

    public string LogPath { get; }

    private sealed record Minimal(char Type, string Ident, string Region, string Airport, double Lat, double Lon);
    private sealed record Navaid(string Kind, string Ident, string Region, string Name, double Lat, double Lon, double FreqMhzOrKhz, int Type, bool HasGs, bool HasDme);
    private sealed record Runway(string Airport, string Name, double Lat, double Lon, double Heading, double Length, double Width, string IlsPrimary, string IlsPrimaryRegion, string IlsSecondary, string IlsSecondaryRegion);

    private void Log(string line)
    {
        var text = $"{DateTime.Now:HH:mm:ss} {line}";
        Console.WriteLine(text);
        _log.WriteLine(text);
    }

    private void Section(string title)
    {
        Log("");
        Log($"===== {title} =====");
    }

    /// <summary>Runs the whole probe, or with <paramref name="groundOnly"/> only the ground-start check (taxiways).</summary>
    public async Task RunAsync(bool groundOnly = false, bool geometryOnly = false, bool aircraftOnly = false, bool jetOnly = false, bool watchOnly = false, bool autothrottleOnly = false, bool vorOnly = false)
    {
        _client.MessageReceived += OnMessage;
        _client.DataReceived += OnData;
        _client.EventReceived += OnEvent;
        _client.ExceptionReceived += OnException;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Log($"{RodMachado.Lessons.ModInfo.LongName} - compatibility probe, log {LogPath}");
            var spec = LoadSpec();
            Log($"Spec: {spec.Count} lessons: " + string.Join(", ", spec.GroupBy(l => l.Level).Select(g => $"{g.Key} {g.Count()}{(g.First().Ported ? "" : " (not ported yet)")}")));

            if (geometryOnly)
            {
                await Step("Navaid geometry FSX vs MSFS (declination, localizer, glide slope, position)", () => ProbeNavGeometry(spec));
                Section("END");
                return;
            }
            if (watchOnly)
            {
                await Step("737: input events that change while you press the MCP buttons by hand", ProbeWatchInputs);
                Section("SimConnect exceptions during the probe");
                if (_exceptions.IsEmpty) Log("none");
                foreach (var e in _exceptions) Log(e.ToString());
                Section("END");
                return;
            }
            if (vorOnly)
            {
                await Step("737 MAX 8: VOR/LOC by hand on the Seattle VOR (course 161, as ATP 1)", ProbeVorByHand);
                Section("SimConnect exceptions during the probe");
                if (_exceptions.IsEmpty) Log("none");
                foreach (var e in _exceptions) Log(e.ToString());
                Section("END");
                return;
            }
            if (autothrottleOnly)
            {
                await Step("737 MAX 8: autothrottle engaged as a pilot does it (speed knob, CMD, SPD, A/T arm, SPD)", ProbeAutothrottleSequence);
                Section("SimConnect exceptions during the probe");
                if (_exceptions.IsEmpty) Log("none");
                foreach (var e in _exceptions) Log(e.ToString());
                Section("END");
                return;
            }
            if (jetOnly)
            {
                await Step("737 MAX 8: autothrottle state, lever control and NAV/APR buttons", ProbeJet);
                Section("SimConnect exceptions during the probe");
                if (_exceptions.IsEmpty) Log("none");
                foreach (var e in _exceptions) Log(e.ToString());
                Section("END");
                return;
            }
            if (aircraftOnly)
            {
                await Step("Lesson aircraft (Baron G58 / 737 MAX 8): engines, levers, flaps, autobrake, FD, A/T, input events", ProbeLessonAircraft);
                await Step("Autopilot modes", ProbeAutopilot);
                await Step("Aircraft controls: throttle lever, cowl flaps, autobrake, flaps, CDI and the aircraft's own autopilot buttons", ProbeAircraftControls);
                Section("SimConnect exceptions during the probe");
                if (_exceptions.IsEmpty) Log("none");
                foreach (var e in _exceptions) Log(e.ToString());
                Section("END");
                return;
            }
            if (groundOnly)
            {
                await Step("Ground starts vs MSFS taxiways and parking spots", () => ProbeGround(spec));
                Section("END");
                return;
            }
            await Step("Aircraft state and SimVars", ProbeSimVars);
            await Step("Lesson aircraft available in MSFS 2024", () => ProbeAircraft(spec));
            await Step("Navdata and airports", () => ProbeFacilities(spec));
            await Step("Ground starts vs MSFS taxiways and parking spots", () => ProbeGround(spec));
            await Step("Navaid geometry FSX vs MSFS (declination, localizer, glide slope, position)", () => ProbeNavGeometry(spec));
            await Step("Radios (set and read back)", ProbeRadios);
            await Step("Navaid reception at the current position", () => ProbeReception(spec));
            await Step("Features FSX vs MSFS 2024: SimVars and events behind the script members", () => ProbeFeatures(spec));
            await Step("Autopilot modes (KAP140)", ProbeAutopilot);
            await Step("On-screen text (SimConnect_Text)", ProbeText);
            await Step("Keys Ctrl+[ and Ctrl+]", ProbeKeys);
            await Step("Mission result (bridge goals)", ProbeResult);

            Section("SimConnect exceptions during the probe");
            if (_exceptions.IsEmpty) Log("none");
            foreach (var e in _exceptions) Log(e.ToString());
            Section("END");
        }
        finally
        {
            _client.MessageReceived -= OnMessage;
            _client.DataReceived -= OnData;
            _client.EventReceived -= OnEvent;
            _client.ExceptionReceived -= OnException;
            _log.Dispose();
        }
    }

    private async Task Step(string title, Func<Task> body)
    {
        Section(title);
        try { await body(); }
        catch (Exception ex) { Log($"STEP FAILED: {ex.GetType().Name}: {ex.Message}"); }
    }

    // ---------------------------------------------------------------- spec

    private sealed record LessonSpec(string Id, string Level, bool Ported, string Aircraft, double Lat, double Lon, double Alt, bool OnGround,
        List<(double Freq, string Kind, string Source)> Radios, List<double[][]> Polygons,
        List<(string Name, double Lat, double Lon)> Points, List<(string Axis, string Op, double Value, string Var)> Boundaries,
        bool UsesMarkers, List<string> Members)
    {
        /// <summary>Lesson id as shown in the log; "*" marks a lesson not ported yet.</summary>
        public string Label => Ported ? Id : Id + " *";
    }

    private static List<LessonSpec> LoadSpec()
    {
        using var stream = typeof(CompatibilityProbe).Assembly.GetManifestResourceStream("Compat.spec.json")
            ?? throw new InvalidOperationException("compat-spec.json resource missing");
        using var doc = JsonDocument.Parse(stream);
        var lessons = new List<LessonSpec>();
        foreach (var l in doc.RootElement.GetProperty("lessons").EnumerateArray())
        {
            var start = l.GetProperty("start");
            var radios = l.GetProperty("radios").EnumerateArray()
                .Select(r => (r.GetProperty("freq").GetDouble(), r.GetProperty("kind").GetString()!, r.GetProperty("source").GetString()!)).ToList();
            var polys = l.GetProperty("runwayPolygons").EnumerateArray()
                .Select(p => p.EnumerateArray().Select(pt => new[] { pt[0].GetDouble(), pt[1].GetDouble() }).ToArray()).ToList();
            string Str(string name) => l.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
            IEnumerable<JsonElement> Arr(string name) => l.TryGetProperty(name, out var v) ? v.EnumerateArray() : Enumerable.Empty<JsonElement>();
            var points = Arr("points").Select(p => (p.GetProperty("name").GetString()!, p.GetProperty("lat").GetDouble(), p.GetProperty("lon").GetDouble())).ToList();
            var bounds = Arr("boundaries").Select(b => (b.GetProperty("axis").GetString()!, b.GetProperty("op").GetString()!, b.GetProperty("value").GetDouble(), b.GetProperty("var").GetString()!)).ToList();
            var members = Arr("members").Select(m => m.GetString()!).ToList();
            var id = l.GetProperty("id").GetString()!;
            var level = Str("level") is { Length: > 0 } lv ? lv : id.Split('/')[0];
            var ported = l.TryGetProperty("ported", out var pv) ? pv.GetBoolean() : true;
            var markers = l.TryGetProperty("usesMarkers", out var mv) && mv.GetBoolean();
            lessons.Add(new LessonSpec(id, level, ported, Str("aircraft"), start.GetProperty("lat").GetDouble(), start.GetProperty("lon").GetDouble(),
                start.GetProperty("alt").GetDouble(), start.GetProperty("onGround").GetBoolean(), radios, polys, points, bounds, markers, members));
        }
        return lessons;
    }

    // ---------------------------------------------------------------- messages

    private void OnException(SimConnectExceptionInfo info) => _exceptions.Enqueue(info);

    private void OnEvent(uint eventId, uint data)
    {
        if (_keyNames.ContainsKey(eventId)) _keyEvents.Enqueue((DateTime.Now, eventId));
    }

    private void OnData(uint requestId, nint data)
    {
        if (!_reads.TryRemove(requestId, out var read)) return;
        var bytes = new byte[read.Size];
        Marshal.Copy(data, bytes, 0, bytes.Length);
        read.Tcs.TrySetResult(bytes);
    }

    private void OnMessage(uint id, nint data, uint size)
    {
        _messageCounts.AddOrUpdate(id, 1, (_, n) => n + 1);
        switch (id)
        {
            // SIMCONNECT_RECV_AIRPORT_LIST (18), VOR_LIST (19), NDB_LIST (20), WAYPOINT_LIST (21): facilities in the
            // reality bubble (in MSFS 2024 in practice the whole world)
            case 18 or 19 or 20 or 21:
            {
                var count = Marshal.ReadInt32(data, 16);
                var stride = id switch { 18 => 36, 20 => 44, 21 => 40, _ => 80 };
                for (var i = 0; i < count; i++)
                {
                    var p = data + 28 + i * stride;
                    var lat = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p + 12));
                    var lon = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p + 20));
                    var freq = id is 18 or 21 ? 0 : (uint)Marshal.ReadInt32(p + 40);
                    var flags = id == 19 ? (uint)Marshal.ReadInt32(p + 44) : 0;
                    _bubble.Enqueue((id switch { 18 => "APT", 20 => "NDB", 21 => "WPT", _ => "VOR" }, Ansi(p, 9), Ansi(p + 9, 3), lat, lon, freq, flags));
                }
                return;
            }
        }
        if (id == (uint)SimConnectRecvId.EnumerateInputEvents) { OnInputEvents(data); return; }
        if (id == (uint)SimConnectRecvId.GetInputEvent) { OnGetInputEvent(data); return; }
        switch ((SimConnectRecvId)id)
        {
            case SimConnectRecvId.FacilityData:
            {
                var request = (uint)Marshal.ReadInt32(data, 12);
                var type = (uint)Marshal.ReadInt32(data, 24);
                var length = (int)size - 40;
                if (length <= 0) return;
                var bytes = new byte[length];
                Marshal.Copy(data + 40, bytes, 0, length);
                _facilityData.GetOrAdd(request, _ => new()).Add((type, bytes));
                break;
            }
            case SimConnectRecvId.FacilityDataEnd:
            {
                var request = (uint)Marshal.ReadInt32(data, 12);
                if (_facilityDone.TryGetValue(request, out var done)) done.TrySetResult(true);
                break;
            }
            case SimConnectRecvId.EnumerateSimObjectAndLiveryList:
            {
                // SIMCONNECT_RECV_LIST_TEMPLATE (request 12, count 16, entry 20, outOf 24), then entries of
                // SIMCONNECT_ENUMERATE_SIMOBJECT_LIVERY: AircraftTitle[256], LiveryName[256]
                var count = Marshal.ReadInt32(data, 16);
                var entry = Marshal.ReadInt32(data, 20);
                var outOf = Marshal.ReadInt32(data, 24);
                for (var i = 0; i < count; i++)
                {
                    var p = data + 28 + i * 512;
                    _aircraftTitles.Enqueue((Ansi(p, 256), Ansi(p + 256, 256)));
                }
                if (entry + 1 >= outOf) _aircraftDone.TrySetResult(true);
                break;
            }
            case SimConnectRecvId.FacilityMinimalList:
            {
                var request = (uint)Marshal.ReadInt32(data, 12);
                var count = Marshal.ReadInt32(data, 16);
                var entry = Marshal.ReadInt32(data, 20);
                var outOf = Marshal.ReadInt32(data, 24);
                var list = _lists.GetOrAdd(request, _ => new());
                for (var i = 0; i < count; i++)
                {
                    var p = data + 28 + i * 42;
                    var type = (char)Marshal.ReadByte(p);
                    lock (list)
                        list.Add(new Minimal(type, Ansi(p + 1, 9), Ansi(p + 10, 3), Ansi(p + 13, 5),
                            BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p + 18)), BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p + 26))));
                }
                if (entry + 1 >= outOf && _listDone.TryGetValue(request, out var done)) done.TrySetResult(true);
                break;
            }
        }
    }

    private static string Ansi(nint p, int max)
    {
        var bytes = new byte[max];
        Marshal.Copy(p, bytes, 0, max);
        return Ansi(bytes, 0, max);
    }

    private static string Ansi(byte[] bytes, int offset, int max)
    {
        var end = Array.IndexOf(bytes, (byte)0, offset, max);
        return Encoding.ASCII.GetString(bytes, offset, (end < 0 ? offset + max : end) - offset).Trim();
    }

    // ---------------------------------------------------------------- simvars and events

    /// <summary>Reads one SimVar once. Null when the sim gives no answer (unknown name/unit).</summary>
    private async Task<double?> Read(string name, string unit)
    {
        var bytes = await ReadRaw(name, unit, SimConnectDataType.Float64);
        return bytes is null ? null : BitConverter.ToDouble(bytes, 0);
    }

    private async Task<string?> ReadString(string name)
    {
        var bytes = await ReadRaw(name, null, SimConnectDataType.String64);
        return bytes is null ? null : Ansi(bytes, 0, 64);
    }

    private async Task<byte[]?> ReadRaw(string name, string? unit, SimConnectDataType type)
    {
        var definition = _nextDefinition++;
        var request = _nextRequest++;
        var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _reads[request] = (tcs, type == SimConnectDataType.String64 ? 64 : 8);
        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, definition, name, unit, type, 0, SimConnectNative.Unused), $"AddToDataDefinition({name})");
        _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(h, request, definition, SimConnectNative.UserAircraft, SimConnectPeriod.Once, 0, 0, 0, 0), $"Request({name})");
        var finished = await Task.WhenAny(tcs.Task, Task.Delay(3000));
        _reads.TryRemove(request, out _);
        return finished == tcs.Task ? tcs.Task.Result : null;
    }

    private void Send(string simEvent, uint value = 0)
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
    }

    private static string F(double? v, string format = "0.###") => v is null ? "n/a" : v.Value.ToString(format, CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- 1. simvars

    private static readonly (string Name, string Unit, string UsedFor)[] SimVars =
    [
        ("AIRSPEED INDICATED", "knots", "IndicatedAirspeed"),
        ("PRESSURE ALTITUDE", "feet", "PressureAltitude"),
        ("INDICATED ALTITUDE", "feet", "altitude tolerances"),
        ("PLANE ALT ABOVE GROUND", "feet", "AbsoluteAGLAltitude"),
        ("VERTICAL SPEED", "feet per minute", "VerticalSpeed"),
        ("PLANE PITCH DEGREES", "degrees", "Pitch"),
        ("PLANE BANK DEGREES", "degrees", "Bank"),
        ("PLANE HEADING DEGREES MAGNETIC", "degrees", "Heading"),
        ("GPS GROUND MAGNETIC TRACK", "degrees", "Track"),
        ("MAGVAR", "degrees", "MagneticVariation"),
        ("PLANE LATITUDE", "degrees", "Position"),
        ("PLANE LONGITUDE", "degrees", "Position"),
        ("SIM ON GROUND", "bool", "OnGround"),
        ("STALL WARNING", "bool", "OnStall"),
        ("NUMBER OF ENGINES", "number", "NumEngines"),
        ("GENERAL ENG RPM:1", "rpm", "Engine.RPM"),
        ("RECIP ENG MANIFOLD PRESSURE:1", "inHg", "Engine.ManifoldPressure"),
        ("TURB ENG N1:1", "percent", "Engine.N1 (737 only)"),
        ("GENERAL ENG THROTTLE LEVER POSITION:1", "percent", "EngineController.Throttle"),
        ("GENERAL ENG MIXTURE LEVER POSITION:1", "percent", "EngineController.Mixture"),
        ("GENERAL ENG PROPELLER LEVER POSITION:1", "percent", "EngineController.Prop"),
        ("RECIP ENG COWL FLAP POSITION:1", "percent", "EngineController.CowlFlaps"),
        ("ELEVATOR TRIM POSITION", "degrees", "Cockpit.ElevatorTrim"),
        ("FLAPS HANDLE INDEX", "number", "Cockpit.FlapsHandlePos"),
        ("GEAR HANDLE POSITION", "bool", "Cockpit.LandingGearHandlePos"),
        ("LIGHT LANDING", "bool", "Cockpit.LandingLightsOn"),
        ("BRAKE PARKING POSITION", "bool", "Cockpit.ParkingBrakeOn"),
        ("MARKER BEACON STATE", "number", "Cockpit.Marker"),
        ("COM ACTIVE FREQUENCY:1", "MHz", "COMRadio.Frequency"),
        ("NAV ACTIVE FREQUENCY:1", "MHz", "VORRadio(1).Frequency"),
        ("NAV ACTIVE FREQUENCY:2", "MHz", "VORRadio(2).Frequency"),
        ("NAV OBS:1", "degrees", "VORRadio.OBS"),
        ("NAV TOFROM:1", "enum", "VORRadio.ToFrom"),
        ("NAV CDI:1", "number", "VORRadio.CourseDeviation"),
        ("NAV GSI:1", "number", "VORRadio.GSDeviation"),
        ("NAV DME:1", "nautical miles", "VORRadio.DMEDistance"),
        ("NAV HAS NAV:1", "bool", "reception check"),
        ("ADF ACTIVE FREQUENCY:1", "kHz", "ADFRadio.Frequency"),
        ("ADF RADIAL:1", "degrees", "ADFRadio.Bearing"),
        ("ADF SIGNAL:1", "number", "reception check"),
        ("TRANSPONDER CODE:1", "number", "Transponder.TransponderCode"),
        ("AUTOPILOT AVAILABLE", "bool", "Autopilot"),
        ("AUTOPILOT MASTER", "bool", "AP.Master"),
        ("ABSOLUTE TIME", "seconds", "Flight.ElapsedTime"),
    ];

    private async Task ProbeSimVars()
    {
        var missing = 0;
        foreach (var (name, unit, usedFor) in SimVars)
        {
            var v = await Read(name, unit);
            if (v is null) missing++;
            Log($"{(v is null ? "MISSING" : "ok     ")} {name,-40} {F(v),14} {unit,-16} <- {usedFor}");
        }
        foreach (var name in new[] { "NAV IDENT:1", "NAV NAME:1", "ADF IDENT:1", "ATC MODEL", "TITLE" })
            Log($"string  {name,-40} '{await ReadString(name) ?? "n/a"}'");
        Log(missing == 0 ? "RESULT simvars: all readable" : $"RESULT simvars: {missing} not readable");
    }

    // ---------------------------------------------------------------- 2. facilities

    private readonly List<Navaid> _navaids = new();
    private readonly List<Runway> _runways = new();

    private async Task<List<Minimal>> RequestAll(uint listType)
    {
        var request = _nextFacilityRequest++;
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _listDone[request] = done;
        _client.Call(h => SimConnectNative.SimConnect_RequestAllFacilities(h, listType, request), "RequestAllFacilities");
        await Task.WhenAny(done.Task, Task.Delay(10000));
        if (!done.Task.IsCompleted) Log($"  (list {listType} not complete after 10 s)");
        return _lists.TryGetValue(request, out var list) ? list : new();
    }

    private async Task<List<(uint Type, byte[] Data)>> RequestData(uint definition, string icao, string region, byte type)
    {
        var request = _nextFacilityRequest++;
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _facilityDone[request] = done;
        _client.Call(h => SimConnectNative.SimConnect_RequestFacilityData_EX1(h, definition, request, icao, region, type), $"RequestFacilityData({icao})");
        await Task.WhenAny(done.Task, Task.Delay(5000));
        return _facilityData.TryGetValue(request, out var data) ? data : new();
    }

    private void Define(uint definition, params string[] fields)
    {
        foreach (var f in fields)
            _client.Call(h => SimConnectNative.SimConnect_AddToFacilityDefinition(h, definition, f), $"AddToFacilityDefinition({f})");
    }

    private readonly List<Minimal> _waypoints = new();
    private readonly List<(string Airport, int Type, double Mhz, string Name, double Lat, double Lon)> _frequencies = new();

    private static string FrequencyType(int type) => type switch
    {
        1 => "ATIS", 2 => "MULTICOM", 3 => "UNICOM", 4 => "CTAF", 5 => "GROUND", 6 => "TOWER", 7 => "CLEARANCE",
        8 => "APPROACH", 9 => "DEPARTURE", 10 => "CENTER", 11 => "FSS", 12 => "AWOS", 13 => "ASOS", 14 => "CPT", 15 => "GCO",
        _ => $"type {type}",
    };

    /// <summary>Every position of a lesson that the world must match: start, runway polygons, named points.</summary>
    private static IEnumerable<(double Lat, double Lon)> Places(LessonSpec l) =>
        new[] { (l.Lat, l.Lon) }
            .Concat(l.Polygons.Select(p => (p.Average(x => x[0]), p.Average(x => x[1]))))
            .Concat(l.Points.Select(p => (p.Lat, p.Lon)));

    private async Task ProbeFacilities(List<LessonSpec> spec)
    {
        Define(VorDefinition, "OPEN VOR", "VOR_LATITUDE", "VOR_LONGITUDE", "FREQUENCY", "TYPE", "IS_NAV", "IS_DME", "HAS_GLIDE_SLOPE", "NAME", "CLOSE VOR");
        Define(NdbDefinition, "OPEN NDB", "LATITUDE", "LONGITUDE", "FREQUENCY", "TYPE", "NAME", "CLOSE NDB");
        Define(AirportDefinition, "OPEN AIRPORT", "ICAO", "LATITUDE", "LONGITUDE", "N_RUNWAYS",
            "OPEN RUNWAY", "LATITUDE", "LONGITUDE", "HEADING", "LENGTH", "WIDTH",
            "PRIMARY_NUMBER", "PRIMARY_DESIGNATOR", "SECONDARY_NUMBER", "SECONDARY_DESIGNATOR",
            "PRIMARY_ILS_ICAO", "PRIMARY_ILS_REGION", "SECONDARY_ILS_ICAO", "SECONDARY_ILS_REGION",
            "CLOSE RUNWAY",
            "OPEN FREQUENCY", "TYPE", "FREQUENCY", "NAME", "CLOSE FREQUENCY",
            "CLOSE AIRPORT");

        var places = spec.SelectMany(Places).ToList();
        bool Near(Minimal m) => places.Any(p => Km(p.Lat, p.Lon, m.Lat, m.Lon) < SearchRadiusKm);

        // SIMCONNECT_FACILITY_LIST_TYPE: 0 airport, 1 waypoint, 2 NDB, 3 VOR
        var vors = (await RequestAll(3)).Where(Near).ToList();
        var ndbs = (await RequestAll(2)).Where(Near).ToList();
        var airports = (await RequestAll(0)).Where(Near).ToList();
        _waypoints.AddRange((await RequestAll(1)).Where(m => places.Any(p => Km(p.Lat, p.Lon, m.Lat, m.Lon) < 60)));
        Log($"Facilities within {SearchRadiusKm} km of the lessons: {vors.Count} VOR/ILS, {ndbs.Count} NDB, {airports.Count} airports; {_waypoints.Count} waypoints within 60 km");
        Log("Messages received so far by SIMCONNECT_RECV_ID: " + string.Join(", ", _messageCounts.OrderBy(k => k.Key).Select(k => $"{k.Key}x{k.Value}")));
        if (vors.Count + ndbs.Count + airports.Count == 0)
        {
            Log("RequestAllFacilities returned nothing: falling back to RequestFacilitiesList_EX1 (reality bubble around the aircraft)");
            foreach (var type in new uint[] { 3, 2, 0, 1 })
            {
                var request = _nextFacilityRequest++;
                _client.Call(h => SimConnectNative.SimConnect_RequestFacilitiesList_EX1(h, type, request), "RequestFacilitiesList_EX1");
                await Task.Delay(4000);
            }
            foreach (var f in _bubble)
            {
                if (f.Kind == "NDB")
                    _navaids.Add(new Navaid("NDB", f.Ident, f.Region, "", f.Lat, f.Lon, f.Freq / 1000.0, 0, false, false));
                else if (f.Kind == "VOR")
                {
                    var mhz = f.Freq / 1_000_000.0;
                    var loc = (f.Flags & 2) != 0;
                    _navaids.Add(new Navaid(loc ? "ILS" : "VOR", f.Ident, f.Region, "", f.Lat, f.Lon, mhz, 0, (f.Flags & 4) != 0, (f.Flags & 8) != 0));
                }
                else if (f.Kind == "WPT")
                {
                    if (places.Any(p => Km(p.Lat, p.Lon, f.Lat, f.Lon) < 60)) _waypoints.Add(new Minimal('W', f.Ident, f.Region, "", f.Lat, f.Lon));
                }
                else airports.Add(new Minimal('A', f.Ident, f.Region, "", f.Lat, f.Lon));
            }
            Log($"Bubble: {_bubble.Count(f => f.Kind == "VOR")} VOR/ILS, {_bubble.Count(f => f.Kind == "NDB")} NDB, {_bubble.Count(f => f.Kind == "APT")} airports, {_bubble.Count(f => f.Kind == "WPT")} waypoints ({_waypoints.Count} within 60 km of the lessons)");
            Log("Messages received by SIMCONNECT_RECV_ID: " + string.Join(", ", _messageCounts.OrderBy(k => k.Key).Select(k => $"{k.Key}x{k.Value}")));
        }

        foreach (var v in vors) await LoadVor(v.Ident, v.Region);
        foreach (var n in ndbs)
        {
            foreach (var (type, d) in await RequestData(NdbDefinition, n.Ident, n.Region, (byte)'N'))
                if (type == 20 && d.Length >= 88)
                    _navaids.Add(new Navaid("NDB", n.Ident, n.Region, Ansi(d, 24, 64), BitConverter.ToDouble(d, 0), BitConverter.ToDouble(d, 8),
                        BitConverter.ToUInt32(d, 16) / 1000.0, BitConverter.ToInt32(d, 20), false, false));
        }

        // Airports near any lesson place (start, runway polygon, named point): runways, their ILS, COM frequencies
        var rawFrequencyLogged = 0;
        foreach (var a in airports.Where(a => places.Any(p => Km(p.Lat, p.Lon, a.Lat, a.Lon) < 40)))
        {
            string icao = a.Ident;
            foreach (var (type, d) in await RequestData(AirportDefinition, a.Ident, a.Region, 0))
            {
                if (type == 0 && d.Length >= 28) icao = Ansi(d, 0, 8);
                // RUNWAY: lat 0, lon 8, heading 16, length 20, width 24, numbers/designators 28-40, ILS icao/region 44-68
                if (type == 1 && d.Length >= 76)
                {
                    var name = $"{RunwayId(BitConverter.ToInt32(d, 28), BitConverter.ToInt32(d, 32))}/{RunwayId(BitConverter.ToInt32(d, 36), BitConverter.ToInt32(d, 40))}";
                    _runways.Add(new Runway(icao, name, BitConverter.ToDouble(d, 0), BitConverter.ToDouble(d, 8), BitConverter.ToSingle(d, 16),
                        BitConverter.ToSingle(d, 20), BitConverter.ToSingle(d, 24), Ansi(d, 44, 8), Ansi(d, 52, 8), Ansi(d, 60, 8), Ansi(d, 68, 8)));
                }
                // FREQUENCY: type 0 (int32), frequency 4 (int32, Hz), name 8 (64)
                if (type == 3 && d.Length >= 8)
                {
                    var raw = BitConverter.ToInt32(d, 4);
                    var mhz = raw > 10_000_000 ? raw / 1_000_000.0 : raw > 10_000 ? raw / 1000.0 : raw / 100.0;
                    if (rawFrequencyLogged++ < 3) Log($"  (raw airport frequency record: type {BitConverter.ToInt32(d, 0)}, value {raw} -> {mhz:0.000} MHz)");
                    _frequencies.Add((icao, BitConverter.ToInt32(d, 0), mhz, d.Length >= 72 ? Ansi(d, 8, 64) : "", a.Lat, a.Lon));
                }
            }
        }
        foreach (var r in _runways)
            foreach (var (ils, region) in new[] { (r.IlsPrimary, r.IlsPrimaryRegion), (r.IlsSecondary, r.IlsSecondaryRegion) })
                if (ils.Length > 0 && !_navaids.Any(n => n.Ident == ils && n.Region == region)) await LoadVor(ils, region);

        Log($"Loaded {_navaids.Count} navaids, {_runways.Count} runways, {_frequencies.Count} airport COM frequencies");
        foreach (var n in _navaids.OrderBy(n => n.Kind).ThenBy(n => n.FreqMhzOrKhz))
            Log($"  {n.Kind,-4} {n.Ident,-6} {n.Region,-3} {n.FreqMhzOrKhz,8:0.00} type {n.Type,2} gs {(n.HasGs ? 1 : 0)} dme {(n.HasDme ? 1 : 0)} {n.Lat,10:0.0000} {n.Lon,11:0.0000} {n.Name}");
        foreach (var r in _runways.OrderBy(r => r.Airport))
            Log($"  RWY {r.Airport,-5} {r.Name,-8} {r.Lat,10:0.00000} {r.Lon,11:0.00000} hdg {r.Heading,6:0.0} {r.Length,6:0} x {r.Width,3:0} m  ILS {r.IlsPrimary}/{r.IlsSecondary}");
        foreach (var f in _frequencies.OrderBy(f => f.Airport).ThenBy(f => f.Mhz))
            Log($"  COM {f.Airport,-5} {f.Mhz,8:0.000} {FrequencyType(f.Type),-10} {f.Name}");

        Section("Lesson radios vs MSFS navdata (* = lesson not ported yet)");
        var missing = new Dictionary<string, int>();
        foreach (var lesson in spec)
            foreach (var (freq, kind, source) in lesson.Radios)
            {
                var important = !source.Contains("standby", StringComparison.OrdinalIgnoreCase) && !(kind == "COM" && source.StartsWith("FLT"));
                if (kind == "COM")
                {
                    var hit = _frequencies.Where(f => Math.Abs(f.Mhz - freq) < 0.006)
                                          .Select(f => (f, km: Places(lesson).Min(p => Km(p.Lat, p.Lon, f.Lat, f.Lon))))
                                          .Where(x => x.km < 60).OrderBy(x => x.km).FirstOrDefault();
                    if (hit.f.Airport is null)
                    {
                        if (important) missing[lesson.Level] = missing.GetValueOrDefault(lesson.Level) + 1;
                        var near = string.Join(", ", _frequencies.Where(f => Places(lesson).Min(p => Km(p.Lat, p.Lon, f.Lat, f.Lon)) < 15)
                                                                 .Select(f => $"{f.Airport} {FrequencyType(f.Type)} {f.Mhz:0.000}").Distinct().Take(12));
                        Log($"{(important ? "MISSING" : "info   ")} {lesson.Label,-34} COM  {freq,7:0.000} ({source}): no airport frequency within 60 km. Nearby: {near}");
                    }
                    else
                        Log($"ok      {lesson.Label,-34} COM  {freq,7:0.000} ({source}): {hit.f.Airport} {FrequencyType(hit.f.Type)} {hit.f.Name} at {hit.km:0} km");
                    continue;
                }
                var candidates = _navaids.Where(n => kind == "NDB" ? n.Kind == "NDB" && Math.Abs(n.FreqMhzOrKhz - freq) < 0.6
                                                                  : n.Kind != "NDB" && Math.Abs(n.FreqMhzOrKhz - freq) < 0.006)
                                         .Select(n => (n, km: Places(lesson).Min(p => Km(p.Lat, p.Lon, n.Lat, n.Lon))))
                                         .OrderBy(x => x.km).ToList();
                var best = candidates.FirstOrDefault();
                if (best.n is null)
                {
                    if (important) missing[lesson.Level] = missing.GetValueOrDefault(lesson.Level) + 1;
                    Log($"MISSING {lesson.Label,-34} {kind,-4} {freq,7:0.00} ({source}): no station with this frequency within {SearchRadiusKm} km");
                }
                else
                    Log($"ok      {lesson.Label,-34} {kind,-4} {freq,7:0.00} ({source}): {best.n.Ident} {best.n.Name} ({best.n.Kind}, type {best.n.Type}, dme {(best.n.HasDme ? 1 : 0)}, gs {(best.n.HasGs ? 1 : 0)}) at {best.km:0} km");
            }
        Log("RESULT navdata (active/script radios without a station, by level): " +
            (missing.Count == 0 ? "none" : string.Join(", ", missing.Select(m => $"{m.Key} {m.Value}"))));

        Section("Runway polygons of the scripts vs MSFS runways");
        foreach (var lesson in spec)
            for (var i = 0; i < lesson.Polygons.Count; i++)
                Log($"{lesson.Label} polygon {i + 1}: {DescribePolygon(lesson.Polygons[i])}");

        Section("Ground starts vs MSFS runways");
        foreach (var lesson in spec.Where(l => l.OnGround))
            Log($"{lesson.Label}: {DescribeStart(lesson.Lat, lesson.Lon)}");

        Section("Air starts: nearest airport and distance (sanity check of the position)");
        foreach (var lesson in spec.Where(l => !l.OnGround))
        {
            var apt = airports.Select(a => (a, km: Km(lesson.Lat, lesson.Lon, a.Lat, a.Lon))).OrderBy(x => x.km).FirstOrDefault();
            Log($"{lesson.Label}: {lesson.Alt:0} ft, nearest airport {apt.a?.Ident ?? "none"} at {apt.km:0.0} km");
        }

        Section("Named points of the scripts (constants and DistanceTo/BearingTo literals) vs MSFS");
        foreach (var lesson in spec)
            foreach (var (name, lat, lon) in lesson.Points)
                Log($"{lesson.Label} {name} ({lat:0.00000}, {lon:0.00000}): {DescribePoint(lat, lon, airports)}");

        Section("Latitude/longitude boundaries of the scripts vs the nearest MSFS runway");
        foreach (var lesson in spec)
            foreach (var (axis, op, value, variable) in lesson.Boundaries)
            {
                var rwy = _runways.Select(r => (r, km: Places(lesson).Min(p => Km(p.Lat, p.Lon, r.Lat, r.Lon)))).OrderBy(x => x.km).FirstOrDefault().r;
                if (rwy is null) { Log($"{lesson.Label} {variable} {op} {value}: no MSFS runway loaded nearby"); continue; }
                var metres = axis == "lat" ? (value - rwy.Lat) * 111_320 : (value - rwy.Lon) * 111_320 * Math.Cos(rwy.Lat * Math.PI / 180);
                var dir = axis == "lat" ? (metres >= 0 ? "north" : "south") : (metres >= 0 ? "east" : "west");
                Log($"{lesson.Label} {variable} {op} {value}: line {Math.Abs(metres):0} m {dir} of the center of {rwy.Airport} {rwy.Name}");
            }

        Section("Marker beacons (outer/middle/inner) used by the lessons");
        Log("SimConnect facilities do not list marker beacons: what can be checked here is the ILS and the waypoints near it (FSX outer markers are often also waypoints, e.g. NOLLA, PARKK, RITTS). Marker reception itself is checked in flight (MARKER BEACON STATE, lesson log 'mkr').");
        foreach (var lesson in spec.Where(l => l.UsesMarkers))
            foreach (var (freq, kind, _) in lesson.Radios.Where(r => r.Kind == "ILS"))
            {
                var ils = _navaids.Where(n => n.Kind == "ILS" && Math.Abs(n.FreqMhzOrKhz - freq) < 0.006)
                                  .OrderBy(n => Places(lesson).Min(p => Km(p.Lat, p.Lon, n.Lat, n.Lon))).FirstOrDefault();
                if (ils is null) { Log($"{lesson.Label} ILS {freq:0.00}: not found"); continue; }
                var rwy = _runways.FirstOrDefault(r => r.IlsPrimary == ils.Ident || r.IlsSecondary == ils.Ident);
                var wpts = _waypoints.Select(w => (w, km: Km(ils.Lat, ils.Lon, w.Lat, w.Lon))).Where(x => x.km < 20).OrderBy(x => x.km)
                                     .Select(x => $"{x.w.Ident} {x.km:0.0} km").Take(10);
                Log($"{lesson.Label} ILS {freq:0.00} {ils.Ident} (dme {(ils.HasDme ? 1 : 0)}) runway {rwy?.Airport} {rwy?.Name}; waypoints within 20 km: {string.Join(", ", wpts)}");
            }
    }

    // ---------------------------------------------------------------- ground starts vs taxiways

    private sealed record TaxiPath(string Airport, int Type, double Width, double Lat1, double Lon1, double Lat2, double Lon2);
    private sealed record Parking(string Airport, int Number, double Heading, double Radius, double Lat, double Lon);

    private static string TaxiPathType(int type) => type switch
    {
        1 => "TAXI", 2 => "RUNWAY", 3 => "PARKING", 4 => "PATH", 5 => "CLOSED", 6 => "VEHICLE", 7 => "ROAD", 8 => "PAINTEDLINE", _ => $"type {type}",
    };

    /// <summary>
    /// For every ground start (as the installer places it: Bremerton shifted to the MSFS runway) and for the aircraft's
    /// current position: the nearest MSFS taxiway centerlines and parking spot, with distance and direction, so that a
    /// start placed on the grass can be moved onto the taxiway (Student 5, 18/11: "on the grass left of the taxiway").
    /// </summary>
    private async Task ProbeGround(List<LessonSpec> spec)
    {
        var points = new List<(string Label, double Lat, double Lon, double? Heading)>();
        var lat = await Read("PLANE LATITUDE", "degrees");
        var lon = await Read("PLANE LONGITUDE", "degrees");
        var hdg = await Read("PLANE HEADING DEGREES TRUE", "degrees");
        if (lat is not null && lon is not null) points.Add(("current aircraft position", lat.Value, lon.Value, hdg));
        foreach (var l in spec.Where(l => l.OnGround))
        {
            var (la, lo, label) = (l.Lat, l.Lon, l.Label);
            if (RodMachado.FsxAssets.Patches.SceneryCorrections.NearKpwt(la, lo))
            {
                la += RodMachado.FsxAssets.Patches.SceneryCorrections.KpwtShiftLat;
                lo += RodMachado.FsxAssets.Patches.SceneryCorrections.KpwtShiftLon;
                label += " (Bremerton shift applied, as installed)";
            }
            if (RodMachado.FsxAssets.Patches.StartCorrections.Place(l.Id) is { } place)
            {
                (la, lo) = place;
                label += " (moved onto the MSFS taxiway, as installed)";
            }
            points.Add((label, la, lo, null));
        }

        // airports near the points (RequestAllFacilities does not answer in MSFS 2024: the facility list does)
        var airports = _bubble.Where(f => f.Kind == "APT").Select(f => (f.Ident, f.Region, f.Lat, f.Lon)).ToList();
        if (airports.Count == 0)
        {
            var request = _nextFacilityRequest++;
            _client.Call(h => SimConnectNative.SimConnect_RequestFacilitiesList_EX1(h, 0, request), "RequestFacilitiesList_EX1(airports)");
            await Task.Delay(5000);
            airports = _bubble.Where(f => f.Kind == "APT").Select(f => (f.Ident, f.Region, f.Lat, f.Lon)).ToList();
        }
        var wanted = airports.Where(a => points.Any(p => Km(p.Lat, p.Lon, a.Lat, a.Lon) < 4)).ToList();
        Log($"{points.Count} positions, {wanted.Count} airports within 4 km: {string.Join(", ", wanted.Select(a => a.Ident))}");

        Define(TaxiDefinition, "OPEN AIRPORT", "ICAO", "LATITUDE", "LONGITUDE",
            "OPEN RUNWAY", "LATITUDE", "LONGITUDE", "HEADING", "LENGTH", "WIDTH",
            "PRIMARY_NUMBER", "PRIMARY_DESIGNATOR", "SECONDARY_NUMBER", "SECONDARY_DESIGNATOR", "CLOSE RUNWAY",
            "OPEN TAXI_POINT", "TYPE", "ORIENTATION", "BIAS_X", "BIAS_Z", "CLOSE TAXI_POINT",
            "OPEN TAXI_PARKING", "TYPE", "NAME", "NUMBER", "HEADING", "RADIUS", "BIAS_X", "BIAS_Z", "CLOSE TAXI_PARKING",
            "OPEN TAXI_PATH", "TYPE", "WIDTH", "START", "END", "CLOSE TAXI_PATH",
            "CLOSE AIRPORT");

        var paths = new List<TaxiPath>();
        var parkings = new List<Parking>();
        var runways = new List<Runway>();
        foreach (var a in wanted)
        {
            string icao = a.Ident;
            double refLat = a.Lat, refLon = a.Lon;
            var taxiPoints = new List<(double X, double Z)>();
            var parkingBias = new List<(double X, double Z, int Number, double Heading, double Radius)>();
            var rawPaths = new List<(int Type, double Width, int Start, int End)>();
            var airportRunways = new List<Runway>();
            foreach (var (type, d) in await RequestData(TaxiDefinition, a.Ident, a.Region, 0))
            {
                switch (type)
                {
                    case 0 when d.Length >= 24: icao = Ansi(d, 0, 8); refLat = BitConverter.ToDouble(d, 8); refLon = BitConverter.ToDouble(d, 16); break;
                    case 1 when d.Length >= 44:
                        airportRunways.Add(new Runway(icao, $"{RunwayId(BitConverter.ToInt32(d, 28), BitConverter.ToInt32(d, 32))}/{RunwayId(BitConverter.ToInt32(d, 36), BitConverter.ToInt32(d, 40))}",
                            BitConverter.ToDouble(d, 0), BitConverter.ToDouble(d, 8), BitConverter.ToSingle(d, 16), BitConverter.ToSingle(d, 20), BitConverter.ToSingle(d, 24), "", "", "", ""));
                        break;
                    case 14 when d.Length >= 16: taxiPoints.Add((BitConverter.ToSingle(d, 8), BitConverter.ToSingle(d, 12))); break;
                    case 15 when d.Length >= 28:
                        parkingBias.Add((BitConverter.ToSingle(d, 20), BitConverter.ToSingle(d, 24), BitConverter.ToInt32(d, 8), BitConverter.ToSingle(d, 12), BitConverter.ToSingle(d, 16)));
                        break;
                    case 16 when d.Length >= 16: rawPaths.Add((BitConverter.ToInt32(d, 0), BitConverter.ToSingle(d, 4), BitConverter.ToInt32(d, 8), BitConverter.ToInt32(d, 12))); break;
                }
            }
            runways.AddRange(airportRunways);
            // BIAS_X / BIAS_Z: metres from the airport reference point. Pick the axis convention that puts the RUNWAY
            // taxi paths on the runway centerlines (the documentation does not give the signs).
            var conventions = new (string Name, Func<double, double, (double East, double North)> Map)[]
            {
                ("X east, Z north", (x, z) => (x, z)), ("X east, Z south", (x, z) => (x, -z)),
                ("X north, Z east", (x, z) => (z, x)), ("X west, Z north", (x, z) => (-x, z)),
            };
            (double Lat, double Lon) ToLatLon((double East, double North) m) =>
                (refLat + m.North / 111_320.0, refLon + m.East / (111_320.0 * Math.Cos(refLat * Math.PI / 180)));
            double Score(Func<double, double, (double, double)> map)
            {
                var errors = rawPaths.Where(p => p.Type == 2)
                    .SelectMany(p => new[] { p.Start, p.End }).Where(i => i >= 0 && i < taxiPoints.Count)
                    .Select(i => ToLatLon(map(taxiPoints[i].X, taxiPoints[i].Z)))
                    .Select(q => airportRunways.Count == 0 ? 0 : airportRunways.Min(r => DistanceToRunwayAxis(r, q.Lat, q.Lon)))
                    .ToList();
                return errors.Count == 0 ? double.NaN : errors.Average();
            }
            var scored = conventions.Select(c => (c.Name, c.Map, Error: Score(c.Map))).ToList();
            var best = scored.Where(c => !double.IsNaN(c.Error)).OrderBy(c => c.Error).FirstOrDefault();
            if (best.Name is null) best = scored[0];
            Log($"{icao}: {taxiPoints.Count} taxi points, {rawPaths.Count} taxi paths, {parkingBias.Count} parking spots, {airportRunways.Count} runways; " +
                $"bias convention {best.Name} (runway paths {(double.IsNaN(best.Error) ? "n/a" : $"{best.Error:0.0} m")} from the runway axes; " +
                string.Join(", ", scored.Select(c => $"{c.Name} {(double.IsNaN(c.Error) ? "n/a" : $"{c.Error:0}")}")) + ")");
            foreach (var (type, width, start, end) in rawPaths)
            {
                var endIsParking = type == 3;
                if (start < 0 || start >= taxiPoints.Count) continue;
                (double X, double Z) e;
                if (endIsParking) { if (end < 0 || end >= parkingBias.Count) continue; e = (parkingBias[end].X, parkingBias[end].Z); }
                else { if (end < 0 || end >= taxiPoints.Count) continue; e = taxiPoints[end]; }
                var p1 = ToLatLon(best.Map(taxiPoints[start].X, taxiPoints[start].Z));
                var p2 = ToLatLon(best.Map(e.X, e.Z));
                paths.Add(new TaxiPath(icao, type, width, p1.Lat, p1.Lon, p2.Lat, p2.Lon));
            }
            foreach (var pk in parkingBias)
            {
                var q = ToLatLon(best.Map(pk.X, pk.Z));
                parkings.Add(new Parking(icao, pk.Number, pk.Heading, pk.Radius, q.Lat, q.Lon));
            }
        }

        Section("Positions vs the nearest taxiway centerlines (lat/lon of the closest centerline point)");
        foreach (var (label, la, lo, heading) in points)
        {
            Log($"{label}: {la:0.000000}, {lo:0.000000}{(heading is { } h ? $", true heading {h:0}" : "")}");
            var near = paths.Where(p => p.Type != 2)
                .Select(p => (p, c: ClosestOnSegment(la, lo, p)))
                .OrderBy(x => x.c.Metres).Take(4).ToList();
            foreach (var (p, c) in near)
            {
                var segHdg = Bearing(p.Lat1, p.Lon1, p.Lat2, p.Lon2);
                var inside = c.Metres <= p.Width / 2;
                Log($"   {TaxiPathType(p.Type),-8} {p.Airport} width {p.Width,4:0} m, centerline {c.Metres,5:0} m away towards {Bearing(la, lo, c.Lat, c.Lon),3:0}° " +
                    $"(segment heading {segHdg:0}/{(segHdg + 180) % 360:0}), {(inside ? "ON the pavement" : "off the pavement")}; closest point {c.Lat:0.000000}, {c.Lon:0.000000}");
            }
            var rwy = runways.Select(r => (r, m: DistanceToRunwayAxis(r, la, lo))).OrderBy(x => x.m).FirstOrDefault();
            if (rwy.r is not null) Log($"   runway  {rwy.r.Airport} {rwy.r.Name} axis {rwy.m:0} m away (half width {rwy.r.Width / 2:0} m)");
            var pk = parkings.Select(x => (x, m: Km(la, lo, x.Lat, x.Lon) * 1000)).OrderBy(x => x.m).FirstOrDefault();
            if (pk.x is not null) Log($"   parking {pk.x.Airport} #{pk.x.Number} {pk.m:0} m away, heading {pk.x.Heading:0}, radius {pk.x.Radius:0} m, at {pk.x.Lat:0.000000}, {pk.x.Lon:0.000000}");
            if (near.Count == 0) Log("   no taxiway data near this position");
        }
    }

    private static (double Metres, double Lat, double Lon) ClosestOnSegment(double lat, double lon, TaxiPath p)
    {
        var k = 111_320.0;
        var c = Math.Cos(lat * Math.PI / 180);
        double X(double lo) => (lo - lon) * k * c;
        double Y(double la) => (la - lat) * k;
        var (ax, ay, bx, by) = (X(p.Lon1), Y(p.Lat1), X(p.Lon2), Y(p.Lat2));
        var (dx, dy) = (bx - ax, by - ay);
        var len2 = dx * dx + dy * dy;
        var t = len2 == 0 ? 0 : Math.Clamp(-(ax * dx + ay * dy) / len2, 0, 1);
        var (qx, qy) = (ax + t * dx, ay + t * dy);
        return (Math.Sqrt(qx * qx + qy * qy), lat + qy / k, lon + qx / (k * c));
    }

    /// <summary>Distance in metres from a point to a runway's centerline (the whole length).</summary>
    private static double DistanceToRunwayAxis(Runway r, double lat, double lon)
    {
        var corners = RunwayCorners(r);
        var end1 = ((corners[0].Lat + corners[1].Lat) / 2, (corners[0].Lon + corners[1].Lon) / 2);
        var end2 = ((corners[2].Lat + corners[3].Lat) / 2, (corners[2].Lon + corners[3].Lon) / 2);
        return ClosestOnSegment(lat, lon, new TaxiPath(r.Airport, 2, r.Width, end1.Item1, end1.Item2, end2.Item1, end2.Item2)).Metres;
    }

    private string DescribePoint(double lat, double lon, List<Minimal> airports)
    {
        string Nearest<T>(IEnumerable<T> items, Func<T, (double Lat, double Lon)> pos, Func<T, string> name)
        {
            var best = items.Select(i => (i, m: Km(lat, lon, pos(i).Lat, pos(i).Lon) * 1000)).OrderBy(x => x.m).FirstOrDefault();
            return best.i is null ? "none" : $"{name(best.i)} {best.m:0} m";
        }
        var ends = _runways.SelectMany(r =>
        {
            var c = RunwayCorners(r);
            var names = r.Name.Split('/');
            // runway ends: midpoints of the two short sides (corners 0-1 at +length/2, 2-3 at -length/2)
            return new[]
            {
                (Name: $"{r.Airport} {names.ElementAtOrDefault(1)} end (far end of {names[0]})", Lat: (c[0].Lat + c[1].Lat) / 2, Lon: (c[0].Lon + c[1].Lon) / 2),
                (Name: $"{r.Airport} {names[0]} end (far end of {names.ElementAtOrDefault(1)})", Lat: (c[2].Lat + c[3].Lat) / 2, Lon: (c[2].Lon + c[3].Lon) / 2),
            };
        });
        return $"airport {Nearest(airports, a => (a.Lat, a.Lon), a => a.Ident)}; navaid {Nearest(_navaids, n => (n.Lat, n.Lon), n => $"{n.Kind} {n.Ident}")}; " +
               $"waypoint {Nearest(_waypoints, w => (w.Lat, w.Lon), w => w.Ident)}; runway end {Nearest(ends, e => (e.Lat, e.Lon), e => e.Name)}; " +
               $"runway center {Nearest(_runways, r => (r.Lat, r.Lon), r => $"{r.Airport} {r.Name}")}";
    }

    private async Task LoadVor(string ident, string region)
    {
        foreach (var (type, d) in await RequestData(VorDefinition, ident, region, (byte)'V'))
            // VOR: lat 0, lon 8, frequency 16, type 20, is_nav 24, is_dme 28, has_gs 32, name 36 (64)
            if (type == 19 && d.Length >= 100)
            {
                var vorType = BitConverter.ToInt32(d, 20);
                var hasGs = BitConverter.ToInt32(d, 32) != 0;
                var mhz = BitConverter.ToUInt32(d, 16) / 1_000_000.0;
                var kind = hasGs || (mhz < 112 && (int)Math.Round(mhz * 10) % 2 == 1) ? "ILS" : "VOR";
                _navaids.Add(new Navaid(kind, ident, region, Ansi(d, 36, 64), BitConverter.ToDouble(d, 0), BitConverter.ToDouble(d, 8),
                    mhz, vorType, hasGs, BitConverter.ToInt32(d, 28) != 0));
            }
    }

    // ---------------------------------------------------------------- navaid geometry (19/11/2026)

    // One facility definition per field: the packed layout of several FLOAT32/FLOAT64 fields is not documented well
    // enough, and a field MSFS does not know only loses its own row.
    private static readonly (string Field, char Kind)[] VorGeometryFields =
    [
        ("VOR_LATITUDE", 'd'), ("VOR_LONGITUDE", 'd'), ("MAGVAR", 'f'), ("LOCALIZER", 'f'), ("LOC_WIDTH", 'f'), ("GLIDE_SLOPE", 'f'),
        ("LOC_LATITUDE", 'd'), ("LOC_LONGITUDE", 'd'), ("GS_LATITUDE", 'd'), ("GS_LONGITUDE", 'd'), ("IS_TRUE_REFERENCED", 'i'), ("TYPE", 'i'),
    ];
    private static readonly (string Field, char Kind)[] NdbGeometryFields = [("LATITUDE", 'd'), ("LONGITUDE", 'd'), ("MAGVAR", 'f')];
    private static readonly string[] AirportGeometryFields = ["LATITUDE", "LONGITUDE", "ALTITUDE"];
    private const uint GeometryDefinitionBase = 950;
    private bool _geometryDefined;

    private sealed record FsxNavaid(string Kind, string Ident, string Region, string Airport, string Name, double Lat, double Lon, double Freq,
        double Declination, double? LocHeadingTrue, double? LocWidth, double? GsPitch, double? GsLat, double? GsLon, double AltM);

    private static List<FsxNavaid> LoadFsxNavaids()
    {
        using var stream = typeof(CompatibilityProbe).Assembly.GetManifestResourceStream("Compat.fsx-navaids.json");
        if (stream is null) return new();
        using var doc = JsonDocument.Parse(stream);
        double? Opt(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
        string Txt(JsonElement e, string n) => e.TryGetProperty(n, out var v) ? v.GetString() ?? "" : "";
        return doc.RootElement.EnumerateArray().Select(e =>
        {
            // FSX BGL magvar: degrees, 340 = 20 E (west positive, 0..360)
            var mv = Opt(e, "magvar") ?? 0;
            var decl = mv > 180 ? 360 - mv : -mv;
            return new FsxNavaid(Txt(e, "kind"), Txt(e, "ident"), Txt(e, "region"), Txt(e, "airport"), Txt(e, "name"), e.GetProperty("lat").GetDouble(),
                e.GetProperty("lon").GetDouble(), Opt(e, "freq") ?? 0, decl, Opt(e, "loc_heading"), Opt(e, "loc_width"), Opt(e, "gs_pitch"),
                Opt(e, "gs_lat"), Opt(e, "gs_lon"), Opt(e, "alt_m") ?? 0);
        }).ToList();
    }

    private async Task<Dictionary<string, double>> GeometryOf(FsxNavaid n)
    {
        var fields = n.Kind == "NDB" ? NdbGeometryFields : VorGeometryFields;
        var offset = n.Kind == "NDB" ? 100u : 0u;
        var dataType = n.Kind == "NDB" ? 20u : 19u;
        var regions = new[] { n.Region, "K1", "CY", "K2", "" }.Distinct();
        foreach (var region in regions)
        {
            var values = new Dictionary<string, double>();
            for (var i = 0; i < fields.Length; i++)
            {
                var (field, kind) = fields[i];
                foreach (var (type, d) in await RequestData(GeometryDefinitionBase + offset + (uint)i, n.Ident, region, (byte)(n.Kind == "NDB" ? 'N' : 'V')))
                {
                    if (type != dataType) continue;
                    if (kind == 'd' && d.Length >= 8) values[field] = BitConverter.ToDouble(d, 0);
                    else if (kind == 'f' && d.Length >= 4) values[field] = BitConverter.ToSingle(d, 0);
                    else if (kind == 'i' && d.Length >= 4) values[field] = BitConverter.ToInt32(d, 0);
                }
                if (i == 0 && values.Count == 0) break;   // not found with this region
            }
            if (values.Count > 0) { values["_region"] = region.Length; return values; }
        }
        return new();
    }

    private async Task ProbeNavGeometry(List<LessonSpec> spec)
    {
        if (!_geometryDefined)
        {
            for (var i = 0; i < VorGeometryFields.Length; i++) Define(GeometryDefinitionBase + (uint)i, "OPEN VOR", VorGeometryFields[i].Field, "CLOSE VOR");
            for (var i = 0; i < NdbGeometryFields.Length; i++) Define(GeometryDefinitionBase + 100 + (uint)i, "OPEN NDB", NdbGeometryFields[i].Field, "CLOSE NDB");
            for (var i = 0; i < AirportGeometryFields.Length; i++) Define(GeometryDefinitionBase + 200 + (uint)i, "OPEN AIRPORT", AirportGeometryFields[i], "CLOSE AIRPORT");
            _geometryDefined = true;
        }
        var fsx = LoadFsxNavaids();
        Log($"FSX navaids (msfs/compat/fsx-navaids.json, from the user's FSX BGLs): {fsx.Count}");
        // the navaids the lessons tune (active/standby radios of the FLT and frequencies in the scripts), nearest one per lesson
        var used = new Dictionary<FsxNavaid, List<string>>();
        foreach (var lesson in spec)
            foreach (var (freq, kind, source) in lesson.Radios.Where(r => r.Kind != "COM"))
            {
                var best = fsx.Where(f => kind == "NDB" ? f.Kind == "NDB" && Math.Abs(f.Freq - freq) < 0.6 : f.Kind is "VOR" or "ILS" && Math.Abs(f.Freq - freq) < 0.006)
                              .Select(f => (f, km: Places(lesson).Min(p => Km(p.Lat, p.Lon, f.Lat, f.Lon)))).Where(x => x.km < 120)
                              .OrderBy(x => x.km).FirstOrDefault();
                if (best.f is null) continue;
                if (!used.TryGetValue(best.f, out var list)) used[best.f] = list = new();
                if (!list.Contains(lesson.Label)) list.Add(lesson.Label);
            }
        Log($"{used.Count} FSX navaids tuned by the lessons");
        Log("Declination: east positive. FSX localizer headings are true. MSFS LOCALIZER is shown raw and as true (raw + MAGVAR when not true-referenced).");
        foreach (var (n, lessons) in used.OrderBy(u => u.Key.Kind).ThenBy(u => u.Key.Ident))
        {
            var g = await GeometryOf(n);
            var who = string.Join(", ", lessons.Take(6)) + (lessons.Count > 6 ? $" +{lessons.Count - 6}" : "");
            if (g.Count == 0)
            {
                Log($"MISSING {n.Kind,-3} {n.Ident,-5} {n.Freq,7:0.00} {n.Name}: not found in MSFS by ident (regions tried {n.Region}/K1/CY/K2/none). Lessons: {who}");
                continue;
            }
            double lat = g.GetValueOrDefault(n.Kind == "NDB" ? "LATITUDE" : "VOR_LATITUDE"), lon = g.GetValueOrDefault(n.Kind == "NDB" ? "LONGITUDE" : "VOR_LONGITUDE");
            var posM = Km(n.Lat, n.Lon, lat, lon) * 1000;
            var notes = new List<string>();
            var line = $"{n.Kind,-3} {n.Ident,-5} {n.Freq,7:0.00} pos {posM,5:0} m";
            // MSFS facility MAGVAR uses the FSX convention (compat geo 19/11: 344.8 = 15.2 E, 0..360 west positive),
            // and LOCALIZER is the magnetic course with that station declination: true = LOCALIZER - MAGVAR
            double Decl(double raw) => raw > 180 ? 360 - raw : -raw;
            if (g.TryGetValue("MAGVAR", out var mv))
            {
                var msfsDecl = Decl(mv);
                line += $"  decl FSX {n.Declination,5:0.0} MSFS {msfsDecl,5:0.0} (raw {mv,5:0.0}, diff {msfsDecl - n.Declination,+5:0.0})";
                if (n.Kind == "VOR" && Math.Abs(msfsDecl - n.Declination) >= 0.5)
                    notes.Add($"VOR declination differs by {msfsDecl - n.Declination:+0.0;-0.0}: the radials are rotated by that much (OBS settings of the scripts point elsewhere)");
            }
            if (n.LocHeadingTrue is { } locF && g.TryGetValue("LOCALIZER", out var loc))
            {
                var trueRef = g.GetValueOrDefault("IS_TRUE_REFERENCED") != 0;
                var msfsTrue = trueRef ? loc : (loc + Decl(g.GetValueOrDefault("MAGVAR")) + 360) % 360;
                var diff = ((msfsTrue - locF + 540) % 360) - 180;
                line += $"  LOC FSX {locF,6:0.00}T MSFS {msfsTrue,6:0.00}T (raw {loc,6:0.00}{(trueRef ? " true" : " mag")}) diff {diff,+5:0.00}";
                if (Math.Abs(diff) >= 0.5) notes.Add($"localizer course differs by {diff:+0.00;-0.00}");
            }
            if (n.LocWidth is { } wF && g.TryGetValue("LOC_WIDTH", out var w)) line += $" width {wF:0.0}/{w:0.0}";
            if (n.GsPitch is { } gsF && g.TryGetValue("GLIDE_SLOPE", out var gs))
            {
                line += $"  GS {gsF:0.00}/{gs:0.00} deg";
                if (Math.Abs(gs - gsF) >= 0.1) notes.Add($"glide slope angle {gsF:0.00} -> {gs:0.00}");
                if (n.GsLat is { } gla && n.GsLon is { } glo && g.TryGetValue("GS_LATITUDE", out var gla2) && g.TryGetValue("GS_LONGITUDE", out var glo2))
                {
                    var gsM = Km(gla, glo, gla2, glo2) * 1000;
                    line += $" at {gsM:0} m";
                    if (gsM > 150) notes.Add($"glide slope antenna moved {gsM:0} m (touchdown point)");
                }
            }
            if (posM > 150) notes.Add($"station moved {posM:0} m");
            Log($"{(notes.Count > 0 ? "DIFF   " : "ok     ")} {line}  [{n.Name}{(n.Airport.Length > 0 ? " " + n.Airport : "")}] lessons: {who}");
            foreach (var note in notes) Log($"           -> {note}");
        }

        // Airport elevations: altitudes in the scripts are MSL (pattern altitude, "descend to 1,500 feet"), checked
        // against the field elevation FSX had
        Section("Airport reference points and elevations FSX vs MSFS (airports within 15 km of a lesson place)");
        var places = spec.SelectMany(l => Places(l).Select(p => (l.Label, p.Lat, p.Lon))).ToList();
        foreach (var a in fsx.Where(f => f.Kind == "APT"))
        {
            var lessons = places.Where(p => Km(p.Lat, p.Lon, a.Lat, a.Lon) < 15).Select(p => p.Label).Distinct().ToList();
            if (lessons.Count == 0) continue;
            var values = new Dictionary<string, double>();
            for (var i = 0; i < AirportGeometryFields.Length; i++)
                foreach (var (type, d) in await RequestData(GeometryDefinitionBase + 200 + (uint)i, a.Ident, "", 0))
                    if (type == 0 && d.Length >= 8) values[AirportGeometryFields[i]] = BitConverter.ToDouble(d, 0);
            var who = string.Join(", ", lessons.Take(5)) + (lessons.Count > 5 ? $" +{lessons.Count - 5}" : "");
            if (!values.TryGetValue("LATITUDE", out var la) || !values.TryGetValue("LONGITUDE", out var lo))
            {
                Log($"MISSING {a.Ident,-5} not in MSFS. Lessons: {who}");
                continue;
            }
            var fsxFt = a.AltM / 0.3048;
            var msfsFt = values.GetValueOrDefault("ALTITUDE") / 0.3048;
            var dist = Km(a.Lat, a.Lon, la, lo) * 1000;
            var bad = Math.Abs(msfsFt - fsxFt) >= 30;
            Log($"{(bad ? "DIFF   " : "ok     ")} {a.Ident,-5} elevation FSX {fsxFt,6:0} ft MSFS {msfsFt,6:0} ft (diff {msfsFt - fsxFt,+5:0}), reference point {dist,5:0} m apart. Lessons: {who}");
        }
    }

    private static string RunwayId(int number, int designator)
    {
        var n = number is >= 1 and <= 36 ? number.ToString("00") : number switch { 37 => "N", 38 => "NE", 39 => "E", 40 => "SE", 41 => "S", 42 => "SW", 43 => "W", 44 => "NW", _ => "?" };
        return n + designator switch { 1 => "L", 2 => "R", 3 => "C", 4 => "W", _ => "" };
    }

    private string DescribePolygon(double[][] poly)
    {
        var cLat = poly.Average(p => p[0]);
        var cLon = poly.Average(p => p[1]);
        // long axis of the polygon: the longer of its two "diagonal-free" sides (points are in order)
        var side01 = Km(poly[0][0], poly[0][1], poly[1][0], poly[1][1]);
        var side12 = Km(poly[1][0], poly[1][1], poly[2][0], poly[2][1]);
        var (a, b) = side12 > side01 ? (poly[1], poly[2]) : (poly[0], poly[1]);
        var axis = Bearing(a[0], a[1], b[0], b[1]) % 180;
        var length = Math.Max(side01, side12) * 1000;
        var width = Math.Min(side01, side12) * 1000;
        var best = _runways.Select(r => (r, km: Km(cLat, cLon, r.Lat, r.Lon))).OrderBy(x => x.km).FirstOrDefault();
        if (best.r is null) return $"center {cLat:0.00000},{cLon:0.00000} {length:0}x{width:0} m axis {axis:0}°: NO MSFS RUNWAY LOADED NEARBY";
        var r = best.r;
        var diff = Math.Abs(((r.Heading % 180) - axis + 270) % 180 - 90);
        var corners = RunwayCorners(r);
        var inside = corners.Count(c => InPolygon(c.Lat, c.Lon, poly));
        var centerInside = InPolygon(r.Lat, r.Lon, poly);
        var verdict = centerInside && diff < 10 && inside >= 2 ? "OK" : centerInside && diff < 10 ? "PARTIAL" : "MISMATCH";
        return $"{verdict}: polygon {length:0}x{width:0} m axis {axis:0}°, nearest MSFS runway {r.Airport} {r.Name} " +
               $"({r.Length:0}x{r.Width:0} m, hdg {r.Heading:0}°) center {best.km * 1000:0} m away, heading diff {diff:0}°, " +
               $"runway center {(centerInside ? "inside" : "OUTSIDE")}, {inside}/4 runway corners inside";
    }

    private string DescribeStart(double lat, double lon)
    {
        var best = _runways.Select(r =>
        {
            var (along, cross) = AlongCross(r, lat, lon);
            return (r, along, cross);
        }).OrderBy(x => Math.Abs(x.cross) + Math.Max(0, Math.Abs(x.along) - x.r.Length / 2)).FirstOrDefault();
        if (best.r is null) return "NO MSFS RUNWAY LOADED NEARBY";
        var onRunway = Math.Abs(best.cross) <= best.r.Width / 2 && Math.Abs(best.along) <= best.r.Length / 2;
        return $"{(onRunway ? "ON RUNWAY" : "off runway")} {best.r.Airport} {best.r.Name}: {best.cross:0} m from the centerline, " +
               $"{best.along:0} m from the runway center along it (runway {best.r.Length:0}x{best.r.Width:0} m)";
    }

    // ---------------------------------------------------------------- aircraft

    private readonly ConcurrentQueue<(string Title, string Livery)> _aircraftTitles = new();
    private readonly TaskCompletionSource<bool> _aircraftDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>FSX lesson aircraft -> words that identify the MSFS 2024 equivalent in an aircraft title.</summary>
    private static readonly Dictionary<string, string[]> AircraftKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Cessna Skyhawk 172SP"] = ["172"],
        ["Beech Baron 58"] = ["Baron", "G58"],
        ["Boeing 737-800"] = ["737"],
    };

    private async Task ProbeAircraft(List<LessonSpec> spec)
    {
        var request = _nextRequest++;
        _client.Call(h => SimConnectNative.SimConnect_EnumerateSimObjectsAndLiveries(h, request, 2), "EnumerateSimObjectsAndLiveries(aircraft)");
        await Task.WhenAny(_aircraftDone.Task, Task.Delay(15000));
        var titles = _aircraftTitles.Select(t => t.Title).Where(t => t.Length > 0).Distinct().OrderBy(t => t).ToList();
        Log($"{titles.Count} aircraft titles installed ({_aircraftTitles.Count} with liveries){(_aircraftDone.Task.IsCompleted ? "" : " - list not complete after 15 s")}");
        foreach (var group in spec.GroupBy(l => l.Aircraft).OrderBy(g => g.Key))
        {
            var keys = AircraftKeywords.TryGetValue(group.Key, out var k) ? k : group.Key.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 2).ToArray();
            var hits = titles.Where(t => keys.Any(key => t.Contains(key, StringComparison.OrdinalIgnoreCase))).ToList();
            var used = string.Join(", ", group.GroupBy(l => l.Level).Select(g => $"{g.Key} {g.Count()}"));
            Log($"{(hits.Count > 0 ? "ok     " : "MISSING")} FSX \"{group.Key}\" ({used}): {(hits.Count > 0 ? string.Join(" | ", hits.Take(12)) : "no installed aircraft matches " + string.Join("/", keys))}");
        }
        Log("All installed aircraft titles:");
        foreach (var t in titles) Log($"  {t}");
    }

    // ---------------------------------------------------------------- features

    /// <summary>
    /// Script member (Type.Member, lower case) -> MSFS SimVars it reads and events it sends. "engine" means the
    /// member is handled by the instructor itself (no sim feature). Members not listed are reported as unmapped.
    /// </summary>
    private static readonly Dictionary<string, (string[] SimVars, string[] Events)> FeatureMap = new()
    {
        ["aircraft.absoluteaglaltitude"] = (["PLANE ALT ABOVE GROUND"], []),
        ["aircraft.bank"] = (["PLANE BANK DEGREES"], []),
        ["aircraft.heading"] = (["PLANE HEADING DEGREES TRUE", "PLANE HEADING DEGREES MAGNETIC"], []),
        ["aircraft.indicatedairspeed"] = (["AIRSPEED INDICATED"], []),
        ["aircraft.numengines"] = (["NUMBER OF ENGINES"], []),
        ["aircraft.onground"] = (["SIM ON GROUND"], []),
        ["aircraft.pitch"] = (["PLANE PITCH DEGREES"], []),
        ["aircraft.pressurealtitude"] = (["INDICATED ALTITUDE", "PRESSURE ALTITUDE"], []),
        ["aircraft.track"] = (["GPS GROUND TRUE TRACK"], []),
        ["aircraft.verticalspeed"] = (["VERTICAL SPEED"], []),
        ["aircraft.aicontroller"] = ([], []),
        ["autopilot.master"] = (["AUTOPILOT MASTER"], ["AUTOPILOT_ON", "AUTOPILOT_OFF"]),
        ["autopilot.heading"] = (["AUTOPILOT HEADING LOCK DIR"], ["HEADING_BUG_SET"]),
        ["autopilot.headinghold"] = (["AUTOPILOT HEADING LOCK"], ["AP_HDG_HOLD_ON", "AP_HDG_HOLD_OFF"]),
        ["autopilot.altitude"] = (["AUTOPILOT ALTITUDE LOCK VAR"], ["AP_ALT_VAR_SET_ENGLISH"]),
        ["autopilot.altitudehold"] = (["AUTOPILOT ALTITUDE LOCK"], ["AP_ALT_HOLD_ON", "AP_ALT_HOLD_OFF"]),
        ["autopilot.verticalspeed"] = (["AUTOPILOT VERTICAL HOLD VAR"], ["AP_VS_VAR_SET_ENGLISH", "AP_VS_ON", "AP_VS_OFF"]),
        ["autopilot.wingleveler"] = (["AUTOPILOT WING LEVELER"], ["AP_WING_LEVELER_ON", "AP_WING_LEVELER_OFF"]),
        ["autopilot.attitudehold"] = (["AUTOPILOT ATTITUDE HOLD"], ["AP_ATT_HOLD_ON", "AP_ATT_HOLD_OFF"]),
        ["autopilot.navhold"] = (["AUTOPILOT NAV1 LOCK"], ["AP_NAV1_HOLD_ON", "AP_NAV1_HOLD_OFF"]),
        ["autopilot.approachhold"] = (["AUTOPILOT APPROACH HOLD"], ["AP_APR_HOLD_ON", "AP_APR_HOLD_OFF"]),
        ["autopilot.glideslopehold"] = (["AUTOPILOT GLIDESLOPE HOLD"], ["AP_APR_HOLD_ON"]),
        ["autopilot.airspeedhold"] = (["AUTOPILOT AIRSPEED HOLD"], ["AP_AIRSPEED_ON", "AP_AIRSPEED_OFF"]),
        ["autopilot.airspeed"] = (["AUTOPILOT AIRSPEED HOLD VAR"], ["AP_SPD_VAR_SET"]),
        ["autopilot.armautothrottle"] = (["AUTOPILOT THROTTLE ARM"], ["AUTO_THROTTLE_ARM"]),
        ["autopilot.autobrake"] = (["AUTO BRAKE SWITCH CB"], ["SET_AUTOBRAKE_CONTROL", "INCREASE_AUTOBRAKE_CONTROL", "DECREASE_AUTOBRAKE_CONTROL"]),
        ["autopilot.flightdirectoron"] = (["AUTOPILOT FLIGHT DIRECTOR ACTIVE"], ["TOGGLE_FLIGHT_DIRECTOR"]),
        ["cockpit.elevatortrim"] = (["ELEVATOR TRIM PCT"], ["ELEVATOR_TRIM_SET"]),
        ["cockpit.flapshandlepos"] = (["FLAPS HANDLE INDEX"], []),
        ["cockpit.landinggearhandlepos"] = (["GEAR HANDLE POSITION", "GEAR POSITION:0"], []),
        ["cockpit.landinglightson"] = (["LIGHT LANDING"], []),
        ["cockpit.parkingbrakeon"] = (["BRAKE PARKING POSITION"], []),
        ["cockpit.marker"] = (["MARKER BEACON STATE"], []),
        ["engine.rpm"] = (["GENERAL ENG RPM:1", "GENERAL ENG RPM:2"], []),
        ["engine.manifoldpressure"] = (["RECIP ENG MANIFOLD PRESSURE:1", "RECIP ENG MANIFOLD PRESSURE:2"], []),
        ["engine.n1"] = (["TURB ENG N1:1", "TURB ENG N1:2"], []),
        ["enginecontroller.throttle"] = (["GENERAL ENG THROTTLE LEVER POSITION:1", "GENERAL ENG THROTTLE LEVER POSITION:2"], ["THROTTLE1_SET", "THROTTLE2_SET"]),
        ["enginecontroller.mixture"] = (["GENERAL ENG MIXTURE LEVER POSITION:1", "GENERAL ENG MIXTURE LEVER POSITION:2"], ["MIXTURE1_SET", "MIXTURE2_SET"]),
        ["enginecontroller.prop"] = (["GENERAL ENG PROPELLER LEVER POSITION:1", "GENERAL ENG PROPELLER LEVER POSITION:2"], ["PROP_PITCH1_SET", "PROP_PITCH2_SET"]),
        ["enginecontroller.cowlflaps"] = (["RECIP ENG COWL FLAP POSITION:1", "RECIP ENG COWL FLAP POSITION:2"], ["COWLFLAP1_SET", "COWLFLAP2_SET"]),
        ["vorradio.frequency"] = (["NAV ACTIVE FREQUENCY:1", "NAV ACTIVE FREQUENCY:2"], ["NAV1_RADIO_SET_HZ", "NAV2_RADIO_SET_HZ"]),
        ["vorradio.standbyfrequency"] = (["NAV STANDBY FREQUENCY:1", "NAV STANDBY FREQUENCY:2"], ["NAV1_STBY_SET_HZ", "NAV2_STBY_SET_HZ", "NAV1_RADIO_SWAP"]),
        ["vorradio.obs"] = (["NAV OBS:1", "NAV OBS:2"], ["VOR1_SET", "VOR2_SET"]),
        ["vorradio.tofrom"] = (["NAV TOFROM:1", "NAV TOFROM:2"], []),
        ["vorradio.coursedeviation"] = (["NAV RADIAL ERROR:1", "NAV RADIAL ERROR:2"], []),
        ["vorradio.gsdeviation"] = (["NAV GLIDE SLOPE ERROR:1"], []),
        ["vorradio.dmedistance"] = (["NAV DME:1", "NAV DME:2", "NAV HAS DME:1"], []),
        ["adfradio.frequency"] = (["ADF ACTIVE FREQUENCY:1"], ["ADF_ACTIVE_SET", "ADF_COMPLETE_SET"]),
        ["adfradio.bearing"] = (["ADF RADIAL:1"], []),
        ["comradio.frequency"] = (["COM ACTIVE FREQUENCY:1"], ["COM_RADIO_SET_HZ"]),
        ["transponder.transpondercode"] = (["TRANSPONDER CODE:1"], ["XPNDR_SET"]),
        ["position.latitude"] = (["PLANE LATITUDE"], []),
        ["position.longitude"] = (["PLANE LONGITUDE"], []),
        ["position.magneticvariation"] = (["MAGVAR"], []),
        ["flight.elapsedtime"] = (["ABSOLUTE TIME"], []),
    };

    /// <summary>MSFS-only things the lessons depend on, or that change how a FSX lesson behaves ("viceversa").</summary>
    private static readonly (string SimVar, string Unit, string Why)[] MsfsOnly =
    [
        ("L:AS530_CDI_Source_1", "number", "GNS 530 CDI source (VLOC/GPS): FSX lessons expect NAV1 on VLOC"),
        ("L:AS430_CDI_Source_1", "number", "GNS 430 CDI source"),
        ("GPS DRIVES NAV1", "bool", "GPS/NAV switch of the classic panels"),
        ("CRASH SEQUENCE", "enum", "crash detection (on_Crash event)"),
        ("REALISM", "percent", "flight model realism"),
        ("REALISM CRASH DETECTION", "bool", "crash detection on/off in the assistance options"),
        ("REALISM CRASH WITH OTHERS", "bool", "crash with other aircraft"),
        ("AUTO COORDINATION", "bool", "auto-rudder: rudder lessons (crosswind, slips) behave differently"),
        ("SIMULATION RATE", "number", "sim rate: lesson timers use the sim clock"),
        ("IS SLEW ACTIVE", "bool", "slew mode"),
        ("LIGHT TAXI", "bool", "Ctrl+[ substitute (taxi light switch)"),
        ("PITOT HEAT", "bool", "Ctrl+] substitute (pitot heat switch)"),
        ("TITLE", "", "loaded aircraft"),
    ];

    /// <summary>The unit a SimVar is read in (a wrong unit can make a known SimVar look missing).</summary>
    private static string UnitOf(string name)
    {
        var n = name.ToUpperInvariant();
        if (n.StartsWith("L:") || n == "CRASH SEQUENCE") return "number";
        if (n.EndsWith(" LOCK") || n.EndsWith(" HOLD") || n.Contains(" LOCK:") || n.Contains(" HOLD:")) return "bool";
        if (n.Contains("ADF") && n.Contains("FREQUENCY")) return "kHz";
        if (n.Contains("FREQUENCY")) return "MHz";
        if (n.Contains("DME") && !n.Contains("HAS")) return "nautical miles";
        if (n.Contains("AIRSPEED") && !n.Contains("HOLD") || n.EndsWith("HOLD VAR") && n.Contains("AIRSPEED")) return "knots";
        if (n.Contains("VERTICAL SPEED") || n.Contains("VERTICAL HOLD VAR")) return "feet per minute";
        if (n.Contains("ALTITUDE") || n.Contains("ALT ABOVE GROUND") || n.Contains("LOCK VAR") && n.Contains("ALT")) return "feet";
        if (n.Contains("RPM")) return "rpm";
        if (n.Contains("MANIFOLD")) return "inHg";
        if (n.Contains("PCT") || n.Contains("LEVER POSITION") || n.Contains("COWL FLAP") || n.Contains("N1") || n.StartsWith("REALISM") && !n.Contains("CRASH")) return "percent";
        if (n.Contains("DEGREES") || n.Contains("HEADING") || n.Contains("OBS") || n.Contains("RADIAL") || n.Contains("MAGVAR") ||
            n.Contains("LATITUDE") || n.Contains("LONGITUDE") || n.Contains("TRACK") || n.Contains("GLIDE SLOPE ERROR")) return "degrees";
        if (n.Contains("ABSOLUTE TIME")) return "seconds";
        if (n.Contains("LOCK") || n.Contains("HOLD") || n.Contains("ACTIVE") || n.Contains("ARM") || n.Contains("MASTER") || n.Contains("GROUND") ||
            n.Contains("LIGHT") || n.Contains("HEAT") || n.Contains("PARKING") || n.Contains("HAS") || n.Contains("HANDLE POSITION") ||
            n.Contains("LEVELER") || n.Contains("CRASH") || n.Contains("COORDINATION") || n.Contains("SLEW") || n.Contains("DRIVES")) return "bool";
        return "number";
    }

    private async Task ProbeFeatures(List<LessonSpec> spec)
    {
        var simVarOk = new Dictionary<string, bool>();
        var eventOk = new Dictionary<string, bool>();
        async Task<bool> SimVar(string name)
        {
            if (simVarOk.TryGetValue(name, out var ok)) return ok;
            var v = await Read(name, UnitOf(name));
            return simVarOk[name] = v is not null;
        }
        async Task<bool> Event(string name)
        {
            if (eventOk.TryGetValue(name, out var ok)) return ok;
            var before = _exceptions.Count;
            var id = _nextEvent++;
            _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, id, name), $"Map {name}");
            await Task.Delay(250);
            return eventOk[name] = _exceptions.Count == before;   // only mapped, never sent: no side effects
        }

        Log($"Loaded aircraft: '{await ReadString("TITLE")}'. SimVars that depend on the aircraft (engine 2, autothrottle, autobrake...) may read 0 on the C172: 'MISSING' means the sim does not know the name at all.");
        var members = spec.SelectMany(l => l.Members.Select(m => (Member: m.ToLowerInvariant(), Lesson: l))).GroupBy(x => x.Member).OrderBy(g => g.Key);
        var problems = 0;
        foreach (var g in members)
        {
            var levels = string.Join(",", g.Select(x => x.Lesson.Level).Distinct());
            var ported = g.Any(x => x.Lesson.Ported);
            if (!FeatureMap.TryGetValue(g.Key, out var map))
            {
                Log($"engine  {g.Key,-34} [{levels}] handled by the instructor (sound, text, gauge highlight, flight, world, objects, position maths)");
                continue;
            }
            if (map.SimVars.Length + map.Events.Length == 0)
            {
                problems++;
                Log($"NO MSFS {g.Key,-34} [{levels}] no MSFS equivalent known: needs a replacement in the instructor{(ported ? "" : " (lesson not ported yet)")}");
                continue;
            }
            var bad = new List<string>();
            foreach (var v in map.SimVars) if (!await SimVar(v)) bad.Add("simvar " + v);
            foreach (var e in map.Events) if (!await Event(e)) bad.Add("event " + e);
            if (bad.Count > 0) problems++;
            Log($"{(bad.Count == 0 ? "ok     " : "MISSING")} {g.Key,-34} [{levels}] {(bad.Count == 0 ? string.Join(", ", map.SimVars.Concat(map.Events)) : string.Join(", ", bad))}");
        }
        Log($"RESULT features: {problems} script members without a working MSFS SimVar/event");

        Section("MSFS 2024 specific (things FSX did not have, or that change lesson behaviour)");
        foreach (var (name, unit, why) in MsfsOnly)
        {
            if (name == "TITLE") { Log($"string  {name,-28} '{await ReadString(name)}' <- {why}"); continue; }
            var v = await Read(name, unit);
            Log($"{(v is null ? "MISSING" : "ok     ")} {name,-28} {F(v),10} <- {why}");
        }
    }

    // ---------------------------------------------------------------- 3. radios

    private static uint Bcd(uint value)
    {
        uint result = 0;
        for (var shift = 0; value > 0; shift += 4, value /= 10) result |= (value % 10) << shift;
        return result;
    }

    private Action<double>? _adfSet;

    private async Task ProbeRadios()
    {
        var com = await Read("COM ACTIVE FREQUENCY:1", "MHz");
        var nav1 = await Read("NAV ACTIVE FREQUENCY:1", "MHz");
        var nav2 = await Read("NAV ACTIVE FREQUENCY:2", "MHz");
        var obs = await Read("NAV OBS:1", "degrees");
        var adf = await Read("ADF ACTIVE FREQUENCY:1", "kHz");
        var xpdr = await Read("TRANSPONDER CODE:1", "number");
        Log($"Initial (from the activity FLT): COM1 {F(com)} NAV1 {F(nav1)} NAV2 {F(nav2)} OBS1 {F(obs)} ADF {F(adf)} XPDR {F(xpdr)}");

        async Task Check(string what, string simVar, string unit, double expected, double tolerance, Action set)
        {
            set();
            await Task.Delay(800);
            var v = await Read(simVar, unit);
            Log($"{(v is not null && Math.Abs(v.Value - expected) <= tolerance ? "ok     " : "FAILED ")} {what}: expected {expected}, read {F(v)}");
        }

        await Check("COM1 126.950 (KRNT ATIS, Private 5)", "COM ACTIVE FREQUENCY:1", "MHz", 126.95, 0.003, () => Send("COM_RADIO_SET_HZ", 126_950_000));
        await Check("NAV1 116.80 (SEA)", "NAV ACTIVE FREQUENCY:1", "MHz", 116.8, 0.003, () => Send("NAV1_RADIO_SET_HZ", 116_800_000));
        await Check("NAV2 113.90", "NAV ACTIVE FREQUENCY:2", "MHz", 113.9, 0.003, () => Send("NAV2_RADIO_SET_HZ", 113_900_000));
        await Check("OBS1 338", "NAV OBS:1", "degrees", 338, 0.5, () => Send("VOR1_SET", 338));
        await Check("Transponder 1200", "TRANSPONDER CODE:1", "number", 1200, 0.1, () => Send("XPNDR_SET", Bcd(1200)));

        _adfSet = null;
        foreach (var (name, value, how) in new[]
                 {
                     ("ADF_COMPLETE_SET", Bcd(362_0000), "BCD of Hz x10"),
                     ("ADF_COMPLETE_SET", Bcd(362_000), "BCD of Hz"),
                     ("ADF_ACTIVE_SET", Bcd(362_0000), "BCD of Hz x10"),
                     ("ADF_ACTIVE_SET", 362_000u, "Hz"),
                 })
        {
            Send(name, value);
            await Task.Delay(800);
            var v = await Read("ADF ACTIVE FREQUENCY:1", "kHz");
            var ok = v is not null && Math.Abs(v.Value - 362) < 0.6;
            Log($"{(ok ? "ok     " : "no     ")} ADF 362 via {name} ({how}): read {F(v)} kHz");
            if (ok)
            {
                var (n, h) = (name, how);
                _adfSet = khz => Send(n, h switch
                {
                    "BCD of Hz x10" => Bcd((uint)Math.Round(khz * 10000)),
                    "BCD of Hz" => Bcd((uint)Math.Round(khz * 1000)),
                    _ => (uint)Math.Round(khz * 1000),
                });
                break;
            }
        }
        Log(_adfSet is not null ? "RESULT ADF: can be set" : "RESULT ADF: COULD NOT BE SET");

        // Restore the activity radios
        if (com is not null) Send("COM_RADIO_SET_HZ", (uint)Math.Round(com.Value * 1_000_000));
        if (nav1 is not null) Send("NAV1_RADIO_SET_HZ", (uint)Math.Round(nav1.Value * 1_000_000));
        if (nav2 is not null) Send("NAV2_RADIO_SET_HZ", (uint)Math.Round(nav2.Value * 1_000_000));
        if (obs is not null) Send("VOR1_SET", (uint)Math.Round(obs.Value));
        if (xpdr is not null) Send("XPNDR_SET", Bcd((uint)xpdr.Value));
        if (adf is not null) _adfSet?.Invoke(adf.Value);
    }

    // ---------------------------------------------------------------- 4. reception

    private async Task ProbeReception(List<LessonSpec> spec)
    {
        var nav1 = await Read("NAV ACTIVE FREQUENCY:1", "MHz");
        var adf = await Read("ADF ACTIVE FREQUENCY:1", "kHz");
        var lat = await Read("PLANE LATITUDE", "degrees");
        var lon = await Read("PLANE LONGITUDE", "degrees");
        var alt = await Read("PLANE ALTITUDE", "feet");
        Log($"Position {F(lat, "0.0000")}, {F(lon, "0.0000")} at {F(alt, "0")} ft. Out-of-range stations are normal here; this checks that the sim tunes and identifies them.");

        foreach (var freq in spec.SelectMany(l => l.Radios).Where(r => r.Kind is "VOR" or "ILS").Select(r => r.Freq).Distinct().OrderBy(f => f))
        {
            Send("NAV1_RADIO_SET_HZ", (uint)Math.Round(freq * 1_000_000));
            await Task.Delay(2500);
            var has = await Read("NAV HAS NAV:1", "bool");
            var dme = await Read("NAV DME:1", "nautical miles");
            var loc = await Read("NAV HAS LOCALIZER:1", "bool");
            var gs = await Read("NAV HAS GLIDE SLOPE:1", "bool");
            var ident = await ReadString("NAV IDENT:1");
            Log($"NAV1 {freq,7:0.00}: signal {F(has)} ident '{ident}' DME {F(dme, "0.0")} nm localizer {F(loc)} glideslope {F(gs)}");
        }
        foreach (var freq in spec.SelectMany(l => l.Radios).Where(r => r.Kind == "NDB").Select(r => r.Freq).Distinct().OrderBy(f => f))
        {
            if (_adfSet is null) { Log("ADF reception skipped: the ADF could not be set"); break; }
            _adfSet(freq);
            await Task.Delay(2500);
            var set = await Read("ADF ACTIVE FREQUENCY:1", "kHz");
            var signal = await Read("ADF SIGNAL:1", "number");
            var radial = await Read("ADF RADIAL:1", "degrees");
            var ident = await ReadString("ADF IDENT:1");
            Log($"ADF {freq,6:0.0} (set {F(set)}): signal {F(signal)} ident '{ident}' bearing {F(radial, "0")}");
        }
        if (nav1 is not null) Send("NAV1_RADIO_SET_HZ", (uint)Math.Round(nav1.Value * 1_000_000));
        if (adf is not null) _adfSet?.Invoke(adf.Value);
    }

    // ---------------------------------------------------------------- 5. autopilot

    private static readonly (string Mode, string On, string Off, string Var, string UsedBy)[] ApModes =
    [
        ("HDG", "AP_HDG_HOLD_ON", "AP_HDG_HOLD_OFF", "AUTOPILOT HEADING LOCK", "most lessons"),
        ("ALT", "AP_ALT_HOLD_ON", "AP_ALT_HOLD_OFF", "AUTOPILOT ALTITUDE LOCK", "most lessons"),
        ("VS", "AP_VS_ON", "AP_VS_OFF", "AUTOPILOT VERTICAL HOLD", "Student 3, Private 5"),
        ("WING LEVELER", "AP_WING_LEVELER_ON", "AP_WING_LEVELER_OFF", "AUTOPILOT WING LEVELER", "Student 2, 4, Private 2"),
        ("ATTITUDE HOLD", "AP_ATT_HOLD_ON", "AP_ATT_HOLD_OFF", "AUTOPILOT ATTITUDE HOLD", "Student 1, 6a, 6b"),
        ("AIRSPEED HOLD", "AP_AIRSPEED_ON", "AP_AIRSPEED_OFF", "AUTOPILOT AIRSPEED HOLD", "Student 3"),
        ("NAV", "AP_NAV1_HOLD_ON", "AP_NAV1_HOLD_OFF", "AUTOPILOT NAV1 LOCK", "Student 6b, Instrument checkride"),
        ("APPROACH", "AP_APR_HOLD_ON", "AP_APR_HOLD_OFF", "AUTOPILOT APPROACH HOLD", "Student 6b"),
        ("GLIDESLOPE", "AP_APR_HOLD_ON", "AP_APR_HOLD_OFF", "AUTOPILOT GLIDESLOPE HOLD", "Student 6a, 6b"),
    ];

    private async Task ProbeAutopilot()
    {
        var onGround = await Read("SIM ON GROUND", "bool");
        if (onGround is null || onGround.Value != 0)
        {
            Log("SKIPPED: run the probe in flight (Private Lesson 1 starts in the air).");
            return;
        }
        var initial = new Dictionary<string, double?>();
        foreach (var m in ApModes) initial[m.Var] = await Read(m.Var, "bool");
        var master = await Read("AUTOPILOT MASTER", "bool");
        Log($"Initial: master {F(master)}, " + string.Join(", ", ApModes.Select(m => $"{m.Mode} {F(initial[m.Var])}")));

        Send("AUTOPILOT_ON");
        await Task.Delay(1500);
        var nav1Before = await Read("NAV ACTIVE FREQUENCY:1", "MHz");
        foreach (var m in ApModes)
        {
            // NAV/APR arm only with a station: SEA VOR 116.8 for NAV, Bremerton ILS 111.1 (IPWT) for APR/GS
            if (m.Mode == "NAV") { Send("NAV1_RADIO_SET_HZ", 116_800_000); await Task.Delay(2500); }
            if (m.Mode == "APPROACH") { Send("NAV1_RADIO_SET_HZ", 111_100_000); await Task.Delay(2500); }
            var signal = m.Mode is "NAV" or "APPROACH" or "GLIDESLOPE" ? $", NAV1 signal {F(await Read("NAV HAS NAV:1", "bool"))} loc {F(await Read("NAV HAS LOCALIZER:1", "bool"))}" : "";
            var pitch0 = await Read("PLANE PITCH DEGREES", "degrees");
            var ias0 = await Read("AIRSPEED INDICATED", "knots");
            Send(m.On);
            await Task.Delay(3000);
            var state = await Read(m.Var, "bool");
            var pitch1 = await Read("PLANE PITCH DEGREES", "degrees");
            var ias1 = await Read("AIRSPEED INDICATED", "knots");
            var m1 = await Read("AUTOPILOT MASTER", "bool");
            Log($"{(state == 1 ? "ok     " : "NOT ON ")} {m.Mode,-14} ({m.On}) -> {m.Var} = {F(state)}, master {F(m1)}, " +
                $"pitch {F(-pitch0, "0.0")}->{F(-pitch1, "0.0")}°, IAS {F(ias0, "0")}->{F(ias1, "0")} kt{signal}   [{m.UsedBy}]");
            Send(m.Off);
            await Task.Delay(1000);
        }

        if (nav1Before is not null) Send("NAV1_RADIO_SET_HZ", (uint)Math.Round(nav1Before.Value * 1_000_000));
        // Restore: lessons start with KAP140 in HDG + ALT
        foreach (var m in ApModes.Where(m => initial[m.Var] == 1).DistinctBy(m => m.On)) Send(m.On);
        Send(master == 1 ? "AUTOPILOT_ON" : "AUTOPILOT_OFF");
        Log("Autopilot restored to its initial modes.");
    }

    // ---------------------------------------------------------------- 6. text

    private async Task ProbeText()
    {
        const uint printWhite = 0x0101, scrollYellow = 5;
        foreach (var (type, label) in new[] { (printWhite, "PRINT_WHITE"), (scrollYellow, "SCROLL_YELLOW") })
        {
            var text = $"Rod Machado test {label}: Decrease speed to 75 knots.";
            var bytes = Encoding.ASCII.GetBytes(text + "\0");
            var eventId = _nextEvent++;
            _client.Call(h => SimConnectNative.SimConnect_Text(h, type, 10f, eventId, (uint)bytes.Length, bytes), "SimConnect_Text");
            Log($"Sent SimConnect_Text {label} for 10 s: \"{text}\"");
            var answer = _ask($"Did you see the text \"{text}\" in MSFS? (y/n, add a note if you want)");
            Log($"USER ({label} visible?): {answer}");
        }
        await Task.CompletedTask;
    }

    // ---------------------------------------------------------------- 7. keys

    private static readonly (string Key, string Definition)[] KeyDefinitions =
    [
        ("Ctrl+[", "Ctrl+["),
        ("Ctrl+[", "Ctrl+VK_OEM_4"),
        ("Ctrl+[", "VK_LCONTROL+VK_OEM_4"),
        ("Ctrl+[", "VK_CONTROL+VK_OEM_4"),
        ("Ctrl+]", "Ctrl+]"),
        ("Ctrl+]", "Ctrl+VK_OEM_6"),
        ("Ctrl+]", "VK_LCONTROL+VK_OEM_6"),
        ("Ctrl+]", "VK_CONTROL+VK_OEM_6"),
        ("F12 (API check)", "VK_F12"),
        ("F12 (API check)", "F12"),
        ("Shift+K (API check)", "Shift+K"),
    ];

    private async Task ProbeKeys()
    {
        foreach (var (key, definition) in KeyDefinitions)
        {
            var eventId = _nextEvent++;
            _keyNames[eventId] = $"{key} as \"{definition}\"";
            var before = _exceptions.Count;
            try
            {
                _client.Call(h => SimConnectNative.SimConnect_MapInputEventToClientEvent_EX1(h, InputGroup, definition, eventId, 0, SimConnectNative.Unused, 0, 0), $"MapInput({definition})");
            }
            catch (Exception ex) { Log($"map {definition}: {ex.Message}"); }
            await Task.Delay(300);
            Log($"mapped {key} as \"{definition}\"{(_exceptions.Count > before ? $" -> exception {_exceptions.Last()}" : "")}");
        }
        _client.Call(h => SimConnectNative.SimConnect_SetInputGroupPriority(h, InputGroup, SimConnectNative.GroupPriorityHighest), "SetInputGroupPriority");
        _client.Call(h => SimConnectNative.SimConnect_SetInputGroupState(h, InputGroup, 1), "SetInputGroupState");

        var start = DateTime.Now;
        _ask("Go back to MSFS (in the cockpit), press Ctrl+[ once, Ctrl+] once, F12 once and Shift+K once (2 s apart), then come back here and press Enter.");
        var received = _keyEvents.Where(e => e.When >= start).ToList();
        if (received.Count == 0) Log("RESULT keys: NO key event received");
        foreach (var e in received) Log($"received {_keyNames[e.EventId]} at {e.When:HH:mm:ss}");
        foreach (var key in new[] { "Ctrl+[", "Ctrl+]", "F12", "Shift+K" })
            Log($"RESULT {key}: {(received.Any(e => _keyNames[e.EventId].StartsWith(key)) ? "works" : "NOT received")}");
        _client.Call(h => SimConnectNative.SimConnect_SetInputGroupState(h, InputGroup, 0), "SetInputGroupState off");
    }

    // ---------------------------------------------------------------- 8. result

    private async Task ProbeResult()
    {
        foreach (var (value, what) in new[] { (1, "Goal COMPLETED (GoalResolutionAction)"), (2, "Goal FAILED (GoalResolutionAction)") })
        {
            _sim.PulseLVar("RML_RESULT", value);
            Log($"L:RML_RESULT = {value}: {what}");
            await Task.Delay(3000);
            Log($"USER ({what}): {_ask($"{what}: what did MSFS show? (describe, or 'nothing')")}");
        }
        // 18/11: EndMissionAction removed the compass and then froze the MSFS graphics (window had to be closed):
        // the lessons never use it; the test stays only on request.
        var end = _ask("Last test: end the activity with EndMissionAction? Known result (18/11): the compass disappears and the MSFS graphics freeze, answer n unless you want to repeat it. (y/n)");
        if (end?.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase) == true)
        {
            _sim.PulseLVar("RML_RESULT", 3);
            Log("L:RML_RESULT = 3: EndMissionAction");
            await Task.Delay(5000);
            Log($"USER (EndMissionAction): {_ask("What happened? (describe)")}");
        }
        else Log("EndMissionAction not tested");
    }

    // ---------------------------------------------------------------- geometry

    private static double Km(double lat1, double lon1, double lat2, double lon2)
    {
        const double r = 6371.0;
        var dLat = (lat2 - lat1) * Math.PI / 180;
        var dLon = (lon2 - lon1) * Math.PI / 180;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * r * Math.Asin(Math.Sqrt(a));
    }

    private static double Bearing(double lat1, double lon1, double lat2, double lon2)
    {
        var y = Math.Sin((lon2 - lon1) * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180);
        var x = Math.Cos(lat1 * Math.PI / 180) * Math.Sin(lat2 * Math.PI / 180) -
                Math.Sin(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Cos((lon2 - lon1) * Math.PI / 180);
        return (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
    }

    /// <summary>Position relative to the runway: metres along the runway heading and across it, from its center.</summary>
    private static (double Along, double Cross) AlongCross(Runway r, double lat, double lon)
    {
        var north = (lat - r.Lat) * 111_320;
        var east = (lon - r.Lon) * 111_320 * Math.Cos(r.Lat * Math.PI / 180);
        var h = r.Heading * Math.PI / 180;
        return (north * Math.Cos(h) + east * Math.Sin(h), -north * Math.Sin(h) + east * Math.Cos(h));
    }

    private static List<(double Lat, double Lon)> RunwayCorners(Runway r)
    {
        var h = r.Heading * Math.PI / 180;
        var list = new List<(double, double)>();
        foreach (var (a, c) in new[] { (1, 1), (1, -1), (-1, -1), (-1, 1) })
        {
            var along = a * r.Length / 2;
            var cross = c * r.Width / 2;
            var north = along * Math.Cos(h) - cross * Math.Sin(h);
            var east = along * Math.Sin(h) + cross * Math.Cos(h);
            list.Add((r.Lat + north / 111_320, r.Lon + east / (111_320 * Math.Cos(r.Lat * Math.PI / 180))));
        }
        return list;
    }

    private static bool InPolygon(double lat, double lon, double[][] poly)
    {
        var inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if ((poly[i][0] > lat) != (poly[j][0] > lat) &&
                lon < (poly[j][1] - poly[i][1]) * (lat - poly[i][0]) / (poly[j][0] - poly[i][0]) + poly[i][1])
                inside = !inside;
        return inside;
    }
}
