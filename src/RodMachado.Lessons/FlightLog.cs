using System.Text.Json;
using System.Text.RegularExpressions;

namespace RodMachado.Lessons;

/// <summary>
/// A flight saved at its end (20/11, as the FSX saved flights): a lesson with its outcome, texts and path, or a free
/// flight (step 5, 7/12: <see cref="Kind"/> "free", recorded outside the lessons). The fields after Track came with format
/// 2: the files of format 1 (lessons only) read with their defaults.
/// </summary>
public sealed record SavedFlight(
    int FormatVersion,
    string LessonId,
    string Title,
    DateTime Started,
    DateTime Ended,
    string Difficulty,
    string Result,
    string ResultTitle,
    string Detail,
    double DurationSeconds,
    IReadOnlyList<string> RodLines,
    IReadOnlyList<WarningCount> Warnings,
    IReadOnlyList<SavedMessage> Messages,
    IReadOnlyList<TrackPoint> Track,
    string Kind = FlightKinds.Lesson,
    string? Aircraft = null,
    string? Departure = null,
    string? Arrival = null,
    int Landings = 0,
    FlightStats? Stats = null,
    DateTime? SimUtcStart = null);

public static class FlightKinds
{
    public const string Lesson = "lesson";
    public const string Free = "free";
}

/// <summary>
/// The numbers of a flight, from its path: the summary of a free flight and the logbook (step 6). Night and instrument time
/// need the simulator's UTC clock at the start (<see cref="SavedFlight.SimUtcStart"/>) and the points' Imc: without them
/// (flights saved before step 6) everything counts as day, nothing as instruments. Landings come from the points' OnGround
/// (a touch of 2 s at least), 0 without it.
/// </summary>
public sealed record FlightStats(double DistanceNm, double MaxAltitudeFeet, double MaxIasKnots, double AirborneSeconds,
    double NightSeconds = 0, double InstrumentSeconds = 0, int Landings = 0, bool Timed = false)
{
    public static FlightStats Of(IReadOnlyList<TrackPoint> track, DateTime? simUtcStart = null)
    {
        double dist = 0, airborne = 0, night = 0, instrument = 0;
        var hasGround = track.Any(p => p.OnGround);
        var landings = 0;
        bool? ground = null;
        var since = 0.0;
        bool? raw = null;
        for (var i = 0; i < track.Count; i++)
        {
            var b = track[i];
            if (hasGround)
            {
                // the same 2 seconds as the free flight recorder: a bounce is not a landing
                if (raw != b.OnGround) { raw = b.OnGround; since = b.Seconds; }
                if (b.Seconds - since >= 2 || i == 0)
                {
                    if (ground == false && b.OnGround) landings++;
                    ground = b.OnGround;
                }
            }
            if (i == 0) continue;
            var a = track[i - 1];
            var dt = Math.Max(0, b.Seconds - a.Seconds);
            var dx = (b.Lon - a.Lon) * 60 * Math.Cos((a.Lat + b.Lat) / 2 * Math.PI / 180);
            var dy = (b.Lat - a.Lat) * 60;
            var step = Math.Sqrt(dx * dx + dy * dy);
            if (step < 30) dist += step;   // a jump (slew, a new position from the map) is not flown
            var inAir = hasGround ? !a.OnGround || !b.OnGround : b.AltFeet - b.GroundFeet > 30 || a.AltFeet - a.GroundFeet > 30;
            if (inAir) airborne += dt;
            if (inAir && a.Imc && b.Imc) instrument += dt;
            if (simUtcStart is { } utc && SimClock.IsNight(utc.AddSeconds((a.Seconds + b.Seconds) / 2), (a.Lat + b.Lat) / 2, (a.Lon + b.Lon) / 2)) night += dt;
        }
        return new FlightStats(Math.Round(dist, 1), track.Count == 0 ? 0 : Math.Round(track.Max(p => p.AltFeet)),
            track.Count == 0 ? 0 : Math.Round(track.Max(p => p.Ias)), Math.Round(airborne), Math.Round(night), Math.Round(instrument), landings,
            simUtcStart is not null);
    }
}

public sealed record SavedMessage(DateTime Time, string Text, int Level);

/// <summary>The list entry of a saved flight (without texts and path).</summary>
public sealed record SavedFlightInfo(string Id, string LessonId, string Title, DateTime Started, string Result, string ResultTitle,
    double DurationSeconds, string Difficulty, int Points, string Kind = FlightKinds.Lesson);

/// <summary>
/// The saved flights, one small JSON file each in %LOCALAPPDATA%\FsxLearningCenter\flights
/// ("20261120-014800_Student_Lesson07.json", "20261207-101500_FreeFlight.json"): the flight analysis can open them again
/// after the instructor was closed. Kept 12 months (lessons) and 3 months (free flights, 20/11 and 7/12): older
/// files go (<see cref="Cleanup"/>), their line of the logbook stays forever (<see cref="Logbook"/>, next to the folder).
/// </summary>
public sealed class FlightLog(string folder)
{
    public const int CurrentFormat = 2;
    public const string FreeFlightId = "FreeFlight";
    public static readonly int LessonMonths = 12, FreeMonths = 3;
    private static readonly Regex IdPattern = new(@"^\d{8}-\d{6}_[A-Za-z0-9_]+$", RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string Folder { get; } = folder;

    /// <summary>The logbook, kept forever: logbook.json next to the flights folder.</summary>
    public Logbook Logbook { get; } = new(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(folder)) ?? folder, "logbook.json"));

    public static SavedFlight Create(string lessonId, string title, DateTime started, LessonOutcome outcome, IEnumerable<ConsoleMessage> messages,
        DateTime? simUtcStart = null, string? aircraft = null) =>
        new(CurrentFormat, lessonId, title, started, DateTime.Now, outcome.Difficulty, outcome.Result, outcome.Title, outcome.Detail,
            Math.Round(outcome.DurationSeconds), outcome.RodLines, outcome.Warnings,
            messages.Select(m => new SavedMessage(m.Time, m.Text, m.Level)).ToList(), outcome.Track,
            Aircraft: aircraft, Stats: FlightStats.Of(outcome.Track, simUtcStart), SimUtcStart: simUtcStart);

    /// <summary>The airport at a place (the instructor sets it: MSFS facilities read around the aircraft): the departure and
    /// arrival of the logbook lines of lessons and of flights saved before step 6.</summary>
    public static Func<double, double, string?>? NearestAirport { get; set; }

    /// <summary>Writes the flight and its line of the logbook; returns its id (file name without extension).</summary>
    public string Save(SavedFlight flight)
    {
        Directory.CreateDirectory(Folder);
        var name = flight.Kind == FlightKinds.Free ? FreeFlightId : Regex.Replace(flight.LessonId, "[^A-Za-z0-9_]", "_");
        var id = $"{flight.Started:yyyyMMdd-HHmmss}_{name}";
        var path = Path.Combine(Folder, id + ".json");
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(flight, Json));
        File.Move(temp, path, overwrite: true);
        try { Logbook.Add(LogbookEntry.Of(id, flight)); } catch (IOException) { }
        return id;
    }

    /// <summary>True for the id of a free flight ("..._FreeFlight").</summary>
    public static bool IsFree(string id) => id.EndsWith("_" + FreeFlightId, StringComparison.Ordinal);

    /// <summary>
    /// The flights older than 12 months (lessons) or 3 months (free flights) go; first every saved flight gets its line of
    /// the logbook (also those saved before the logbook existed). Returns the number of files removed.
    /// </summary>
    public int Cleanup(DateTime now)
    {
        if (!Directory.Exists(Folder)) return 0;
        ImportIntoLogbook();
        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(Folder, "*.json").ToList())
        {
            var id = Path.GetFileNameWithoutExtension(file);
            if (!IdPattern.IsMatch(id)) continue;
            if (!DateTime.TryParseExact(id[..15], "yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var started)) continue;
            var limit = now.AddMonths(-(IsFree(id) ? FreeMonths : LessonMonths));
            if (started >= limit) continue;
            try { File.Delete(file); removed++; } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return removed;
    }

    /// <summary>Removes a flight: its file and its line of the logbook (step 6, "Delete entry" with confirmation). True when something was removed.</summary>
    public bool Delete(string id)
    {
        var removed = Logbook.Remove(id);
        if (PathOf(id) is { } path && File.Exists(path))
        {
            try { File.Delete(path); removed = true; } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return removed;
    }

    /// <summary>Every saved flight that has no line in the logbook gets one. Returns how many were added.</summary>
    public int ImportIntoLogbook()
    {
        if (!Directory.Exists(Folder)) return 0;
        var known = Logbook.Entries.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        var added = new List<LogbookEntry>();
        foreach (var file in Directory.EnumerateFiles(Folder, "*.json").OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            var id = Path.GetFileNameWithoutExtension(file);
            if (known.Contains(id) || Load(id) is not { } f) continue;
            added.Add(LogbookEntry.Of(id, f));
        }
        if (added.Count > 0) Logbook.AddRange(added);
        return added.Count;
    }

    /// <summary>The saved flights, newest first.</summary>
    public IReadOnlyList<SavedFlightInfo> List(int max = 200)
    {
        if (!Directory.Exists(Folder)) return [];
        var list = new List<SavedFlightInfo>();
        foreach (var file in Directory.EnumerateFiles(Folder, "*.json").OrderByDescending(Path.GetFileName, StringComparer.Ordinal).Take(max))
        {
            var id = Path.GetFileNameWithoutExtension(file);
            if (Load(id) is not { } f) continue;
            list.Add(new SavedFlightInfo(id, f.LessonId, f.Title, f.Started, f.Result, f.ResultTitle, f.DurationSeconds, f.Difficulty, f.Track.Count, f.Kind));
        }
        return list;
    }

    /// <summary>A saved flight, or null (unknown id, unreadable file).</summary>
    public SavedFlight? Load(string id)
    {
        if (!IdPattern.IsMatch(id)) return null;
        var path = Path.Combine(Folder, id + ".json");
        try
        {
            var flight = File.Exists(path) ? JsonSerializer.Deserialize<SavedFlight>(File.ReadAllText(path), Json) : null;
            // flights saved before 7/12 may have a point where MSFS keeps the aircraft while loading (TrackPoint.IsNowhere)
            if (flight is not null && flight.Track.Any(p => TrackPoint.IsNowhere(p.Lat, p.Lon)))
                flight = flight with { Track = flight.Track.Where(p => !TrackPoint.IsNowhere(p.Lat, p.Lon)).ToList() };
            return flight;
        }
        catch (Exception e) when (e is JsonException or IOException) { return null; }
    }

    /// <summary>The file of a saved flight, for the web server (null when the id is not valid).</summary>
    public string? PathOf(string id) => IdPattern.IsMatch(id) ? Path.Combine(Folder, id + ".json") : null;
}
