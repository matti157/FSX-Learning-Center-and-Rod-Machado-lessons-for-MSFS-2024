using SkiaSharp;

namespace RodMachado.FsxAssets;

/// <summary>
/// The lesson charts of FSX (fasi finali §6, 22/11): the Jeppesen SIMCharts of charts\Lessons (airport charts, ILS
/// and VOR approaches, the GLASR FOUR and OLYMPIA THREE arrivals) and the Seattle sectional, with the sectional legend of
/// charts. FSX Steam has them; from discs only Acceleration does (the base DVD has none). The setup copies them into the
/// local copy (charts\, flat, the GIFs as PNG for the MSFS panel) and the Center shows them in its Charts tab, only when
/// there are some. Which lesson uses which chart comes from the lessons themselves (texts, Rod's words, radios set by the
/// scripts, starting points): the FSWeb pages do not link these images.
/// </summary>
public static class LessonCharts
{
    /// <summary>A chart: its FSX file name without extension, the airport (or area) it belongs to, its title.</summary>
    public sealed record Chart(string Id, string Group, string Title, int QuarterTurns = 0);

    private const string Bfi = "Boeing Field / King County Intl (KBFI)", Pae = "Paine Field, Everett (KPAE)", Pwt = "Bremerton National (KPWT)",
        Sea = "Seattle-Tacoma Intl (KSEA)", Tiw = "Tacoma Narrows (KTIW)", Arr = "Arrivals (STAR)", Vfr = "VFR";

    /// <summary>All the charts, in the order of the Charts tab.</summary>
    public static IReadOnlyList<Chart> All { get; } =
    [
        new("KBFI", Bfi, "Airport chart"),
        new("KBFI-ILS-13R", Bfi, "ILS Rwy 13R"),
        new("KPAE", Pae, "Airport chart"),
        new("KPAE-ILS-16R", Pae, "ILS Rwy 16R"),
        new("KPAE-VOR", Pae, "VOR or GPS-B"),
        new("KPWT", Pwt, "Airport chart"),
        new("KSEA", Sea, "Airport chart"),
        new("KSEA-ILS-16L", Sea, "ILS Rwy 16L"),
        new("KSEA-ILS-16R", Sea, "ILS Rwy 16R"),
        new("KSEA-VOR-16L-R", Sea, "VOR Rwy 16L/R"),
        new("KSEA-VOR-34L-R", Sea, "VOR Rwy 34L/R"),
        new("KTIW", Tiw, "Airport chart"),
        new("KTIW-ILS-17", Tiw, "ILS Rwy 17"),
        // printed sideways in FSX: turned upright once, when copied
        new("GLASR-FOUR-ARRIVAL", Arr, "GLASR FOUR arrival (Boeing Field)", QuarterTurns: 1),
        new("OLYMPIA-THREE-ARRIVAL", Arr, "OLYMPIA THREE arrival (Seattle-Tacoma)"),
        new("SeaSectl", Vfr, "Seattle sectional"),
        new("legend", Vfr, "Sectional chart legend"),
    ];

    private static readonly string[] Pattern = ["KPWT", "SeaSectl"], Sectional = ["SeaSectl"];

    // the charts of each lesson, in the order they are needed
    private static readonly Dictionary<string, string[]> ByLesson = new(StringComparer.OrdinalIgnoreCase)
    {
        // Bremerton and the Puget Sound (Student 2 flies near Boeing Field)
        ["Student_Lesson01"] = Pattern, ["Student_Lesson02"] = Sectional, ["Student_Lesson03"] = Pattern, ["Student_Lesson04"] = Pattern,
        ["Student_Lesson05"] = Pattern, ["Student_Lesson06a"] = Pattern, ["Student_Lesson06b"] = Pattern, ["Student_Lesson07"] = Pattern,
        ["Private_Lesson01"] = Pattern, ["Private_Lesson02"] = Pattern, ["Private_Lesson03"] = Pattern, ["Private_Lesson04"] = Pattern,
        // from Renton to Paine Field (Rod: "Runway 16L is the short runway on the east side of Paine Field")
        ["Private_Lesson05"] = ["KPAE", "SeaSectl"],
        // Bremerton to Tacoma Narrows
        ["Private_Checkride"] = ["KPWT", "KTIW", "SeaSectl"],
        // "Review the VOR Bravo chart for Paine Field"
        ["Instrument_Lesson01"] = ["KPAE-VOR", "KPAE"],
        // "Review the ILS 13 Right approach chart"
        ["Instrument_Lesson02"] = ["KBFI-ILS-13R", "KBFI"],
        // VOR approach to Seattle-Tacoma 34R, then NOLLA and the ILS 13R to Boeing Field
        ["Instrument_Checkride"] = ["KSEA-VOR-34L-R", "KSEA", "KBFI-ILS-13R", "KBFI"],
        ["Commercial_Lesson01"] = Pattern,
        // engine failure: Paine Field, "the large airport with three runways"
        ["Commercial_Lesson03"] = ["KPAE"],
        // Bremerton, then the dead-stick landing at Paine Field
        ["Commercial_Checkride"] = ["KPWT", "KPAE", "SeaSectl"],
        // from Seattle-Tacoma and back: SEA VOR on the 161 course, then the ILS 16L (110.3)
        ["ATP_Lesson01"] = ["KSEA", "KSEA-VOR-16L-R", "KSEA-ILS-16L"],
        // from Spokane (115.5) on the 255 course to Paine VOR (110.6): the GLASR FOUR route; then the ILS 16L at Seattle-Tacoma
        ["ATP_Lesson02"] = ["GLASR-FOUR-ARRIVAL", "KSEA-ILS-16L", "KSEA"],
        // Olympia VOR, Seattle VOR, the ILS 13R at Boeing Field ("the same ILS approach you flew in the instrument lessons")
        ["ATP_Lesson03"] = ["OLYMPIA-THREE-ARRIVAL", "KBFI-ILS-13R", "KBFI"],
        // Portland, Olympia VOR, Paine VOR, the ILS 16R at Paine Field
        ["ATP_Checkride"] = ["OLYMPIA-THREE-ARRIVAL", "KPAE-ILS-16R", "KPAE"],
        // the solo flights: the places of their FSWeb pages
        ["Solo_Private_SteepTurns"] = Sectional,
        ["Solo_Private_Taxiing"] = ["KPAE"],
        ["Solo_Private_TrafficPattern"] = Pattern,
        ["Solo_Private_Xwind"] = Pattern,
        ["Solo_Instrument_VOR"] = ["KSEA-VOR-34L-R", "KSEA"],
        ["Solo_Instrument_ILS"] = ["KPAE-ILS-16R", "KPAE"],
        ["Solo_Commercial_EngineFailure"] = ["KPWT"],
        ["Solo_ATP_Takeoff"] = ["KPAE"],
        ["Solo_ATP_Descent"] = ["KPAE"],
        ["Solo_ATP_Landing"] = ["KPAE"],
        ["Solo_ATP_FullIls"] = ["KPAE-ILS-16R", "KPAE"],
    };

    /// <summary>The ids of the charts of a lesson (none for a lesson that needs none).</summary>
    public static IReadOnlyList<string> For(string? lessonId) => lessonId is not null && ByLesson.TryGetValue(lessonId, out var ids) ? ids : [];

    /// <summary>The lessons that have charts (tests).</summary>
    public static IEnumerable<string> Lessons => ByLesson.Keys;

    /// <summary>The folder of the charts in a local copy.</summary>
    public static string Folder(string localCopy) => Path.Combine(localCopy, "charts");

    /// <summary>The file of a chart in a local copy, or null.</summary>
    public static string? FileOf(string localCopy, string id)
    {
        if (!All.Any(c => c.Id == id)) return null;
        foreach (var extension in new[] { ".png", ".jpg" })
            if (File.Exists(Path.Combine(Folder(localCopy), id + extension))) return Path.Combine(Folder(localCopy), id + extension);
        return null;
    }

    /// <summary>
    /// The charts of a local copy. None when the lesson charts are missing (base DVD): the legend alone does not make the
    /// Charts tab appear.
    /// </summary>
    public static IReadOnlyList<Chart> Available(string localCopy)
    {
        var present = All.Where(c => FileOf(localCopy, c.Id) is not null).ToList();
        return present.Any(c => c.Id != "legend") ? present : [];
    }

    /// <summary>
    /// Copies the charts of an FSX folder (charts\Lessons and charts\legend.jpg) into <paramref name="localCopy"/>\charts:
    /// GIFs become PNG (the MSFS panel may not read GIF), charts printed sideways are turned upright. Returns the number of charts.
    /// </summary>
    public static int Copy(string fsxRoot, string localCopy, Action<string>? log = null)
    {
        var copied = 0;
        foreach (var chart in All)
        {
            var source = chart.Id == "legend"
                ? FsxInstallation.ResolveCaseInsensitive(fsxRoot, Path.Combine("charts", "legend.jpg"))
                : new[] { ".gif", ".jpg", ".png" }.Select(e => FsxInstallation.ResolveCaseInsensitive(fsxRoot, Path.Combine("charts", "Lessons", chart.Id + e)))
                    .FirstOrDefault(p => p is not null);
            if (source is null) continue;
            Directory.CreateDirectory(Folder(localCopy));
            try
            {
                var jpeg = Path.GetExtension(source).Equals(".jpg", StringComparison.OrdinalIgnoreCase);
                var target = Path.Combine(Folder(localCopy), chart.Id + (jpeg ? ".jpg" : ".png"));
                if (jpeg && chart.QuarterTurns == 0) File.Copy(source, target, overwrite: true);
                else
                {
                    using var image = SKBitmap.Decode(source) ?? throw new InvalidDataException("not an image");
                    using var upright = Turn(image, chart.QuarterTurns);
                    using var data = upright.Encode(jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, 90);
                    File.WriteAllBytes(target, data.ToArray());
                }
                File.SetAttributes(target, FileAttributes.Normal);
                copied++;
            }
            catch (Exception e) { log?.Invoke($"  chart {chart.Id}: {e.Message}"); }
        }
        return copied;
    }

    /// <summary>The image turned clockwise by quarter turns (a copy).</summary>
    private static SKBitmap Turn(SKBitmap image, int quarterTurns)
    {
        quarterTurns = ((quarterTurns % 4) + 4) % 4;
        var swap = quarterTurns % 2 == 1;
        var result = new SKBitmap(swap ? image.Height : image.Width, swap ? image.Width : image.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);
        canvas.Translate(result.Width / 2f, result.Height / 2f);
        canvas.RotateDegrees(90 * quarterTurns);
        canvas.Translate(-image.Width / 2f, -image.Height / 2f);
        canvas.DrawBitmap(image, 0, 0);
        return result;
    }
}
