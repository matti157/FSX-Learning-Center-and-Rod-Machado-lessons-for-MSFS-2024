using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using RodMachado.Lessons;
using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// The airports, runways, VOR, NDB and ILS of MSFS 2024 around the aircraft, for the flight analysis map (20/11:
/// the map data must come from the simulator being flown, not from FSX). Same SimConnect calls as the compatibility
/// probe (16-19/11), where they were checked against FSX:
/// <list type="bullet">
/// <item>RequestFacilitiesList_EX1: the facilities of the "reality bubble" (in MSFS 2024 the whole world), messages
/// 18 airport list, 19 VOR list, 20 NDB list;</item>
/// <item>RequestFacilityData_EX1: the runways of each airport near the aircraft; the localizer and glide slope of each
/// ILS, one field per definition (MAGVAR uses the FSX convention, LOCALIZER is magnetic with it unless
/// IS_TRUE_REFERENCED).</item>
/// </list>
/// What has been read is merged into a file (%LOCALAPPDATA%\FsxLearningCenter\mapdata.json), so the saved flights have
/// their map too and the next lesson in the same area needs no new requests.
/// </summary>
public sealed class MsfsMapData : IDisposable
{
    public const double RadiusKm = 90;
    private const uint ListRequestBase = 31000, DataRequestBase = 32000;
    private const uint AirportDefinition = 1800, AirportNameDefinition = 1801, IlsDefinitionBase = 1810;

    private static readonly string[] IlsFields = ["LOCALIZER", "MAGVAR", "IS_TRUE_REFERENCED", "LOC_WIDTH", "GLIDE_SLOPE", "GS_LATITUDE", "GS_LONGITUDE", "GS_ALTITUDE"];
    private static readonly char[] IlsKinds = ['f', 'f', 'i', 'f', 'f', 'd', 'd', 'd'];

    private readonly SimConnectClient _client;
    private readonly Action<string> _log;
    private readonly string _file;
    private readonly object _lock = new();
    private MapData _data = new();
    private (double Lat, double Lon)? _loadedAround;
    private Task? _loading;
    private bool _defined;
    private uint _nextRequest = DataRequestBase;

    private sealed record Minimal(char Kind, string Ident, string Region, double Lat, double Lon, double Freq, uint Flags);

    private readonly ConcurrentDictionary<uint, List<Minimal>> _lists = new();
    private readonly ConcurrentDictionary<uint, TaskCompletionSource<bool>> _listDone = new();
    private readonly ConcurrentDictionary<uint, List<(uint Type, byte[] Data)>> _facilityData = new();
    private readonly ConcurrentDictionary<uint, TaskCompletionSource<bool>> _facilityDone = new();
    private List<Minimal>? _world;

    public MsfsMapData(SimConnectClient client, string file, Action<string> log)
    {
        _client = client;
        _file = file;
        _log = log;
        try { if (File.Exists(file)) _data = MapData.FromJson(File.ReadAllText(file)) ?? new(); }
        catch (IOException) { }
        _client.MessageReceived += OnMessage;
    }

    /// <summary>What is known so far (served to the page).</summary>
    public string Json
    {
        get { lock (_lock) return _data.ToJson(); }
    }

    /// <summary>
    /// The ICAO code of the airport at a place (within 3 nm of the airport or of one of its runways), from what has been read
    /// so far, or null. The departure and arrival of a free flight (step 5).
    /// </summary>
    public string? NearestAirport(double lat, double lon, double maxNm = 3)
    {
        lock (_lock)
        {
            string? best = null;
            var bestNm = maxNm;
            foreach (var a in _data.Airports)
            {
                var nm = Km(a.Lat, a.Lon, lat, lon) / 1.852;
                foreach (var r in a.Runways) nm = Math.Min(nm, Km(r.Lat, r.Lon, lat, lon) / 1.852);
                if (nm < bestNm) { bestNm = nm; best = a.Icao; }
            }
            return best;
        }
    }

    /// <summary>
    /// Reads the facilities around the aircraft, in the background, the first time and whenever the aircraft is more
    /// than half the radius away from the last place read.
    /// </summary>
    public void EnsureAround(double lat, double lon)
    {
        if (double.IsNaN(lat) || (lat == 0 && lon == 0)) return;
        lock (_lock)
        {
            if (_loading is { IsCompleted: false }) return;
            if (_loadedAround is { } c && Km(c.Lat, c.Lon, lat, lon) < RadiusKm / 2) return;
            _loadedAround = (lat, lon);
            _loading = Task.Run(() => LoadAsync(lat, lon));
        }
    }

    private async Task LoadAsync(double lat, double lon)
    {
        var started = DateTime.Now;
        try
        {
            var map = await ReadAroundAsync(lat, lon, RadiusKm);
            string json;
            lock (_lock)
            {
                _data = _data.Merge(map);
                json = _data.ToJson();
            }
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, json);
            _log($"map data around {lat:0.000},{lon:0.000}: {map.Navaids.Count} navaids, {map.Airports.Count} airports, " +
                 $"{map.Airports.Sum(a => a.Runways.Count)} runways in {(DateTime.Now - started).TotalSeconds:0.0} s");
        }
        catch (Exception e) when (e is InvalidOperationException or IOException)
        {
            _log($"map data not read: {e.Message}");
            lock (_lock) _loadedAround = null;
        }
    }

    /// <summary>
    /// Forgets the facility lists: MSFS gives only the facilities around the aircraft (about 150 km, chartdata 5/12: 249
    /// airports near Seattle), so after a move the lists are asked again.
    /// </summary>
    public void ForgetLists() => _world = null;

    /// <summary>
    /// The airports (runways, names), VORs, ILSs and NDBs of MSFS 2024 within <paramref name="radiusKm"/> of a point, read
    /// with SimConnect (the facility lists cover the whole world). Also used for the lesson charts (command "chartdata").
    /// </summary>
    public async Task<MapData> ReadAroundAsync(double lat, double lon, double radiusKm)
    {
        {
            Define();
            if (_world is null)
            {
                var vors = await RequestList(3);
                var ndbs = await RequestList(2);
                var airports = await RequestList(0);
                _log($"map data: MSFS lists {vors.Count} VOR/ILS, {ndbs.Count} NDB, {airports.Count} airports");
                // empty lists (in the main menu MSFS gives none, 5/12): asked again next time, not remembered
                if (vors.Count + ndbs.Count + airports.Count == 0) return new MapData();
                _world = [.. vors, .. ndbs, .. airports];
            }
            var near = _world.Where(m => Km(lat, lon, m.Lat, m.Lon) <= radiusKm).ToList();
            var map = new MapData();
            foreach (var n in near.Where(m => m.Kind == 'N'))
                map.Navaids.Add(new MapNavaid("NDB", n.Ident, n.Region, Math.Round(n.Freq / 1000.0, 1), n.Lat, n.Lon));
            foreach (var v in near.Where(m => m.Kind == 'V'))
            {
                var ils = (v.Flags & 2) != 0;
                var navaid = new MapNavaid(ils ? "ILS" : "VOR", v.Ident, v.Region, Math.Round(v.Freq / 1_000_000.0, 2), v.Lat, v.Lon) { Dme = (v.Flags & 8) != 0 };
                if (ils) navaid = await WithLocalizer(navaid);
                map.Navaids.Add(navaid);
            }
            var runwayOfIls = new Dictionary<string, string>();
            foreach (var a in near.Where(m => m.Kind == 'A'))
            {
                var airport = await ReadAirport(a, runwayOfIls);
                if (airport is not null) map.Airports.Add(airport);
            }
            for (var i = 0; i < map.Navaids.Count; i++)
                if (map.Navaids[i].Kind == "ILS" && runwayOfIls.TryGetValue(map.Navaids[i].Ident, out var runway))
                    map.Navaids[i] = map.Navaids[i] with { Runway = runway };
            return map;
        }
    }

    // ---------------------------------------------------------------- definitions and requests

    private void Define()
    {
        if (_defined) return;
        // the same airport definition as the compatibility probe, whose runway layout is known
        // (lat 0, lon 8, heading 16, length 20, width 24, numbers/designators 28-40, ILS icao/region 44-68), plus SURFACE at 76
        Add(AirportDefinition, "OPEN AIRPORT", "ICAO", "LATITUDE", "LONGITUDE", "N_RUNWAYS",
            "OPEN RUNWAY", "LATITUDE", "LONGITUDE", "HEADING", "LENGTH", "WIDTH",
            "PRIMARY_NUMBER", "PRIMARY_DESIGNATOR", "SECONDARY_NUMBER", "SECONDARY_DESIGNATOR",
            "PRIMARY_ILS_ICAO", "PRIMARY_ILS_REGION", "SECONDARY_ILS_ICAO", "SECONDARY_ILS_REGION", "SURFACE",
            "CLOSE RUNWAY", "CLOSE AIRPORT");
        Add(AirportNameDefinition, "OPEN AIRPORT", "NAME", "CLOSE AIRPORT");
        for (var i = 0; i < IlsFields.Length; i++) Add(IlsDefinitionBase + (uint)i, "OPEN VOR", IlsFields[i], "CLOSE VOR");
        _defined = true;
    }

    private void Add(uint definition, params string[] fields)
    {
        foreach (var f in fields)
            _client.Call(h => SimConnectNative.SimConnect_AddToFacilityDefinition(h, definition, f), $"AddToFacilityDefinition({f})");
    }

    private async Task<List<Minimal>> RequestList(uint type)
    {
        var request = ListRequestBase + type;
        _lists[request] = [];
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _listDone[request] = done;
        _client.Call(h => SimConnectNative.SimConnect_RequestFacilitiesList_EX1(h, type, request), "RequestFacilitiesList_EX1");
        await Task.WhenAny(done.Task, Task.Delay(15000));
        var list = _lists[request];
        lock (list) return [.. list];
    }

    private async Task<List<(uint Type, byte[] Data)>> RequestData(uint definition, string icao, string region, byte type)
    {
        var request = Interlocked.Increment(ref _nextRequest);
        if (request > DataRequestBase + 900_000) Interlocked.Exchange(ref _nextRequest, DataRequestBase);
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _facilityDone[request] = done;
        _client.Call(h => SimConnectNative.SimConnect_RequestFacilityData_EX1(h, definition, request, icao, region, type), $"RequestFacilityData({icao})");
        await Task.WhenAny(done.Task, Task.Delay(4000));
        _facilityDone.TryRemove(request, out _);
        return _facilityData.TryRemove(request, out var data) ? data : [];
    }

    private async Task<MapNavaid> WithLocalizer(MapNavaid ils)
    {
        var values = new Dictionary<string, double>();
        for (var i = 0; i < IlsFields.Length; i++)
            foreach (var (type, d) in await RequestData(IlsDefinitionBase + (uint)i, ils.Ident, ils.Region, (byte)'V'))
            {
                if (type != 19) continue;
                if (IlsKinds[i] == 'd' && d.Length >= 8) values[IlsFields[i]] = BitConverter.ToDouble(d, 0);
                else if (IlsKinds[i] == 'f' && d.Length >= 4) values[IlsFields[i]] = BitConverter.ToSingle(d, 0);
                else if (IlsKinds[i] == 'i' && d.Length >= 4) values[IlsFields[i]] = BitConverter.ToInt32(d, 0);
            }
        if (!values.TryGetValue("LOCALIZER", out var loc)) return ils;
        // MAGVAR in the FSX convention (344 = 16 E); LOCALIZER magnetic unless true-referenced (compat geo 19/11)
        var mv = values.GetValueOrDefault("MAGVAR");
        var declination = mv > 180 ? 360 - mv : -mv;
        var course = values.GetValueOrDefault("IS_TRUE_REFERENCED") != 0 ? loc : (loc + declination + 360) % 360;
        double? Opt(string f) => values.TryGetValue(f, out var v) && v != 0 ? v : null;
        return ils with
        {
            LocCourseTrue = Math.Round(course, 2), LocWidth = Opt("LOC_WIDTH") is { } w ? Math.Round(w, 2) : null,
            GsPitch = Opt("GLIDE_SLOPE") is { } g ? Math.Round(g, 2) : null,
            GsLat = Opt("GS_LATITUDE"), GsLon = Opt("GS_LONGITUDE"), GsAltM = Opt("GS_ALTITUDE"),
        };
    }

    private async Task<MapAirport?> ReadAirport(Minimal a, Dictionary<string, string> runwayOfIls)
    {
        var icao = a.Ident;
        var runways = new List<MapRunway>();
        foreach (var (type, d) in await RequestData(AirportDefinition, a.Ident, a.Region, 0))
        {
            if (type == 0 && d.Length >= 8) icao = Ansi(d, 0, 8) is { Length: > 0 } s ? s : icao;
            if (type != 1 || d.Length < 76) continue;
            var primary = RunwayId(BitConverter.ToInt32(d, 28), BitConverter.ToInt32(d, 32));
            var secondary = RunwayId(BitConverter.ToInt32(d, 36), BitConverter.ToInt32(d, 40));
            var surface = d.Length >= 80 ? BitConverter.ToInt32(d, 76) : 0;
            runways.Add(new MapRunway(primary, secondary, BitConverter.ToDouble(d, 0), BitConverter.ToDouble(d, 8),
                Math.Round(BitConverter.ToSingle(d, 20)), Math.Round(BitConverter.ToSingle(d, 24)), Math.Round(BitConverter.ToSingle(d, 16), 2),
                surface, surface == 2));
            if (Ansi(d, 44, 8) is { Length: > 0 } ilsPrimary) runwayOfIls[ilsPrimary] = primary;
            if (Ansi(d, 60, 8) is { Length: > 0 } ilsSecondary) runwayOfIls[ilsSecondary] = secondary;
        }
        if (runways.Count == 0) return null;
        string? name = null;
        foreach (var (type, d) in await RequestData(AirportNameDefinition, a.Ident, a.Region, 0))
            if (type == 0 && d.Length >= 1) name = Ansi(d, 0, Math.Min(64, d.Length));
        return new MapAirport(icao, string.IsNullOrWhiteSpace(name) ? null : name, a.Lat, a.Lon, runways);
    }

    // ---------------------------------------------------------------- messages (SimConnect pump thread)

    private void OnMessage(uint id, nint data, uint size)
    {
        switch (id)
        {
            // SIMCONNECT_RECV_AIRPORT_LIST (18), VOR_LIST (19), NDB_LIST (20): request 12, count 16, entry 20, outOf 24, then entries
            case 18 or 19 or 20:
            {
                var request = (uint)Marshal.ReadInt32(data, 12);
                if (!_lists.TryGetValue(request, out var list)) return;
                var count = Marshal.ReadInt32(data, 16);
                var entry = Marshal.ReadInt32(data, 20);
                var outOf = Marshal.ReadInt32(data, 24);
                var stride = id switch { 18 => 36, 20 => 44, _ => 80 };
                lock (list)
                    for (var i = 0; i < count; i++)
                    {
                        var p = data + 28 + i * stride;
                        var lat = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p + 12));
                        var lon = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p + 20));
                        var freq = id == 18 ? 0 : (uint)Marshal.ReadInt32(p + 40);
                        var flags = id == 19 ? (uint)Marshal.ReadInt32(p + 44) : 0;
                        list.Add(new Minimal(id switch { 18 => 'A', 20 => 'N', _ => 'V' }, Ansi(p, 9), Ansi(p + 9, 3), lat, lon, freq, flags));
                    }
                if (entry + 1 >= outOf && _listDone.TryGetValue(request, out var done)) done.TrySetResult(true);
                break;
            }
            case (uint)SimConnectRecvId.FacilityData:
            {
                var request = (uint)Marshal.ReadInt32(data, 12);
                if (!_facilityDone.ContainsKey(request)) return;
                var type = (uint)Marshal.ReadInt32(data, 24);
                var length = (int)size - 40;
                if (length <= 0) return;
                var bytes = new byte[length];
                Marshal.Copy(data + 40, bytes, 0, length);
                var list = _facilityData.GetOrAdd(request, _ => []);
                lock (list) list.Add((type, bytes));
                break;
            }
            case (uint)SimConnectRecvId.FacilityDataEnd:
            {
                var request = (uint)Marshal.ReadInt32(data, 12);
                if (_facilityDone.TryGetValue(request, out var done)) done.TrySetResult(true);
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

    private static string Ansi(byte[] d, int offset, int max)
    {
        var end = Array.IndexOf(d, (byte)0, offset, Math.Min(max, d.Length - offset));
        return Encoding.ASCII.GetString(d, offset, (end < 0 ? Math.Min(max, d.Length - offset) : end - offset)).Trim();
    }

    private static string RunwayId(int number, int designator)
    {
        var n = number is >= 1 and <= 36 ? number.ToString("00")
            : number switch { 37 => "N", 38 => "NE", 39 => "E", 40 => "SE", 41 => "S", 42 => "SW", 43 => "W", 44 => "NW", _ => "" };
        return n + designator switch { 1 => "L", 2 => "R", 3 => "C", 4 => "W", _ => "" };
    }

    private static double Km(double lat1, double lon1, double lat2, double lon2)
    {
        const double r = Math.PI / 180;
        var h = Math.Pow(Math.Sin((lat2 - lat1) * r / 2), 2) + Math.Cos(lat1 * r) * Math.Cos(lat2 * r) * Math.Pow(Math.Sin((lon2 - lon1) * r / 2), 2);
        return 12742 * Math.Asin(Math.Sqrt(h));
    }

    public void Dispose() => _client.MessageReceived -= OnMessage;
}
