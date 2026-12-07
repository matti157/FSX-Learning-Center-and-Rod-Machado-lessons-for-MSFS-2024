namespace RodMachado.Lessons;

/// <summary>
/// The FSX shell sound queue: S.PlaySound appends a clip, GetRemainingSoundTime is the time left on
/// the clip playing plus the queued ones, AdvanceSoundQueue drops the current clip, PlaySound("")
/// clears everything. Durations come from the FSX WAV headers; time is real time (Rod keeps talking
/// while the simulator is paused, as in MSFS the dialog audio does).
/// A clip dropped while it plays is stopped in MSFS too (<see cref="ILessonSim.StopClip"/>, the bridge stops the queues of
/// its triggers, tested 22/11), as FSX did: Ctrl+] while Rod talks, fnSQ_ClearAll, fnSQ_Interrupt.
/// </summary>
public sealed class SoundQueue(ILessonSim sim, Func<string, double?> clipSeconds, Action<string> log)
{
    private const double GapSeconds = 0.3; // small breath between clips, the MSFS dialog needs a moment to start
    private readonly Queue<(string Clip, double Seconds)> _queue = new();
    private string? _current;
    private double _currentEnd;
    private double _now;
    // after a stop the next clip waits a moment: the bridge's stop L:var stays set for a second and would stop it too
    private const double StopGapSeconds = 1.2;
    private double _audioEnd = double.NegativeInfinity;


    /// <summary>
    /// Warnings of the shared tolerance library recorded for the C172 (ATP 1, 02/12: on the glide slope of the 737 Rod
    /// said to set 1,800 RPM): the text of the warning stays ("You're too high, reduce power"), the clip is not played.
    /// </summary>
    private static readonly HashSet<string> C172OnlyClips = new(StringComparer.OrdinalIgnoreCase) { "WarnGSTooHi", "WarnGSTooLo" };

    public double RemainingSeconds =>
        (_current is not null ? Math.Max(0, _currentEnd - _now) : _queue.Count > 0 ? Math.Max(0, _audioEnd - _now) : 0)
        + _queue.Sum(q => q.Seconds + GapSeconds);

    public string? Current => _current;

    /// <summary>Called by the runner with the real time in seconds.</summary>
    public void Tick(double now)
    {
        _now = now;
        if (_current is not null && now >= _currentEnd) _current = null;
        if (_current is null && _queue.Count > 0 && now >= _audioEnd) Start(_queue.Dequeue());
    }

    public void Play(string fileSpec)
    {
        if (string.IsNullOrWhiteSpace(fileSpec))
        {
            if (_current is not null || _queue.Count > 0) log("SOUND clear");
            _queue.Clear();
            StopCurrent();
            return;
        }
        var clip = Path.GetFileNameWithoutExtension(fileSpec.Replace('\\', '/'));
        if (!sim.Profile.IsC172 && C172OnlyClips.Contains(clip))
        {
            log($"SOUND {clip}: C172 wording (engine RPM), not played on the {sim.Profile}; the text stays");
            return;
        }
        var seconds = clipSeconds(clip);
        if (seconds is null)
        {
            log($"SOUND {clip}: clip not found, skipped");
            return;
        }
        _queue.Enqueue((clip, seconds.Value));
        if (_current is null && _now >= _audioEnd) Start(_queue.Dequeue());
    }

    /// <summary>Rod falls silent at once (restart, lesson stopped): the clip playing is stopped, the queue emptied.</summary>
    public void StopAll()
    {
        _queue.Clear();
        StopCurrent();
    }

    private void StopCurrent()
    {
        if (_current is null) return;
        log($"SOUND {_current} stopped");
        sim.StopClip();
        _current = null;
        _audioEnd = _now + StopGapSeconds;
    }

    private void ShowHint(string clip)
    {
        if (LessonHints.ForClip(clip) is { } hint)
        {
            log($"HINT {hint}");
            sim.ShowText(hint, LessonHints.HintLevel);
        }
    }

    public void Advance() => StopCurrent();

    private void Start((string Clip, double Seconds) item)
    {
        _current = item.Clip;
        // at least 1.2 s between two clips: the bridge needs L:RML_SAY back to 0 before the next value
        _currentEnd = _now + Math.Max(item.Seconds + GapSeconds, 1.2);
        log($"SAY {item.Clip} ({item.Seconds:0.0} s)");
        sim.PlayClip(item.Clip);
        ShowHint(item.Clip);
    }
}
