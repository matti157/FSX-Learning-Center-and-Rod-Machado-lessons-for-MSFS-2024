using System.Text.RegularExpressions;
using RodMachado.Abl;

namespace RodMachado.Lessons;

/// <summary>
/// Easy difficulty (18/11): every tolerance of the lessons +25 % and 50 % more time before the script
/// "moves on" (FSX nToleranceTimeWarn + nToleranceTimeErr: 20 + 20 s become 30 + 30 s). The FSX checks all live in
/// script\lib\stdChkTolerances.abl: in Easy mode the variables it reads are scaled there, where they are compared,
/// and nowhere else. The lessons keep their own values, so tests like "if (nLocalizerTolerance == 1)" (Private 3,
/// used as a stage number) behave as in FSX.
/// </summary>
public static class Difficulty
{
    public const double ToleranceFactor = 1.25;
    public const double TimeFactor = 1.5;
    public const string CheckLibrary = "stdChkTolerances";

    // n...ToleranceMax/Min, nLocalizerTolerance, nGlideSlopeTolerance (case-insensitive like ABL), when read: not
    // followed by a single "=" (an assignment)
    private static readonly Regex Tolerance = new(
        @"\b(n\w*Tolerance(?:Max|Min)|nLocalizerTolerance|nGlideSlopeTolerance)\b(?!\s*=(?!=))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Times = new(
        @"\b(nToleranceTimeWarn|nToleranceTimeErr)\b(?!\s*=(?!=))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The tolerance library with the reads scaled (comments untouched would not matter, but are skipped).</summary>
    public static string EasyCheckLibrary(string source)
    {
        var lines = source.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var comment = line.IndexOf("//", StringComparison.Ordinal);
            var code = comment >= 0 ? line[..comment] : line;
            var rest = comment >= 0 ? line[comment..] : "";
            code = Tolerance.Replace(code, m => $"({m.Groups[1].Value} * {ToleranceFactor.ToString(System.Globalization.CultureInfo.InvariantCulture)})");
            code = Times.Replace(code, m => $"({m.Groups[1].Value} * {TimeFactor.ToString(System.Globalization.CultureInfo.InvariantCulture)})");
            lines[i] = code + rest;
        }
        return string.Join('\n', lines);
    }

    /// <summary>
    /// Easy (4/12): the delay before a check starts (fnTolerance(TF_x, ON, n) in stdChkTolerances, fnSQ_ToleranceFlag(TF_x, n)
    /// through SimQueue) is 50 % longer too: more time to settle after Rod's instruction (ATP 3: the 326 course checked 45 s
    /// after the message, 67.5 in Easy).
    /// </summary>
    public const string QueueLibrary = "SimQueue";

    private static readonly Regex QueueDelay = new(@"(nTFStart\[nSQState\[nSQCurrent\]\]\s*=\s*\(nElapsedTime\s*\+\s*)(nSQTime\[nSQCurrent\])(\))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex CheckDelay = new(@"(nTFStart\[nFlag\]\s*=\s*nElapsedTime\s*\+\s*)(nDelay)(\s*;)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string Factor(double f) => f.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The queue library with the delayed check start scaled.</summary>
    public static string EasyQueueLibrary(string source) =>
        QueueDelay.Replace(source, m => $"{m.Groups[1].Value}({m.Groups[2].Value} * {Factor(TimeFactor)}){m.Groups[3].Value}");

    /// <summary>Include resolver that serves the scaled tolerance and queue libraries in Easy mode.</summary>
    public sealed class Resolver(IIncludeResolver inner, LessonDifficulty difficulty) : IIncludeResolver
    {
        public (string Text, string Name)? Resolve(string path)
        {
            var resolved = inner.Resolve(path);
            if (resolved is not { } r || difficulty != LessonDifficulty.Easy) return resolved;
            // the name keeps the FSX "script\lib\" form on any platform
            var name = Path.GetFileNameWithoutExtension(r.Name[(r.Name.LastIndexOfAny(['\\', '/']) + 1)..]);
            if (name.Equals(CheckLibrary, StringComparison.OrdinalIgnoreCase))
                return (CheckDelay.Replace(EasyCheckLibrary(r.Text), m => $"{m.Groups[1].Value}({m.Groups[2].Value} * {Factor(TimeFactor)}){m.Groups[3].Value}"), r.Name);
            if (name.Equals(QueueLibrary, StringComparison.OrdinalIgnoreCase)) return (EasyQueueLibrary(r.Text), r.Name);
            return r;
        }
    }

    // ------------------------------------------------------------------ the lesson script itself (Easy, 4/12)

    private static readonly Regex TimerIf = new(@"(if\s*\(\s*nTimer\s*>=?\s*)(\d+(?:\.\d+)?)(\s*\)\s*then)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TimesOut = new(@"CaseTimeOut", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // a failed element recorded by the timer itself ("bFactsInTime = TRUE;" as a statement of its block), not by a check
    // of the recorders inside it (Instrument checkride 1187: the 265 heading held for 60 s, then "if (...) then b265Heading = TRUE"):
    // a longer window there would be stricter, not easier
    private static readonly Regex FailureFlag = new(@"^\s*b\w+\s*=\s*TRUE", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ErrorFlagSet = new(@"ErrorFlag\s*\[[^\]]+\]\s*=\s*(1|TRUE)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The lesson script in Easy mode: what the tolerance library does not cover (analysis of 4/12: "do it all, widen
    /// the checkrides").
    /// <list type="bullet">
    /// <item>Time limits of the script, "if (nTimer &gt; N) then" whose block ends the lesson (CaseTimeOut: Instrument 1 and 3,
    /// Private 2, the landing waits) or, in a checkride, records a failed element (bFactsInTime = TRUE...: Instrument checkride):
    /// N x 1.5.</item>
    /// <item>The checks a checkride writes with its own numbers (ATP checkride: N1, airspeeds, altitudes, headings, descent rate),
    /// on the "if" lines whose block records an ErrorFlag: <see cref="EasyErrorCheck"/>.</item>
    /// </list>
    /// The rest of the script stays as in FSX (stage numbers, progression thresholds, timers that only move on).
    /// </summary>
    public static (string Text, int Changes) EasyLesson(string source, bool checkride)
    {
        var lines = source.Split('\n');
        var changes = 0;
        // the block of the "if" on line i: that line alone when it closes it ("then ...; endif;"), else up to 3 more lines,
        // stopping at the first endif
        bool Ahead(int i, Regex what, int count = 3)
        {
            for (var k = i; k < lines.Length && k <= i + count; k++)
            {
                var code = Code(lines[k]);
                if (what.IsMatch(code)) return true;
                if (Regex.IsMatch(code, @"\bendif\b", RegexOptions.IgnoreCase)) return false;
            }
            return false;
        }
        for (var i = 0; i < lines.Length; i++)
        {
            var (code, rest) = Split(lines[i]);
            if (code.Trim().Length == 0) continue;
            var changed = code;
            if (TimerIf.IsMatch(code) && (Ahead(i, TimesOut) || (checkride && Ahead(i, FailureFlag))))
                changed = TimerIf.Replace(changed, m => m.Groups[1].Value + Number(double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) * TimeFactor) + m.Groups[3].Value);
            if (checkride && changed.Contains("if", StringComparison.OrdinalIgnoreCase) && Ahead(i, ErrorFlagSet))
                changed = EasyErrorCheck(changed);
            if (changed != code) { changes++; lines[i] = changed + rest; }
        }
        return (string.Join('\n', lines), changes);
    }

    private static string Code(string line) => Split(line).Code;

    private static (string Code, string Comment) Split(string line)
    {
        var comment = line.IndexOf("//", StringComparison.Ordinal);
        return comment >= 0 ? (line[..comment], line[comment..]) : (line, "");
    }

    private static string Number(double v)
    {
        var r = Math.Round(v, 2);
        return r.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    }

    // (X > 98) or (X < 90), either order, with <, <=, >, >=
    private static readonly Regex Range = new(
        @"\(\s*(?<x>[\w\.\[\]]+)\s*(?<op1>[<>]=?)\s*(?<a>-?\d+(?:\.\d+)?)\s*\)\s*or\s*\(\s*\k<x>\s*(?<op2>[<>]=?)\s*(?<b>-?\d+(?:\.\d+)?)\s*\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Heading = new(@"(diff360\s*\([^()]*\)\s*\)?\s*>=?\s*)(\d+(?:\.\d+)?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Airspeed = new(@"(\(\s*nIASNow\s*)([<>]=?)(\s*)(\d+(?:\.\d+)?)(\s*\))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex DescentRate = new(@"(nVSnow\s*<\s*)(-\d+(?:\.\d+)?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LevelOff = new(@"(nAltitude\s*<=?\s*)(\d+)(\d\d)(?=\s*\))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Airspeed limits a checkride writes on one side only (a minimum or a maximum): 5 knots more room in Easy.</summary>
    public const double EasyAirspeedMargin = 5;

    /// <summary>
    /// One condition of a checkride error, made 25 % wider:
    /// <list type="bullet">
    /// <item>a window "(X &gt; hi) or (X &lt; lo)" around its middle (N1 90-98 → 89-99, altitude 2,950-3,500 → 2,881-3,569, airspeed
    /// 160-250 → 148.75-261.25);</item>
    /// <item>a heading off the course, "diff360(...) &gt; 10" → 12.5;</item>
    /// <item>an airspeed limit on one side, "nIASNow &gt; 175" or "&lt; 170": 5 knots more (180, 165);</item>
    /// <item>a descent rate "nVSnow &lt; -4000" → -5000;</item>
    /// <item>the level-off at FL280 "nAltitude &lt;= 27850": the 150 feet below the level 25 % deeper (27812.5).</item>
    /// </list>
    /// </summary>
    public static string EasyErrorCheck(string code)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        code = Range.Replace(code, m =>
        {
            var a = double.Parse(m.Groups["a"].Value, inv);
            var b = double.Parse(m.Groups["b"].Value, inv);
            var aAbove = m.Groups["op1"].Value.StartsWith('>');
            if (aAbove == m.Groups["op2"].Value.StartsWith('>')) return m.Value;   // not a window
            var (hi, lo) = aAbove ? (a, b) : (b, a);
            if (hi <= lo) return m.Value;
            var mid = (hi + lo) / 2;
            var half = (hi - lo) / 2 * ToleranceFactor;
            var (na, nb) = aAbove ? (mid + half, mid - half) : (mid - half, mid + half);
            var x = m.Groups["x"].Value;
            return $"({x} {m.Groups["op1"].Value} {Number(na)}) or ({x} {m.Groups["op2"].Value} {Number(nb)})";
        });
        code = Heading.Replace(code, m => m.Groups[1].Value + Number(double.Parse(m.Groups[2].Value, inv) * ToleranceFactor));
        // one-sided airspeeds: only those not already part of a window (the window became "nIASNow > 261.25" etc. above,
        // whose partner on the same line marks it): a line with both directions is a rewritten window
        var hasAbove = Regex.IsMatch(code, @"nIASNow\s*>", RegexOptions.IgnoreCase);
        var hasBelow = Regex.IsMatch(code, @"nIASNow\s*<", RegexOptions.IgnoreCase);
        if (!(hasAbove && hasBelow))
            code = Airspeed.Replace(code, m =>
            {
                var v = double.Parse(m.Groups[4].Value, inv);
                var nv = m.Groups[2].Value.StartsWith('>') ? v + EasyAirspeedMargin : v - EasyAirspeedMargin;
                return m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + Number(nv) + m.Groups[5].Value;
            });
        code = DescentRate.Replace(code, m => m.Groups[1].Value + Number(double.Parse(m.Groups[2].Value, inv) * ToleranceFactor));
        // the level-off: an altitude minimum alone (a window above is already done) at a flight level
        if (!Regex.IsMatch(code, @"nAltitude\s*>", RegexOptions.IgnoreCase))
        code = LevelOff.Replace(code, m =>
        {
            var value = double.Parse(m.Groups[2].Value + m.Groups[3].Value, inv);
            var level = Math.Round(value / 1000) * 1000;   // 27850 → the level is 28,000
            if (value < 10000 || level <= value || level - value > 500) return m.Value;
            return m.Groups[1].Value + Number(level - (level - value) * ToleranceFactor);
        });
        return code;
    }
}
