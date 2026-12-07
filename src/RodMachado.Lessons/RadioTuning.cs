using System.Globalization;

namespace RodMachado.Lessons;

/// <summary>
/// Step 8 (7/12): a click on a VOR, an ILS or an NDB of the Flight analysis map tunes NAV1, NAV2 or the ADF, as
/// the map of FSX. The panel sends the command "radio" with "nav1|116.80" (MHz), "adf|362" (kHz) or, for an ILS,
/// "nav1|110.90|136.4": the localizer course (true), which goes on the OBS/CDI as magnetic with the variation of MSFS
/// where the aircraft is (the declination of FSX counts only inside the lessons).
/// </summary>
public static class RadioTuning
{
    public sealed record Tune(string Radio, double Frequency, double? CourseTrue);

    public static Tune? Parse(string? value)
    {
        var parts = (value ?? "").Split('|');
        if (parts.Length is < 2 or > 3) return null;
        var radio = parts[0].Trim().ToLowerInvariant();
        if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var frequency)) return null;
        double? course = null;
        if (parts.Length == 3 && parts[2].Length > 0)
        {
            if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var c) || c is < 0 or > 360) return null;
            course = c;
        }
        var ok = radio switch
        {
            "nav1" or "nav2" => frequency is >= 108.0 and <= 117.95,
            "adf" => frequency is >= 190 and <= 1799 && course is null,
            _ => false,
        };
        return ok ? new Tune(radio, frequency, course) : null;
    }

    /// <summary>Sends the frequency (and the course) to the simulator; the line for the log.</summary>
    public static string Apply(ILessonSim sim, Tune tune)
    {
        var inv = CultureInfo.InvariantCulture;
        switch (tune.Radio)
        {
            case "adf":
                sim.Command(LessonCommand.AdfFrequency, tune.Frequency);
                return string.Format(inv, "Map: ADF {0:0.#} kHz", tune.Frequency);
            default:
                var nav2 = tune.Radio == "nav2";
                sim.Command(nav2 ? LessonCommand.Nav2Frequency : LessonCommand.Nav1Frequency, tune.Frequency);
                var line = string.Format(inv, "Map: {0} {1:0.00} MHz", nav2 ? "NAV2" : "NAV1", tune.Frequency);
                if (tune.CourseTrue is not { } course) return line;
                var magnetic = Math.Round(((course - sim.Read(LessonVar.MagneticVariationDegrees)) % 360 + 360) % 360);
                if (magnetic == 0) magnetic = 360;
                sim.Command(nav2 ? LessonCommand.Nav2Obs : LessonCommand.Nav1Obs, magnetic);
                return line + string.Format(inv, ", course {0:000}", magnetic);
        }
    }
}
