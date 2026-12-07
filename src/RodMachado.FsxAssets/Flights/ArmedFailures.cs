using System.Globalization;

namespace RodMachado.FsxAssets.Flights;

/// <summary>
/// The failures an FSX flight arms ([SystemFailureN.0] with Armed=True): the system fails at a random moment between
/// ArmedFailureFromTime and ArmedFailureToTime seconds of flight. Only the engine failures are used (Solo Commercial
/// Engine Failure: engine 1 between 60 and 180 s, engine 2 between 120 and 240 s); the MSFS flight does not get them,
/// the instructor fails the engines itself (TOGGLE_ENGINEn_FAILURE, as in Commercial 3).
/// </summary>
public static class ArmedFailures
{
    /// <summary>FSX system id of the engine failure (SubIndex = engine, 0-based).</summary>
    public const string EngineFailureId = "D8E878B03ED5314E80CD7F7C8E88914D";

    /// <summary>An armed engine failure: engine index (0 = engine 1) and its time window in seconds.</summary>
    public sealed record EngineFailure(int Engine, double FromSeconds, double ToSeconds);

    public static IReadOnlyList<EngineFailure> Engines(FltDocument flight)
    {
        var failures = new List<EngineFailure>();
        foreach (var section in flight.Sections.Where(s => s.Name.StartsWith("SystemFailure", StringComparison.OrdinalIgnoreCase)))
        {
            if (!string.Equals(section.Get("ID"), EngineFailureId, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.Equals(section.Get("Armed"), "True", StringComparison.OrdinalIgnoreCase)) continue;
            if (!int.TryParse(section.Get("SubIndex"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var engine)) continue;
            var from = Number(section.Get("ArmedFailureFromTime"));
            var to = Number(section.Get("ArmedFailureToTime"));
            if (from is null || to is null) continue;
            failures.Add(new EngineFailure(engine, from.Value, Math.Max(from.Value, to.Value)));
        }
        return failures;
    }

    private static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}
