using System.Reflection;
using System.Text.RegularExpressions;
using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

[Collection("LessonHints static state")]
public class LessonHintsTests
{
    [Fact]
    public void FindsHintsIgnoringCaseAndSpacing()
    {
        LessonHints.Reset();
        Assert.Contains("121.600", LessonHints.ForText("  select item 1 to return to   Renton Ground Control. ")!);
        Assert.NotNull(LessonHints.ForClip("p5-24.wav"));
        Assert.Null(LessonHints.ForText("Rod is flying: Sit back and listen."));
    }

    [Fact]
    public void ShowsAHintOnceEvenIfTheTextRepeats()
    {
        LessonHints.Reset();
        // Private 2 rewrites the countdown text every second
        Assert.Contains("Ctrl+[", LessonHints.ForText("Press CTRL+SEMICOLON (;) to fly again, or this lesson will end in 20 seconds.")!);
        Assert.Null(LessonHints.ForText("Press CTRL+SEMICOLON (;) to fly again, or this lesson will end in 19 seconds."));
        LessonHints.Reset();
        Assert.NotNull(LessonHints.ForText("Press CTRL+SEMICOLON (;) to fly again, or this lesson will end in 18 seconds."));
    }

    [Fact]
    public void AtpHintsExplainTheKeysAndTheThrottleHandBack()
    {
        LessonHints.Reset();
        Assert.Contains("HOLD THROTTLE REVERSE THRUST", LessonHints.ForText("Press F2 to activate thrust reverses and come to a stop on the runway.")!);
        Assert.Contains("throttle lever", LessonHints.ForClip("a1-59.wav")!);
        Assert.Contains("AUTO BRAKE", LessonHints.ForText("Set autobrakes to OFF.")!);
    }

    /// <summary>
    /// Every hint keyed by a lesson text is shown when the lesson writes that text, wherever it is listed (3/12: the texts
    /// listed with the clips, ATP 3 "You are flying: Fly to the Olympia VOR..." among them, were never shown in the lesson).
    /// </summary>
    [Fact]
    public void EveryTextHintIsShownWhenTheLessonWritesTheText()
    {
        foreach (var key in LessonHints.AllKeys.Where(k => k.Contains(' ')))
        {
            LessonHints.Reset();
            Assert.True(LessonHints.ForText(key) is not null, $"text hint never shown: {key}");
        }
        LessonHints.Reset();
    }

    /// <summary>ATP 3 (3/12): over Olympia the radios and the turn to the Seattle course, or "too far left" ends the lesson.</summary>
    [Fact]
    public void Atp3OlympiaHintGivesTheRadiosAndTheTurnToTheSeattleCourse()
    {
        LessonHints.Reset();
        var hint = LessonHints.ForText("Slow to 250 knots and track inbound to the Seattle VOR.")!;
        foreach (var part in new[] { "116.80", "110.90", "113.40", "COURSE 022", "HDG SEL" }) Assert.Contains(part, hint);
    }

    /// <summary>ATP 2 (2/12): level at 5,000 feet above the glide slope, "too high" for 40 seconds, the lesson ended.</summary>
    [Fact]
    public void Atp2GlideSlopeHintAsksForTheApproachModeAndADescentFromAbove()
    {
        LessonHints.Reset();
        var hint = LessonHints.ForClip("a2-64.wav")!;
        Assert.Contains("APP on the MCP", hint);
        Assert.Contains("EFIS", hint);
        Assert.Contains("from above", hint);
    }

    /// <summary>Rod's keys are those of FSX and the bindings differ in every MSFS installation: the hints name the command, never a key.</summary>
    [Fact]
    public void HintsNameTheMsfsCommandNotAKey()
    {
        LessonHints.Reset();
        var gear = LessonHints.ForText("Press 'G' to lower the landing gear and maintain glideslope.")!;
        Assert.Contains("TOGGLE LANDING GEAR", gear);
        Assert.Contains("your own key", gear);
        // in the language of the simulator (MsfsCommandNames), English when it cannot be read
        LessonHints.CommandName = k => k == "INPUT.KEY_GEARS_TOGGLE" ? "ATTIVA/DISATTIVA CARRELLO DI ATTERRAGGIO" : null;
        try
        {
            var localized = LessonHints.Describe("Press 'G' to lower the landing gear and maintain glideslope.")!;
            Assert.Contains("ATTIVA/DISATTIVA CARRELLO DI ATTERRAGGIO", localized);
            Assert.Contains("GEAR DOWN", localized);
            Assert.DoesNotContain("{cmd:", localized);
        }
        finally { LessonHints.CommandName = null; }
        var key = new System.Text.RegularExpressions.Regex(@"\b(F\d{1,2}|Shift\+|Esc\b|'G')");
        foreach (var k in LessonHints.AllKeys)
            if (LessonHints.Describe(k) is { } hint) Assert.False(key.IsMatch(hint), $"{k}: {hint}");
    }

    /// <summary>Every hinted text must be a real FSX lesson text, or the hint never shows (needs FSX_ROOT).</summary>
    [Fact]
    public void EveryHintedTextExistsInTheFsxMessages()
    {
        var root = Environment.GetEnvironmentVariable("FSX_ROOT");
        if (string.IsNullOrEmpty(root) || !Directory.Exists(Path.Combine(root, "messages"))) return;
        var texts = Directory.GetFiles(Path.Combine(root, "messages"), "*.msg", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f, System.Text.Encoding.Latin1), "\"([^\"]*)\"").Select(m => m.Groups[1].Value))
            .Select(t => string.Join(' ', t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var keys = ((Dictionary<string, string>)typeof(LessonHints).GetField("ByText", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!).Keys;
        Assert.All(keys, k => Assert.Contains(k, texts));
        var prefixes = ((ValueTuple<string, string>[])typeof(LessonHints).GetField("ByPrefix", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!)
            .Select(p => p.Item1);
        Assert.All(prefixes, p => Assert.Contains(texts, t => t.StartsWith(p, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void TheDifferencesTabStartsWithWhatChangesInEveryLessonAndCtrlRightBracketSkipsAsInFsx()
    {
        Assert.Contains(LessonDifferences.General, i => i.When == "Ctrl+[ and Ctrl+]");
        Assert.All(LessonDifferences.General, i => Assert.False(string.IsNullOrWhiteSpace(i.Notice)));
        // 22/11: Ctrl+] stops the clip playing (the bridge), so the Instrument 1 Tip no longer says it cannot be stopped
        var skip = LessonHints.Describe("Rod is flying: Press CTRL+RIGHT BRACKET (]) to skip the approach briefing.")!;
        Assert.Contains("as in FSX", skip);
        Assert.DoesNotContain("cannot be stopped", skip);
    }

    [Fact]
    public void TheHintsFollowTheLanguageOfTheUsersFsx()
    {
        // The author's FSX DVD is Italian (6/12): the hints are keyed on the English FSX texts, found through the message ids
        var root = Path.Combine(Path.GetTempPath(), "rml-msg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "ATP"));
        Directory.CreateDirectory(Path.Combine(root, "priv"));
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        File.WriteAllText(Path.Combine(root, "ATP", "lesson 1.msg"),
            "s4\t\t= \"L'allievo è ai comandi: regolare i flap a 5 premendo tre volte F7.\";\r\n", System.Text.Encoding.GetEncoding(1252));
        File.WriteAllText(Path.Combine(root, "priv", "lesson 2.msg"),
            "sPreRetry\t\t= \"Premere CTRL+PUNTO E VIRGOLA (;) per volare di nuovo, altrimenti la lezione finirà tra\";\r\n", System.Text.Encoding.GetEncoding(1252));
        File.AppendAllText(Path.Combine(root, "ATP", "lesson 1.msg"), "sNobodyFlying\t= \"Rod è ai comandi: rilassarsi e ascoltare.\";\r\n", System.Text.Encoding.GetEncoding(1252));
        try
        {
            LessonHints.LoadMessages(root);
            LessonHints.Reset();
            Assert.Contains("set flaps 5", LessonHints.ForText("L'allievo è ai comandi:  regolare i flap a 5 premendo tre volte F7.")!);
            Assert.Contains("Ctrl+[", LessonHints.ForText("Premere CTRL+PUNTO E VIRGOLA (;) per volare di nuovo, altrimenti la lezione finirà tra 25 secondi")!);
            Assert.Equal("L'allievo è ai comandi: regolare i flap a 5 premendo tre volte F7.",
                LessonHints.Localized("You are flying: Set flaps to 5 by pressing F7 three times."));
            Assert.Contains(LessonDifferences.For("ATP_Lesson01"), i => i.When.StartsWith("L'allievo è ai comandi", StringComparison.Ordinal));
            // the summary leaves Rod's "Rod is flying" texts out of his last words, also in Italian
            Assert.True(LessonHints.IsRodFlying("Rod è ai comandi: rilassarsi e ascoltare."));
            Assert.True(LessonHints.IsRodFlying("Rod is flying: Sit back and listen."));
            Assert.False(LessonHints.IsRodFlying("L'allievo è ai comandi: regolare i flap a 5 premendo tre volte F7."));
        }
        finally
        {
            LessonHints.LoadMessages(Path.Combine(root, "none"));
            Directory.Delete(root, true);
        }
    }
}
