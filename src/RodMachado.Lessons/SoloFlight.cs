namespace RodMachado.Lessons;

/// <summary>
/// The FSX solo flights (lessons\Solo) have no script: a .FLT, its weather and a briefing page. The instructor runs them
/// with this empty script, so they get everything around a lesson (briefing pause, flight analysis track, crash handling,
/// restart, summary and logbook) and nothing of Rod: no voice, no checks, no autopilot.
/// </summary>
public static class SoloFlight
{
    public const string FileName = "SoloFlight.abl";

    /// <summary>The state shown in the panel during a solo flight.</summary>
    public const string State = "CaseSoloFlight";

    public const string Script = """
        module SoloFlight;

        const
            CaseSoloFlight = 1;

        var
            static number nState;

            function Init;
            var
            code
                nState = CaseSoloFlight;
            endfunction;

        code
            nState = CaseSoloFlight;
        endmodule.
        """;

    /// <summary>Shown in the messages when a solo flight starts.</summary>
    public const string Notice =
        "Solo flight, as in FSX: no instructor, no voice and no checks. Fly the task of the briefing (Lesson Briefing tab); "
        + "when you are done, end the flight with \"End lesson\" to see it in the flight analysis.";
}

/// <summary>
/// The engine failures a solo flight arms (FSX [SystemFailureN.0], Solo Commercial Engine Failure): each engine fails at a
/// moment drawn at random within its window, counted on the lesson clock (from the moment the flight is live). The failure
/// is the real MSFS one (<see cref="LessonContext.FailEngine"/>), repaired with the others when the flight ends or restarts.
/// </summary>
public sealed class SoloEngineFailures
{
    private readonly (int Engine, double At)[] _failures;
    private readonly HashSet<int> _done = [];

    /// <param name="armed">Engine (0 = engine 1) and window in seconds, as in the FSX flight.</param>
    public SoloEngineFailures(IEnumerable<(int Engine, double FromSeconds, double ToSeconds)> armed, Action<string> log, Random? random = null)
    {
        random ??= Random.Shared;
        _failures = [.. armed.Select(a => (a.Engine, a.FromSeconds + random.NextDouble() * (a.ToSeconds - a.FromSeconds)))];
        foreach (var (engine, at) in _failures)
            log($"solo flight: engine {engine + 1} will fail at {at:0} s of flight (FSX armed failure)");
    }

    public int Count => _failures.Length;

    /// <summary>Call with the running lesson: fails the engines whose moment has come.</summary>
    public void Tick(LessonContext context)
    {
        foreach (var (engine, at) in _failures)
            if (context.SimElapsed >= at && _done.Add(engine))
                context.FailEngine(engine);
    }

    /// <summary>The flight starts again: the engines can fail again.</summary>
    public void Reset() => _done.Clear();
}
