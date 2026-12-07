using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// The FSX "EFIS hoops" ([EFIS] Active=True, Type=Hoops, Mode=ILS in the lesson flight: Student 6a): yellow rings along
/// the ILS glide path. FSX drew them in its engine; MSFS has nothing similar, so the installer adds our own SimObject
/// "RML Hoop" (msfs/hoops) and the instructor places one every <see cref="SpacingM"/> metres with SimConnect, from the
/// glide slope antenna outwards, on the localizer centreline, at the glide slope height.
/// </summary>
public sealed class EfisHoops : IDisposable
{
    public const string Title = "RML Hoop";
    public const double SpacingM = 300;          // FSX "Density=Thin" looked about this (screenshot 19/11/2026)
    public const double FirstM = 450, LastM = 11_000;   // from 150 m the first ring (radius 10 m) touched the ground
    private const uint Definition = 70, PoseDefinition = 71, GroundDefinition = 72, FirstRequest = 7000;
    /// <summary>A hoop whose centre is lower than this above the ground is taken away: near the ground MSFS pushes it out
    /// of the terrain or the obstacles at every frame and the pinned hoop "bounced" very fast (Student 6a, 20/11: the two
    /// closest to the runway). The ring has a radius of 10 m.</summary>
    public const double MinGroundClearanceFeet = 140;
    private const uint EventFreezeLatLon = 7101, EventFreezeAltitude = 7102, EventFreezeAttitude = 7103;
    private const int PoseBytes = 9 * 8;
    private const int PinIntervalMs = 200;
    private const uint AssignedObjectIdRecv = 12;  // SIMCONNECT_RECV_ID_ASSIGNED_OBJECT_ID

    private readonly SimConnectClient _client;
    private readonly Action<string> _log;
    private readonly ConcurrentDictionary<uint, uint> _objects = new();          // request -> object id
    private readonly ConcurrentDictionary<uint, Hoop> _wanted = new();          // request -> where it must stay
    private readonly ConcurrentDictionary<uint, (TaskCompletionSource<byte[]> Done, int Bytes)> _reads = new();
    private readonly Timer _pinTimer;
    private bool _poseDefined;
    private int _checks;
    private uint _nextRequest = FirstRequest;
    private bool _defined;
    private bool? _useEx1;

    public EfisHoops(SimConnectClient client, Action<string> log)
    {
        _client = client;
        _log = log;
        _client.MessageReceived += OnMessage;
        _client.DataReceived += OnData;
        _pinTimer = new Timer(_ => PinAll(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public int Count => _objects.Count;

    /// <summary>Where the hoop messages go while a lesson runs (its log), instead of the console.</summary>
    public Action<string>? LogTo { get; set; }

    private void L(string line) => (LogTo ?? _log)(line);

    // ------------------------------------------------------------------ geometry (no SimConnect, unit tested)

    public readonly record struct Hoop(double Lat, double Lon, double AltFeet, double HeadingTrue, double DistanceM);

    /// <summary>
    /// Hoops on the approach: the centreline passes through the localizer antenna with the given true course (direction
    /// of the landing); the glide path starts at the glide slope antenna projected on the centreline.
    /// </summary>
    public static List<Hoop> Path(double locLat, double locLon, double gsLat, double gsLon, double gsAltM, double courseTrue,
                                  double gsAngle, double spacingM = SpacingM, double firstM = FirstM, double lastM = LastM)
    {
        const double R = 6_371_000;
        var lat0 = locLat * Math.PI / 180;
        (double E, double N) Local(double lat, double lon) =>
            ((lon - locLon) * Math.PI / 180 * R * Math.Cos(lat0), (lat - locLat) * Math.PI / 180 * R);
        (double Lat, double Lon) World(double e, double n) =>
            (locLat + n / R * 180 / Math.PI, locLon + e / (R * Math.Cos(lat0)) * 180 / Math.PI);
        var c = courseTrue * Math.PI / 180;
        var (ue, un) = (Math.Sin(c), Math.Cos(c));                 // landing direction
        var (ge, gn) = Local(gsLat, gsLon);
        var along = ge * ue + gn * un;                             // GS antenna abeam point, metres along the course from the LOC
        var tan = Math.Tan((gsAngle is > 1 and < 6 ? gsAngle : 3) * Math.PI / 180);
        var list = new List<Hoop>();
        for (var d = firstM; d <= lastM; d += spacingM)
        {
            var s = along - d;                                     // before the touchdown zone
            var (lat, lon) = World(s * ue, s * un);
            list.Add(new Hoop(lat, lon, (gsAltM + d * tan) / 0.3048, courseTrue, d));
        }
        return list;
    }

    /// <summary>True course from the localizer data: NAV LOCALIZER is magnetic with the station declination (NAV MAGVAR);
    /// the candidate closest to the antennas' alignment (glide slope antenna to localizer antenna, a few degrees off
    /// because the GS antenna stands beside the runway) wins.</summary>
    public static double TrueCourse(double locMagnetic, double navMagvar, double worldMagvar, double alignmentTrue)
    {
        static double N(double d) => ((d % 360) + 360) % 360;
        static double Diff(double a, double b) => Math.Abs(((a - b + 540) % 360) - 180);
        var candidates = new[] { N(locMagnetic + navMagvar), N(locMagnetic - navMagvar), N(locMagnetic + worldMagvar), N(locMagnetic) };
        return candidates.OrderBy(x => Diff(x, alignmentTrue)).First();
    }

    // ------------------------------------------------------------------ SimConnect

    private void Define()
    {
        if (_defined) return;
        _defined = true;
        void Add(string name, string? unit, SimConnectDataType type) =>
            _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, Definition, name, unit, type, 0, SimConnectNative.Unused), $"Define {name}");
        Add("NAV GS LATLONALT:1", null, SimConnectDataType.LatLonAlt);   // 3 doubles: lat, lon (deg), alt (m)
        Add("NAV VOR LATLONALT:1", null, SimConnectDataType.LatLonAlt);  // the localizer antenna for an ILS
        foreach (var (name, unit) in new[] { ("NAV LOCALIZER:1", "degrees"), ("NAV GLIDE SLOPE:1", "degrees"), ("NAV MAGVAR:1", "degrees"),
                     ("MAGVAR", "degrees"), ("NAV HAS LOCALIZER:1", "bool"), ("NAV HAS GLIDE SLOPE:1", "bool"),
                     ("PLANE LATITUDE", "degrees"), ("PLANE LONGITUDE", "degrees"), ("PLANE ALTITUDE", "feet"), ("PLANE HEADING DEGREES TRUE", "degrees") })
            Add(name, unit, SimConnectDataType.Float64);
    }

    private sealed record Snapshot(double GsLat, double GsLon, double GsAltM, double LocLat, double LocLon, double LocAltM, double Localizer,
        double GsAngle, double NavMagvar, double Magvar, bool HasLoc, bool HasGs, double Lat, double Lon, double AltFt, double HeadingTrue);

    private async Task<Snapshot?> ReadAsync()
    {
        Define();
        var request = _nextRequest++;
        var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _reads[request] = (tcs, 16 * 8);
        _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(h, request, Definition, SimConnectNative.UserAircraft, SimConnectPeriod.Once, 0, 0, 0, 0), "Read hoop data");
        var done = await Task.WhenAny(tcs.Task, Task.Delay(3000));
        _reads.TryRemove(request, out _);
        if (done != tcs.Task) return null;
        var b = tcs.Task.Result;
        double D(int i) => BitConverter.ToDouble(b, i * 8);
        return new Snapshot(D(0), D(1), D(2), D(3), D(4), D(5), D(6), D(7), D(8), D(9), D(10) != 0, D(11) != 0, D(12), D(13), D(14), D(15));
    }

    /// <summary>Test: one hoop straight ahead of the aircraft, at its altitude.</summary>
    public async Task<bool> PlaceAheadAsync(double metres)
    {
        if (await ReadAsync() is not { } s) { L("hoops: no aircraft data"); return false; }
        const double R = 6_371_000;
        var h = s.HeadingTrue * Math.PI / 180;
        var lat = s.Lat + metres * Math.Cos(h) / R * 180 / Math.PI;
        var lon = s.Lon + metres * Math.Sin(h) / (R * Math.Cos(s.Lat * Math.PI / 180)) * 180 / Math.PI;
        L($"hoops: test hoop {metres:0} m ahead at {lat:0.000000}, {lon:0.000000}, {s.AltFt:0} ft, heading {s.HeadingTrue:0} true");
        return Create(new Hoop(lat, lon, s.AltFt, s.HeadingTrue, metres));
    }

    /// <summary>Hoops along the ILS tuned on NAV1 (Student 6a). Returns how many were requested.</summary>
    public async Task<int> PlaceAlongNav1IlsAsync()
    {
        if (await ReadAsync() is not { } s) { L("hoops: no NAV1 data"); return 0; }
        L($"hoops: NAV1 loc {(s.HasLoc ? 1 : 0)} gs {(s.HasGs ? 1 : 0)} LOC antenna {s.LocLat:0.000000}, {s.LocLon:0.000000} ({s.LocAltM:0} m), " +
             $"GS antenna {s.GsLat:0.000000}, {s.GsLon:0.000000} ({s.GsAltM:0} m), localizer {s.Localizer:0.00}, GS angle {s.GsAngle:0.00}, " +
             $"NAV MAGVAR {s.NavMagvar:0.0}, MAGVAR {s.Magvar:0.0}");
        if (!s.HasLoc || !s.HasGs || Math.Abs(s.GsLat) < 0.001 || Math.Abs(s.LocLat) < 0.001)
        {
            L("hoops: NAV1 has no ILS with glide slope: no hoops");
            return 0;
        }
        var alignment = RodMachado.Lessons.Geo.BearingTrue(s.GsLat, s.GsLon, s.LocLat, s.LocLon);
        var course = TrueCourse(s.Localizer, s.NavMagvar, s.Magvar, alignment);
        L($"hoops: course {course:0.00} true (GS->LOC antennas {alignment:0.00})");
        var path = Path(s.LocLat, s.LocLon, s.GsLat, s.GsLon, s.GsAltM, course, s.GsAngle);
        var placed = path.Count(Create);
        L($"hoops: {placed} hoops requested every {SpacingM:0} m from {FirstM:0} to {LastM / 1852:0.0} nm before the glide slope antenna" +
             $" (first {path[0].Lat:0.000000}, {path[0].Lon:0.000000} {path[0].AltFeet:0} ft; last {path[^1].Lat:0.000000}, {path[^1].Lon:0.000000} {path[^1].AltFeet:0} ft)");
        return placed;
    }

    private bool Create(Hoop hoop)
    {
        var init = new SimConnectNative.InitPosition
        {
            Latitude = hoop.Lat, Longitude = hoop.Lon, Altitude = hoop.AltFeet, Pitch = 0, Bank = 0, Heading = hoop.HeadingTrue, OnGround = 0, Airspeed = 0,
        };
        var request = _nextRequest++;
        try
        {
            if (_useEx1 != false)
            {
                try
                {
                    _client.Call(h => SimConnectNative.SimConnect_AICreateSimulatedObject_EX1(h, Title, "", init, request), "AICreateSimulatedObject_EX1");
                    _useEx1 = true;
                }
                catch (EntryPointNotFoundException)
                {
                    _useEx1 = false;
                }
            }
            if (_useEx1 == false)
                _client.Call(h => SimConnectNative.SimConnect_AICreateSimulatedObject(h, Title, init, request), "AICreateSimulatedObject");
            _objects[request] = 0;
            _wanted[request] = hoop;
            return true;
        }
        catch (Exception e)
        {
            L($"hoops: create failed: {e.Message}");
            return false;
        }
    }

    /// <summary>Removes every hoop placed.</summary>
    public void Clear()
    {
        var ids = _objects.Values.Where(v => v != 0).ToList();
        var pending = _objects.Count - ids.Count;
        foreach (var id in ids)
        {
            var request = _nextRequest++;
            try { _client.Call(h => SimConnectNative.SimConnect_AIRemoveObject(h, id, request), "AIRemoveObject"); } catch { }
        }
        if (ids.Count + pending > 0) L($"hoops: {ids.Count} removed{(pending > 0 ? $", {pending} never created (no object id from MSFS)" : "")}");
        _pinTimer.Change(Timeout.Infinite, Timeout.Infinite);
        _objects.Clear();
        _wanted.Clear();
        _checks = 0;
    }

    private int _assigned;

    private void OnMessage(uint id, nint data, uint size)
    {
        if (id != AssignedObjectIdRecv || size < 20) return;
        var request = (uint)Marshal.ReadInt32(data, 12);
        var obj = (uint)Marshal.ReadInt32(data, 16);
        if (!_objects.ContainsKey(request)) return;
        _objects[request] = obj;
        var n = Interlocked.Increment(ref _assigned);
        if (n == 1) L($"hoops: MSFS created the first hoop (object id {obj})");
        // MSFS does not keep a SimObject created in the air where it was asked (test 19/11/2026: the hoops ended up
        // near the ground under the glide path). The freeze events do not stop it falling (65 ft in the first 2 s,
        // free fall): it is put back in place with zero speed every 200 ms (at most about 0.6 ft of fall in between;
        // re-placed every 2 s the low hoops visibly fell and jumped back, test 19/11 23:05).
        if (_wanted.TryGetValue(request, out var hoop))
            Task.Run(() =>
            {
                try { Freeze(obj); Pin(obj, hoop); } catch (Exception e) { L($"hoops: pin failed: {e.Message}"); }
                if (Interlocked.Increment(ref _checks) == 1) _ = CheckAsync(obj, hoop);
                _ = CheckGroundAsync(request, obj, hoop);
            });
        _pinTimer.Change(PinIntervalMs, PinIntervalMs);
    }

    private void DefinePose()
    {
        if (_poseDefined) return;
        _poseDefined = true;
        foreach (var (name, unit) in new[] { ("PLANE LATITUDE", "degrees"), ("PLANE LONGITUDE", "degrees"), ("PLANE ALTITUDE", "feet"),
                     ("PLANE HEADING DEGREES TRUE", "degrees"), ("PLANE PITCH DEGREES", "degrees"), ("PLANE BANK DEGREES", "degrees"),
                     ("VELOCITY WORLD X", "feet per second"), ("VELOCITY WORLD Y", "feet per second"), ("VELOCITY WORLD Z", "feet per second") })
            _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, PoseDefinition, name, unit, SimConnectDataType.Float64, 0, SimConnectNative.Unused), $"Define hoop {name}");
        foreach (var (id, name) in new[] { (EventFreezeLatLon, "FREEZE_LATITUDE_LONGITUDE_SET"), (EventFreezeAltitude, "FREEZE_ALTITUDE_SET"), (EventFreezeAttitude, "FREEZE_ATTITUDE_SET") })
            _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, id, name), $"Map {name}");
    }

    private void Freeze(uint obj)
    {
        DefinePose();
        foreach (var id in new[] { EventFreezeLatLon, EventFreezeAltitude, EventFreezeAttitude })
            _client.Call(h => SimConnectNative.SimConnect_TransmitClientEvent(h, obj, id, 1, SimConnectNative.GroupPriorityHighest,
                SimConnectNative.EventFlagGroupIdIsPriority), "Freeze hoop");
    }

    private void Pin(uint obj, Hoop hoop)
    {
        DefinePose();
        var bytes = new byte[PoseBytes];
        var values = new[] { hoop.Lat, hoop.Lon, hoop.AltFeet, hoop.HeadingTrue, 0.0, 0.0, 0.0, 0.0, 0.0 };
        for (var i = 0; i < values.Length; i++) BitConverter.GetBytes(values[i]).CopyTo(bytes, i * 8);
        _client.Call(h => SimConnectNative.SimConnect_SetDataOnSimObject(h, PoseDefinition, obj, 0, 0, (uint)bytes.Length, bytes), "Place hoop");
    }

    private int _pinning;

    private void PinAll()
    {
        if (!_client.IsConnected || Interlocked.Exchange(ref _pinning, 1) == 1) return;
        try
        {
            foreach (var (request, obj) in _objects)
                if (obj != 0 && _wanted.TryGetValue(request, out var hoop))
                    try { Pin(obj, hoop); } catch { }
        }
        finally { Volatile.Write(ref _pinning, 0); }
    }

    /// <summary>Takes the hoop away when it is too close to the ground (see <see cref="MinGroundClearanceFeet"/>).</summary>
    private async Task CheckGroundAsync(uint createRequest, uint obj, Hoop hoop)
    {
        try
        {
            await Task.Delay(1000);
            if (!_groundDefined)
            {
                _groundDefined = true;
                _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(h, GroundDefinition, "GROUND ALTITUDE", "feet", SimConnectDataType.Float64, 0, SimConnectNative.Unused), "Define hoop GROUND ALTITUDE");
            }
            var request = _nextRequest++;
            var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            _reads[request] = (tcs, 8);
            _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(h, request, GroundDefinition, obj, SimConnectPeriod.Once, 0, 0, 0, 0), "Read hoop ground");
            var done = await Task.WhenAny(tcs.Task, Task.Delay(3000));
            _reads.TryRemove(request, out _);
            if (done != tcs.Task) return;
            var ground = BitConverter.ToDouble(tcs.Task.Result, 0);
            if (ground <= -1000 || hoop.AltFeet - ground >= MinGroundClearanceFeet) return;
            _wanted.TryRemove(createRequest, out _);
            _objects.TryRemove(createRequest, out _);
            var remove = _nextRequest++;
            _client.Call(h => SimConnectNative.SimConnect_AIRemoveObject(h, obj, remove), "AIRemoveObject");
            L($"hoops: hoop at {hoop.DistanceM:0} m taken away: {hoop.AltFeet - ground:0} ft above the ground (ground {ground:0} ft)");
        }
        catch (Exception e) { L($"hoops: ground check failed: {e.Message}"); }
    }

    private bool _groundDefined;

    /// <summary>Log where MSFS really keeps the first hoop (after 3 and 30 s), to see whether it stays put.</summary>
    private async Task CheckAsync(uint obj, Hoop hoop)
    {
        foreach (var delay in new[] { 3000, 27000 })
        {
            await Task.Delay(delay);
            if (!_objects.Values.Contains(obj)) return;
            var request = _nextRequest++;
            var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            _reads[request] = (tcs, PoseBytes);
            try
            {
                _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(h, request, PoseDefinition, obj, SimConnectPeriod.Once, 0, 0, 0, 0), "Read hoop pose");
            }
            catch (Exception e) { L($"hoops: cannot read the hoop: {e.Message}"); _reads.TryRemove(request, out _); return; }
            var done = await Task.WhenAny(tcs.Task, Task.Delay(3000));
            _reads.TryRemove(request, out _);
            if (done != tcs.Task) { L("hoops: MSFS did not answer the hoop position request"); return; }
            var b = tcs.Task.Result;
            double D(int i) => BitConverter.ToDouble(b, i * 8);
            L($"hoops: hoop {obj} is at {D(0):0.000000}, {D(1):0.000000}, {D(2):0} ft, heading {D(3):0} (wanted {hoop.Lat:0.000000}, {hoop.Lon:0.000000}, {hoop.AltFeet:0} ft)");
        }
    }

    private void OnData(uint requestId, nint data)
    {
        if (!_reads.TryGetValue(requestId, out var read)) return;
        var bytes = new byte[read.Bytes];
        Marshal.Copy(data, bytes, 0, bytes.Length);
        read.Done.TrySetResult(bytes);
    }

    public void Dispose()
    {
        Clear();
        _pinTimer.Dispose();
        _client.MessageReceived -= OnMessage;
        _client.DataReceived -= OnData;
    }
}
