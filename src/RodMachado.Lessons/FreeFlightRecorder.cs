using System.Globalization;

namespace RodMachado.Lessons;

/// <summary>
/// The free flights (step 5, 20/11 and 7/12): outside the lessons the instructor records the path as it does in a
/// lesson (a point every 2 s of simulator time: position, altitude, heading, airspeed, ground), shows it live in Flight
/// analysis and saves it when another flight is loaded or MSFS closes. A flight of 2 minutes or more is kept, also without a
/// takeoff (taxi only, an air start: 7/12); a shorter one is not.
/// </summary>
public sealed class FreeFlightRecorder(
    ILessonSim sim,
    FlightLog flights,
    LessonConsole console,
    Func<double, double, string?> nearestAirport,
    Func<string?> aircraft,
    Action<string> log,
    Action<double, double>? around = null)
{
    public const double SampleSeconds = 2, MinimumSeconds = 120, ConfirmSeconds = 2;

    private readonly List<TrackPoint> _track = [];
    private bool _active;
    private DateTime _started;
    private double _t0 = double.NaN, _lastSim = double.NaN, _lastSample = double.NaN, _offset;
    // ground state, confirmed after 2 s: a bounce is not a landing, a hop over a bump is not a takeoff
    private bool? _onGround;
    private bool _raw;
    private double _rawSince = double.NaN;
    private bool _tookOff;
    private int _landings;
    private (double Lat, double Lon)? _takeoffAt, _landedAt, _groundAt, _lastAt;
    private string? _aircraft;
    private DateTime? _simUtcStart;
    private double _simStops = double.NaN;

    public bool Active => _active;
    public bool TookOff => _tookOff;
    public int Landings => _landings;
    public IReadOnlyList<TrackPoint> Track => _track;

    /// <summary>A free flight begins (a flight that is not a lesson was loaded): the live path starts again.</summary>
    public void Start(DateTime now)
    {
        _track.Clear();
        _active = true;
        _started = now;
        _t0 = _lastSim = _lastSample = double.NaN;
        _offset = 0;
        _onGround = null;
        _rawSince = double.NaN;
        _tookOff = false;
        _landings = 0;
        _takeoffAt = _landedAt = _groundAt = _lastAt = null;
        _aircraft = null;
        _simUtcStart = null;
        _simStops = sim.Read(LessonVar.SimStops);
        console.FreeFlightStarted();
    }

    /// <summary>Called often (the instructor's loop): the ground state every call, a point every 2 s of simulator time.</summary>
    public void Tick(DateTime now)
    {
        if (!_active) return;
        // back to the main menu (MSFS "SimStop"): the free flight is over
        var stops = sim.Read(LessonVar.SimStops);
        if (!double.IsNaN(_simStops) && stops > _simStops) { Finish(now, "back to the menu"); return; }
        // the menus, the loading and the ready-to-fly screen are not flown (camera states 16 and 29..35)
        var camera = sim.Read(LessonVar.CameraState);
        if (camera is 16 or (>= 29 and <= 35)) return;
        var simTime = sim.Read(LessonVar.SimTimeSeconds);
        var lat = sim.Read(LessonVar.Latitude);
        var lon = sim.Read(LessonVar.Longitude);
        if (double.IsNaN(simTime) || TrackPoint.IsNowhere(lat, lon)) return;
        // the clock of the simulator going back (a flight reset from the menu) does not go back in the path
        if (!double.IsNaN(_lastSim) && simTime < _lastSim - 1) _offset += _lastSim - simTime;
        if (!double.IsNaN(_lastSim) && Math.Abs(simTime - _lastSim) < 1e-6) return;   // paused, or in the menu
        _lastSim = simTime;
        var t = simTime + _offset;
        if (double.IsNaN(_t0)) { _t0 = t; _started = now; }

        var ground = sim.Read(LessonVar.OnGround) >= 0.5;
        if (ground != _raw || double.IsNaN(_rawSince)) { _raw = ground; _rawSince = t; }
        if (t - _rawSince >= ConfirmSeconds && _onGround != _raw)
        {
            if (_onGround is null && _raw) _groundAt = (lat, lon);   // the flight starts on the ground: where
            if (_onGround == true && !_raw) { _tookOff = true; _takeoffAt ??= (lat, lon); _landedAt = null; }
            if (_onGround == false && _raw) { _landings++; _landedAt = (lat, lon); }   // an air start that lands counts too
            _onGround = _raw;
        }

        if (!double.IsNaN(_lastSample) && t - _lastSample < SampleSeconds) return;
        // a jump no airplane flies (more than 50 nm between two points) at the start of the path: the first points were
        // where MSFS kept the aircraft while loading, not the flight (7/12, 23:31): the path starts again here
        if (_track.Count > 0 && _track.Count <= 15 && TrackPoint.DistanceNm(_track[^1].Lat, _track[^1].Lon, lat, lon) > 50)
        {
            log($"free flight: the path starts again at {lat:F4} {lon:F4} ({_track.Count} points at {_track[0].Lat:F6} {_track[0].Lon:F6} dropped: a jump of "
                + $"{TrackPoint.DistanceNm(_track[^1].Lat, _track[^1].Lon, lat, lon):F0} nm while loading)");
            _track.Clear();
            console.FreeFlightStarted();
            _t0 = t; _started = now; _onGround = null; _rawSince = t; _groundAt = null; _tookOff = false; _landings = 0;
            _takeoffAt = _landedAt = null; _simUtcStart = null;
        }
        if (_track.Count == 0) log($"free flight: first point {lat:F6} {lon:F6}, camera state {camera:F0}");
        _lastSample = t;
        _lastAt = (lat, lon);
        // the simulator's UTC time at the start of the path (night time of the logbook)
        if (_simUtcStart is null && SimClock.Utc(sim) is { } utc) _simUtcStart = utc.AddSeconds(-(t - _t0));
        var point = TrackPoint.Read(sim, t - _t0);
        _track.Add(point);
        console.AddTrack(point);
        try { _aircraft ??= NonEmpty(aircraft()); } catch (Exception) { }
        around?.Invoke(lat, lon);
    }

    /// <summary>
    /// The free flight is over (another flight, a lesson, MSFS closed, the instructor closing): saved when it had a takeoff
    /// and lasted 2 minutes at least. Returns the id of the saved flight, or null.
    /// </summary>
    public string? Finish(DateTime now, string why)
    {
        if (!_active) return null;
        _active = false;
        console.FreeFlightEnded();
        var seconds = _track.Count < 2 ? 0 : _track[^1].Seconds - _track[0].Seconds;
        if (seconds < MinimumSeconds)
        {
            log($"free flight not kept ({why}): {seconds:0} s, less than 2 minutes");
            return null;
        }
        // the departure: where it took off, or where it stood (taxi only); an air start has none
        var from = _takeoffAt ?? _groundAt;
        var departure = from is { } d ? Safe(() => nearestAirport(d.Lat, d.Lon)) : null;
        // the arrival: where it landed last, or where it stood (taxi only), if it was on the ground at the end
        var to = _onGround == true ? _landedAt ?? (_tookOff ? null : _lastAt) : null;
        var arrival = to is { } a ? Safe(() => nearestAirport(a.Lat, a.Lon)) : null;
        var stats = FlightStats.Of(_track, _simUtcStart);
        var inv = CultureInfo.InvariantCulture;
        var route = departure is not null && arrival is not null ? $"{departure} - {arrival}"
            : departure is not null ? $"from {departure}" : arrival is not null ? $"to {arrival}" : "";
        var resultTitle = route.Length > 0 ? "Free flight " + route : "Free flight";
        var start = _tookOff ? "" : _groundAt is not null ? "No takeoff. " : "Air start. ";
        var detail = start + string.Format(inv, "{0:0} nm, highest {1:#,0} ft, fastest {2:0} kt, {3} in the air, {4} landing{5}{6}.",
            stats.DistanceNm, stats.MaxAltitudeFeet, stats.MaxIasKnots, Minutes(stats.AirborneSeconds), _landings, _landings == 1 ? "" : "s",
            _aircraft is null ? "" : ", " + _aircraft);
        var flight = new SavedFlight(FlightLog.CurrentFormat, FlightLog.FreeFlightId, "Free flight", _started, now, "", "free", resultTitle, detail,
            Math.Round(seconds), [], [], [], _track.ToList(), FlightKinds.Free, _aircraft, departure, arrival, _landings, stats, _simUtcStart);
        try
        {
            var id = flights.Save(flight);
            log($"free flight saved ({why}): {id}, {resultTitle}, {detail}");
            console.FlightSaved();
            var removed = flights.Cleanup(now);
            if (removed > 0) log($"flights older than 12 months (lessons) or 3 months (free flights): {removed} removed");
            return id;
        }
        catch (IOException e) { log($"free flight not saved: {e.Message}"); return null; }
    }

    private static string Minutes(double seconds) =>
        seconds >= 3600 ? $"{(int)(seconds / 3600)} h {(int)(seconds % 3600 / 60):00} min" : $"{Math.Round(seconds / 60):0} min";

    private static string? NonEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? Safe(Func<string?> f)
    {
        try { return NonEmpty(f()); } catch (Exception) { return null; }
    }
}
