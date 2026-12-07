namespace RodMachado.Lessons;

/// <summary>A line of the command center: a lesson text (FSX text window), a hint or an instructor event.</summary>
/// <param name="Level">0 normal, 1 warning, 2 error (FSX fnMsg levels), <see cref="LessonHints.HintLevel"/> hint,
/// <see cref="LessonConsole.InfoLevel"/> instructor event (pause, restart, end).</param>
public sealed record ConsoleMessage(long Seq, DateTime Time, string Text, int Level);

/// <summary>A request from the command center (desktop window or toolbar panel).</summary>
/// <param name="Name">key1 (Ctrl+[), key2 (Ctrl+]), restart, pause, resume, end, difficulty.</param>
public sealed record ConsoleCommand(string Name, string? Value = null);

/// <summary>
/// A point of the flown path, for the end-of-lesson summary (FSX flight analysis). OnGround and Imc (in a cloud or under 3
/// statute miles of visibility) came with the logbook (step 6): landings and instrument time; written only when true.
/// </summary>
public sealed record TrackPoint(double Lat, double Lon, double AltFeet, double Seconds, double Heading = 0, double Ias = 0, double GroundFeet = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool OnGround = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Imc = false)
{
    /// <summary>A point read from the simulator now (the lessons and the free flights record the same).</summary>
    /// <summary>
    /// The positions MSFS gives while a flight loads, before the aircraft is placed: 0°/0° and 0°/90° E (7/12: a
    /// free flight from KBFI began at 0°/90° E, and its path crossed the world). Not points of a flight.
    /// </summary>
    /// The second try (7/12, 23:31) showed the place is not exactly 0/90: within 0.01° (half a mile) of them.
    public static bool IsNowhere(double lat, double lon) =>
        double.IsNaN(lat) || double.IsNaN(lon) || (Math.Abs(lat) < 0.01 && (Math.Abs(lon) < 0.01 || Math.Abs(Math.Abs(lon) - 90) < 0.01));

    /// <summary>Nautical miles between two points (flat around them: enough to tell a jump from a flight).</summary>
    public static double DistanceNm(double lat1, double lon1, double lat2, double lon2)
    {
        var dx = (lon2 - lon1) * 60 * Math.Cos((lat1 + lat2) / 2 * Math.PI / 180);
        var dy = (lat2 - lat1) * 60;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public static TrackPoint Read(ILessonSim sim, double seconds)
    {
        var altitude = sim.Read(LessonVar.IndicatedAltitudeFeet);
        var heading = (sim.Read(LessonVar.HeadingTrueDegrees) - sim.Read(LessonVar.MagneticVariationDegrees) + 360) % 360;
        var visibility = sim.Read(LessonVar.VisibilityMeters);
        return new TrackPoint(Math.Round(sim.Read(LessonVar.Latitude), 6), Math.Round(sim.Read(LessonVar.Longitude), 6), Math.Round(altitude),
            Math.Round(seconds), Math.Round(heading), Math.Round(sim.Read(LessonVar.IndicatedAirspeedKnots)),
            Math.Round(altitude - sim.Read(LessonVar.AltitudeAglFeet)), sim.Read(LessonVar.OnGround) >= 0.5,
            sim.Read(LessonVar.InCloud) >= 0.5 || (visibility > 0 && visibility < SimClock.ImcVisibilityMeters));
    }
}

/// <summary>The simulator's UTC clock and the sun (day and night of the logbook, step 6).</summary>
public static class SimClock
{
    /// <summary>3 statute miles: under it the flight is on instruments (VFR minimum of most airspace).</summary>
    public const double ImcVisibilityMeters = 4828;

    /// <summary>The simulator's UTC date and time now, or null before the simulator has given it.</summary>
    public static DateTime? Utc(ILessonSim sim)
    {
        var year = (int)Math.Round(sim.Read(LessonVar.ZuluYear));
        var day = (int)Math.Round(sim.Read(LessonVar.ZuluDayOfYear));
        var seconds = sim.Read(LessonVar.ZuluSeconds);
        if (year < 1900 || year > 2200 || day < 1 || day > 366 || double.IsNaN(seconds) || seconds < 0 || seconds > 86400) return null;
        return new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(day - 1).AddSeconds(seconds);
    }

    /// <summary>The height of the sun above the horizon, degrees (NOAA's approximation, a few tenths of a degree).</summary>
    public static double SunElevation(DateTime utc, double lat, double lon)
    {
        var jd = utc.ToOADate() + 2415018.5;               // Julian day
        var t = (jd - 2451545.0) / 36525.0;
        var l0 = (280.46646 + t * (36000.76983 + t * 0.0003032)) % 360;
        var m = 357.52911 + t * (35999.05029 - 0.0001537 * t);
        var e = 0.016708634 - t * (0.000042037 + 0.0000001267 * t);
        var mr = m * Math.PI / 180;
        var c = Math.Sin(mr) * (1.914602 - t * (0.004817 + 0.000014 * t)) + Math.Sin(2 * mr) * (0.019993 - 0.000101 * t) + Math.Sin(3 * mr) * 0.000289;
        var lambda = l0 + c - 0.00569 - 0.00478 * Math.Sin((125.04 - 1934.136 * t) * Math.PI / 180);
        var eps = (23.0 + (26.0 + (21.448 - t * (46.815 + t * (0.00059 - t * 0.001813))) / 60) / 60 + 0.00256 * Math.Cos((125.04 - 1934.136 * t) * Math.PI / 180)) * Math.PI / 180;
        var decl = Math.Asin(Math.Sin(eps) * Math.Sin(lambda * Math.PI / 180));
        var y = Math.Pow(Math.Tan(eps / 2), 2);
        var l0r = l0 * Math.PI / 180;
        var eqTime = 4 * 180 / Math.PI * (y * Math.Sin(2 * l0r) - 2 * e * Math.Sin(mr) + 4 * e * y * Math.Sin(mr) * Math.Cos(2 * l0r)
            - 0.5 * y * y * Math.Sin(4 * l0r) - 1.25 * e * e * Math.Sin(2 * mr));   // minutes
        var minutes = utc.TimeOfDay.TotalMinutes + eqTime + 4 * lon;
        var hourAngle = (minutes / 4 - 180) * Math.PI / 180;
        var latr = lat * Math.PI / 180;
        var cosZenith = Math.Sin(latr) * Math.Sin(decl) + Math.Cos(latr) * Math.Cos(decl) * Math.Cos(hourAngle);
        return 90 - Math.Acos(Math.Clamp(cosZenith, -1, 1)) * 180 / Math.PI;
    }

    /// <summary>Night for the logbook: from the end of the evening civil twilight to the start of the morning one (sun 6 degrees below the horizon).</summary>
    public static bool IsNight(DateTime utc, double lat, double lon) => SunElevation(utc, lat, lon) < -6;
}

/// <summary>Lesson difficulty (18/11): Easy = tolerances +25 %, time before "moving on" x1.5.</summary>
public enum LessonDifficulty { Normal, Easy }

/// <summary>
/// Everything the command center shows, shared by the desktop window and the toolbar panel (through the
/// instructor's local web server): the lesson texts with their numbers, the lesson status and the outcome.
/// Thread-safe: the lesson runs on the instructor loop, the web server and the window on their own threads.
/// </summary>
public sealed class LessonConsole
{
    public const int InfoLevel = -1;
    private const int MaxMessages = 3000;

    private readonly object _lock = new();
    private readonly List<ConsoleMessage> _messages = [];
    private readonly List<TrackPoint> _track = [];
    private int _trackEpoch;
    private readonly System.Collections.Concurrent.ConcurrentQueue<ConsoleCommand> _commands = new();
    private long _seq;

    /// <summary>A message was added (any thread).</summary>
    public event Action<ConsoleMessage>? MessageAdded;

    /// <summary>The status or the outcome changed.</summary>
    public event Action? StatusChanged;

    /// <summary>A new run of a lesson starts (first start, Restart, the flight loaded again): the windows clear what they show.</summary>
    public event Action? RunStarted;

    /// <summary>Changes at every new run of a lesson: the panel clears its messages and the summary.</summary>
    public int RunSeq { get; private set; }

    public string? LessonId { get; private set; }
    /// <summary>
    /// A lesson flight is loaded (from its start until another flight is loaded): the panel is the Mission Center, also
    /// after the end of the lesson, with its summary; otherwise the Control Center (step 3, 7/12).
    /// </summary>
    public bool InLesson { get; private set; }
    /// <summary>A free flight is being recorded (step 5): the live path of Flight analysis is its path.</summary>
    public bool FreeFlight { get; private set; }

    public void FreeFlightStarted()
    {
        lock (_lock) { FreeFlight = true; _track.Clear(); _trackEpoch++; Version++; }
        StatusChanged?.Invoke();
    }

    public void FreeFlightEnded()
    {
        lock (_lock) { FreeFlight = false; Version++; }
        StatusChanged?.Invoke();
    }
    public string? LessonTitle { get; private set; }
    public string? BriefingPage { get; private set; }
    public string State { get; private set; } = "";
    public string AutopilotMode { get; private set; } = "";
    public int Marker { get; private set; }
    public bool Paused { get; private set; }
    public bool Running { get; private set; }
    public bool RodTalking { get; private set; }

    /// <summary>The clip Rod is saying (null: silent), for the Progression tab.</summary>
    public string? CurrentClip { get; private set; }

    /// <summary>The last lesson text of the FSX text window (level 0) since the lesson started: what Rod asked last.</summary>
    public string? LastInstruction { get; private set; }
    public LessonDifficulty Difficulty { get; set; }
    public LessonOutcome? Outcome { get; private set; }

    /// <summary>After the ready-to-fly click the simulator waits, paused, with Rod's briefing open in the panel, until the
    /// pilot clicks "Fly this lesson" (22/11 22:45).</summary>
    public bool AwaitingFly { get; private set; }

    /// <summary>A tab the panel must switch to (Lesson Briefing at the ready-to-fly click, Messages at "Fly"), and a
    /// counter that changes with every request.</summary>
    public string? TabRequest { get; private set; }
    public int TabSeq { get; private set; }

    public void SetAwaitingFly(bool value)
    {
        lock (_lock) { if (AwaitingFly == value) return; AwaitingFly = value; Version++; }
        StatusChanged?.Invoke();
    }

    public void RequestTab(string tab)
    {
        lock (_lock) { TabRequest = tab; TabSeq++; Version++; }
        StatusChanged?.Invoke();
    }

    /// <summary>The phases of the lesson ("Progression" tab) and the one it is in.</summary>
    public IReadOnlyList<ProgressionPhase> Phases { get; private set; } = [];
    public int Phase { get; private set; } = -1;

    public void SetPhases(IReadOnlyList<ProgressionPhase> phases)
    {
        lock (_lock) { Phases = phases; Phase = -1; Version++; }
        StatusChanged?.Invoke();
    }

    public void SetProgress(int phase)
    {
        lock (_lock)
        {
            if (phase == Phase) return;
            Phase = phase;
            Version++;
        }
        StatusChanged?.Invoke();
    }

    /// <summary>Changes every time something visible changes: the panel polls it.</summary>
    public long Version { get; private set; }

    public void LessonStarted(string id, string title, string? briefingPage)
    {
        lock (_lock)
        {
            // every run starts from a clean command center, also the same lesson loaded again (Restart from the command
            // center or from the MSFS menu, 2/12): the old messages, summary, phase and autopilot mode go
            _messages.Clear();
            Outcome = null;
            Phase = -1;
            AutopilotMode = "";
            Marker = 0;
            RodTalking = false;
            RunSeq++;
            _track.Clear();
            _trackEpoch++;
            LessonId = id;
            InLesson = true;
            LessonTitle = title;
            BriefingPage = briefingPage;
            LastInstruction = null;
            CurrentClip = null;
            AwaitingFly = false;
            State = "";
            Running = true;
            Paused = false;
            Version++;
        }
        RunStarted?.Invoke();
        Add($"--- {title} ---", InfoLevel);
        StatusChanged?.Invoke();
    }

    public void LessonClosed()
    {
        lock (_lock) { Running = false; InLesson = false; Version++; }
        StatusChanged?.Invoke();
    }

    public void SetStatus(string state, string autopilotMode, int marker, bool paused, string? clip)
    {
        bool changed;
        var rodTalking = clip is not null;
        lock (_lock)
        {
            changed = state != State || autopilotMode != AutopilotMode || marker != Marker || paused != Paused || clip != CurrentClip;
            if (!changed) return;
            State = state;
            AutopilotMode = autopilotMode;
            Marker = marker;
            Paused = paused;
            RodTalking = rodTalking;
            CurrentClip = clip;
            Version++;
        }
        StatusChanged?.Invoke();
    }

    /// <summary>The lesson starts again (restart): no summary on screen.</summary>
    public void ClearOutcome()
    {
        lock (_lock) { Outcome = null; Version++; }
        StatusChanged?.Invoke();
    }

    public void SetOutcome(LessonOutcome outcome)
    {
        lock (_lock) { Outcome = outcome; Running = false; Version++; }
        StatusChanged?.Invoke();
    }

    /// <summary>Adds a lesson text (empty texts, which clear the FSX window, are not listed).</summary>
    public ConsoleMessage? Add(string text, int level)
    {
        text = text.Trim();
        if (text.Length == 0) return null;
        ConsoleMessage message;
        lock (_lock)
        {
            message = new ConsoleMessage(++_seq, DateTime.Now, text, level);
            if (level == 0 && Running) LastInstruction = text;
            _messages.Add(message);
            if (_messages.Count > MaxMessages) _messages.RemoveRange(0, _messages.Count - MaxMessages);
            Version++;
        }
        MessageAdded?.Invoke(message);
        return message;
    }

    /// <summary>Messages with a number greater than <paramref name="seq"/> (0: all those kept).</summary>
    public IReadOnlyList<ConsoleMessage> Since(long seq)
    {
        lock (_lock) return _messages.Where(m => m.Seq > seq).ToList();
    }

    /// <summary>The lesson texts since the lesson started (for the outcome).</summary>
    public IReadOnlyList<ConsoleMessage> LessonMessages()
    {
        lock (_lock)
        {
            var start = _messages.FindLastIndex(m => m.Level == InfoLevel && m.Text.StartsWith("--- ", StringComparison.Ordinal));
            return _messages.Skip(Math.Max(0, start + 1)).ToList();
        }
    }

    public void Enqueue(ConsoleCommand command) => _commands.Enqueue(command);

    public bool TryTake(out ConsoleCommand command)
    {
        if (_commands.TryDequeue(out var c)) { command = c; return true; }
        command = null!;
        return false;
    }

    /// <summary>A consistent copy of the status for the panel.</summary>
    public ConsoleSnapshot Snapshot()
    {
        lock (_lock)
            return new ConsoleSnapshot(Version, LessonId, LessonTitle, BriefingPage, State, AutopilotMode, Marker, Paused, Running,
                RodTalking, Difficulty.ToString(), Outcome, _seq, _trackEpoch, _track.Count, FlightsSaved, Phase, Phases.Count, CurrentClip, LastInstruction,
                AwaitingFly, TabRequest, TabSeq, RunSeq, InLesson, FreeFlight);
    }

    // ------------------------------------------------------------------ live track (flight analysis during the lesson)

    /// <summary>Number of flights saved since the start: the page refreshes its list of saved flights.</summary>
    public int FlightsSaved { get; private set; }

    public void FlightSaved()
    {
        lock (_lock) { FlightsSaved++; Version++; }
        StatusChanged?.Invoke();
    }

    /// <summary>A point of the flown path: the flight analysis shows it live.</summary>
    public void AddTrack(TrackPoint point)
    {
        lock (_lock) _track.Add(point);
    }

    /// <summary>The lesson starts again (clock jump, restart): a new path.</summary>
    public void ClearTrack()
    {
        lock (_lock) { _track.Clear(); _trackEpoch++; }
    }

    /// <summary>The points from <paramref name="from"/> on, and the epoch they belong to.</summary>
    public (int Epoch, IReadOnlyList<TrackPoint> Points) TrackFrom(int from)
    {
        lock (_lock) return (_trackEpoch, _track.Skip(Math.Max(0, from)).ToList());
    }
}

public sealed record ConsoleSnapshot(long Version, string? LessonId, string? LessonTitle, string? BriefingPage, string State,
    string AutopilotMode, int Marker, bool Paused, bool Running, bool RodTalking, string Difficulty, LessonOutcome? Outcome, long LastSeq,
    int TrackEpoch, int TrackCount, int FlightsSaved, int Phase = -1, int PhaseCount = 0, string? CurrentClip = null, string? LastInstruction = null,
    bool AwaitingFly = false, string? TabRequest = null, int TabSeq = 0, int RunSeq = 0, bool InLesson = false, bool FreeFlight = false);
