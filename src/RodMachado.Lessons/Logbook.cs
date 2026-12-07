using System.Text.Json;

namespace RodMachado.Lessons;

/// <summary>
/// A line of the logbook (step 5 and 6, 20/11 and 7/12): one per flight, lesson or free, kept forever even when the
/// file of the flight goes (12 months for lessons, 3 for free flights).
/// </summary>
public sealed record LogbookEntry(
    string Id,
    string Kind,
    string LessonId,
    string Title,
    DateTime Started,
    DateTime Ended,
    double DurationSeconds,
    string Result,
    string ResultTitle,
    string Difficulty,
    string? Aircraft,
    string? Departure,
    string? Arrival,
    int Landings,
    FlightStats? Stats,
    TrackPoint? First = null,
    TrackPoint? Last = null)
{
    /// <summary>
    /// The line of a saved flight. A lesson (and a flight saved before step 6) gets its departure and arrival from the
    /// first and last point of its path when the aircraft was on the ground there (<see cref="FlightLog.NearestAirport"/>),
    /// its landings and its night and instrument time from the path (<see cref="FlightStats"/>).
    /// </summary>
    public static LogbookEntry Of(string id, SavedFlight f)
    {
        var stats = FlightStats.Of(f.Track, f.SimUtcStart);
        var first = f.Track.Count > 0 ? f.Track[0] : null;
        var last = f.Track.Count > 0 ? f.Track[^1] : null;
        var landings = f.Kind == FlightKinds.Free ? f.Landings : stats.Landings;
        var entry = new LogbookEntry(id, f.Kind, f.LessonId, f.Title, f.Started, f.Ended, f.DurationSeconds, f.Result, f.ResultTitle, f.Difficulty,
            f.Aircraft, f.Departure, f.Arrival, landings, stats, first, last);
        // a free flight knows its airports (an air start has no departure); the others from the ends of the path
        return f.Kind == FlightKinds.Free ? entry : entry.WithAirports(FlightLog.NearestAirport, hasGround: f.Track.Any(p => p.OnGround));
    }

    /// <summary>The departure and arrival still missing, from the ends of the path when the aircraft was on the ground there.</summary>
    public LogbookEntry WithAirports(Func<double, double, string?>? nearest, bool? hasGround = null)
    {
        if (nearest is null || Kind == FlightKinds.Free) return this;
        // the points of flights saved before step 6 have no OnGround: less than 50 ft above the ground then
        bool OnGround(TrackPoint p) => p.OnGround || (hasGround != true && p.AltFeet - p.GroundFeet < 50);
        string? At(TrackPoint? p)
        {
            if (p is null || !OnGround(p)) return null;
            try { var icao = nearest(p.Lat, p.Lon); return string.IsNullOrWhiteSpace(icao) ? null : icao; } catch (Exception) { return null; }
        }
        return this with { Departure = Departure ?? At(First), Arrival = Arrival ?? At(Last) };
    }
}

/// <summary>logbook.json: the lines of the logbook, oldest first. Written whole (a few hundred lines in years of flying).</summary>
public sealed class Logbook(string path)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    private readonly object _gate = new();

    public string Path { get; } = path;

    public IReadOnlyList<LogbookEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                try { return File.Exists(Path) ? JsonSerializer.Deserialize<List<LogbookEntry>>(File.ReadAllText(Path), Json) ?? [] : []; }
                catch (JsonException) { return []; }
            }
        }
    }

    public void Add(LogbookEntry entry) => AddRange([entry]);

    /// <summary>Adds the lines (a line with the same id is replaced) and keeps them in time order.</summary>
    public void AddRange(IEnumerable<LogbookEntry> entries)
    {
        lock (_gate)
        {
            var all = Entries.ToDictionary(e => e.Id, StringComparer.Ordinal);
            foreach (var e in entries) all[e.Id] = e;
            Save(all.Values.OrderBy(e => e.Started).ThenBy(e => e.Id, StringComparer.Ordinal).ToList());
        }
    }

    /// <summary>Removes a line (step 6: delete with confirmation). True when it was there.</summary>
    public bool Remove(string id)
    {
        lock (_gate)
        {
            var all = Entries.ToList();
            var removed = all.RemoveAll(e => e.Id == id) > 0;
            if (removed) Save(all);
            return removed;
        }
    }

    private void Save(List<LogbookEntry> entries)
    {
        var folder = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        var temp = Path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(entries, Json));
        File.Move(temp, Path, overwrite: true);
    }
}
