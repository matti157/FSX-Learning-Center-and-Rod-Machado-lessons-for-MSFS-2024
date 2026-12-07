using System.Text.RegularExpressions;

namespace RodMachado.Lessons;

/// <summary>One of Rod's sentences in a phase: the clip and the script's own note on what he says (English, may be empty).</summary>
public sealed record ProgressionClip(string Clip, string Note);

/// <summary>
/// A phase of the lesson for the "Progression" tab: consecutive script states with the same name before the "_n" suffix
/// (CaseClimb1, CaseClimb1_1 ... CaseClimb1_4 = "Climb 1"), in the order of the script.
/// </summary>
public sealed record ProgressionPhase(int Index, string Title, IReadOnlyList<string> States, IReadOnlyList<ProgressionClip> Clips);

/// <summary>
/// The phases of a lesson script, read from its source: every <c>case CaseXxx:</c> of the lesson (the shared states of
/// STDCases.abl are in an include and are not listed), with the clips its body queues (<c>fnSQ_Play("a1-1"); //note</c>).
/// Used by the "Progression" tab to skip Rod's talk up to a later phase (22/11): see <see cref="LessonRunner.SkipTalkTo"/>.
/// </summary>
public static partial class LessonProgression
{
    [GeneratedRegex(@"^[ \t]*case[ \t]+(Case\w+)[ \t]*:", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex CaseLabel();

    [GeneratedRegex(@"fnSQ_Play\s*\(\s*""([^""]+)""\s*\)[ \t]*;?[ \t]*(?://[ \t]*([^\n]*))?", RegexOptions.IgnoreCase)]
    private static partial Regex Play();

    [GeneratedRegex(@"_\w*$")]
    private static partial Regex Suffix();

    [GeneratedRegex(@"(?<=[a-z])(?=[A-Z])|(?<=[A-Za-z])(?=[0-9])|(?<=[0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex WordBreak();

    /// <summary>States that end a checkride as failed: not a phase to fly to.</summary>
    private static readonly HashSet<string> NotPhases = new(StringComparer.OrdinalIgnoreCase) { "Fail" };

    public static IReadOnlyList<ProgressionPhase> FromSource(string source)
    {
        var labels = CaseLabel().Matches(source).Cast<Match>().ToList();
        var phases = new List<(string Key, string Title, List<string> States, List<ProgressionClip> Clips)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < labels.Count; i++)
        {
            var state = labels[i].Groups[1].Value;
            if (!seen.Add(state)) continue;
            var name = state[4..];
            var key = Suffix().Replace(name, "");
            if (key.Length == 0 || NotPhases.Contains(key)) continue;
            var end = i + 1 < labels.Count ? labels[i + 1].Index : source.Length;
            var body = source[labels[i].Index..end];
            if (phases.Count == 0 || !phases[^1].Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                phases.Add((key, Title(key), [], []));
            phases[^1].States.Add(state);
            foreach (Match m in Play().Matches(body))
                phases[^1].Clips.Add(new ProgressionClip(m.Groups[1].Value, Note(m.Groups[2].Value)));
        }
        return phases.Select((p, i) => new ProgressionPhase(i, p.Title, p.States, p.Clips)).ToList();
    }

    /// <summary>"Climb1" → "Climb 1", "TakeOff" → "Take Off", "1stSeg" → "1st Seg", "Hold1Entry" → "Hold 1 Entry".</summary>
    public static string Title(string key) => WordBreak().Replace(key, " ");

    private static string Note(string comment) => comment.Replace('’', '\'').Replace('‘', '\'').Replace('\u0092', '\'')
        .Replace('“', '"').Replace('”', '"').Replace("�", "'").Replace("//", "").Trim();
}
