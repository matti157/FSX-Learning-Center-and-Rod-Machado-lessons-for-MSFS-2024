namespace RodMachado.Lessons;

/// <summary>How the lesson ended, for the end-of-lesson summary (in FSX a debrief window followed the lesson).</summary>
/// <param name="Result">completed, remarks (completed, "good effort"), passed (checkride, certificate), failed
/// (checkride not passed), timeout (the script gave up: "you seem to be distracted"), crash, stopped (ended by the pilot).</param>
public sealed record LessonOutcome(
    string Result,
    string Title,
    string Detail,
    double DurationSeconds,
    string Difficulty,
    IReadOnlyList<string> RodLines,
    IReadOnlyList<WarningCount> Warnings,
    // served on its own (/api/track), not with every status poll
    [property: System.Text.Json.Serialization.JsonIgnore] IReadOnlyList<TrackPoint> Track);

public sealed record WarningCount(string Text, int Count);

public static class LessonOutcomes
{
    /// <summary>
    /// Builds the outcome from what the script did. The scripts have no explicit result: a checkride passes
    /// with End(nDoneFlag &gt; 1) (FSX certificate; 1 = not passed); lessons end in CaseEnd, with "That was a great job" or
    /// "That was a good effort" in the landing lessons; CaseTimeOut ends them when the pilot stays out of
    /// tolerance too long.
    /// </summary>
    public static LessonOutcome Build(string lessonId, IReadOnlyList<ConsoleMessage> messages, bool timedOut, bool crashed,
        bool stoppedByPilot, int doneFlag, double durationSeconds, LessonDifficulty difficulty, IReadOnlyList<TrackPoint> track)
    {
        var checkride = lessonId.Contains("Checkride", StringComparison.OrdinalIgnoreCase);
        var lessonTexts = messages.Where(m => m.Level is 0 or 1 or 2).ToList();
        var goodEffort = lessonTexts.Any(m => m.Text.Contains("good effort", StringComparison.OrdinalIgnoreCase));
        // the script's own crash (stdhousekeeping.abl: on the ground with no runway check, CaseCrashed, swCrashed "Since
        // you've crashed, we are ending the flight"): it ends in CaseEnd like a completed lesson (27/11, "Rod is happy")
        crashed |= lessonTexts.Any(m => m.Level == 2 && m.Text.Contains("you've crashed", StringComparison.OrdinalIgnoreCase));
        var solo = lessonId.StartsWith("Solo_", StringComparison.OrdinalIgnoreCase);
        var (result, title, detail) =
            // the FSX solo flights (no script): no evaluation, the flight simply ends
            solo && crashed ? ("crash", "Crash", "The aircraft crashed: the solo flight stops here.") :
            solo ? ("solo", "Solo flight", "Your solo flight: no instructor and no evaluation, as in FSX. Review it in the flight analysis.") :
            crashed ? ("crash", "Crash", "The aircraft crashed: the lesson stops here.") :
            stoppedByPilot ? ("stopped", "Lesson stopped", "You ended the lesson before Rod did.") :
            timedOut ? ("timeout", "Lesson not completed",
                "Rod ended the lesson: the aircraft stayed out of the expected limits for too long (FSX \"you seem to be distracted\").") :
            // End(nDoneFlag): 1 = "did not successfully complete" (set at the start of every checkride, kept by CaseFail),
            // the certificate is 3 (Private), 4 (Instrument), 5 (Commercial), 6 (ATP). Until 1/12 any flag > 0 was "passed":
            // a failed Instrument checkride showed "Checkride passed".
            // Easy (4/12): the examiner's numbers are wider too, so the checkride is logged as passed in Easy
            checkride && doneFlag > 1 && difficulty == LessonDifficulty.Easy
                ? ("passed", "Checkride passed (Easy)", "Passed with the Easy tolerances: in FSX, at the normal ones, this checkride awarded the certificate.") :
            checkride && doneFlag > 1 ? ("passed", "Checkride passed", "Congratulations: in FSX this checkride awarded the certificate.") :
            checkride && difficulty == LessonDifficulty.Easy ? ("failed", "Checkride not passed (Easy)", "Rod ended the checkride without awarding the certificate.") :
            checkride ? ("failed", "Checkride not passed", "Rod ended the checkride without awarding the certificate.") :
            goodEffort ? ("remarks", "Lesson completed", "Good effort, but Rod suggests more practice (see his last words below).") :
            ("completed", "Lesson completed", "Rod is happy with your flight.");

        var rod = lessonTexts.Where(m => m.Level == 0)
            .Select(m => m.Text)
            .Where(t => !LessonHints.IsRodFlying(t))
            .Reverse().Distinct().Take(3).Reverse().ToList();
        var warnings = lessonTexts.Where(m => m.Level is 1 or 2)
            .SelectMany(m => SplitWarnings(m.Text))
            .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
            .Select(g => new WarningCount(g.First(), g.Count()))
            .OrderByDescending(w => w.Count).ThenBy(w => w.Text, StringComparer.Ordinal)
            .Take(8).ToList();
        return new LessonOutcome(result, title, detail, durationSeconds, difficulty.ToString(), rod, warnings, track);
    }

    /// <summary>A FSX warning line can hold several warnings ("Increase speed to 90 knots. Climb to 2000 feet.").</summary>
    public static IEnumerable<string> SplitWarnings(string text) =>
        System.Text.RegularExpressions.Regex.Split(text.Trim(), @"(?<=[.!?])\s+")
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .Select(s => s[^1] is '.' or '!' or '?' ? s : s + ".");
}
