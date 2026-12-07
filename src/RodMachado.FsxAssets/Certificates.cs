using System.Globalization;
using RodMachado.Lessons;
using SkiaSharp;

namespace RodMachado.FsxAssets;

/// <summary>
/// The FSX certificates (step 7, 7/12): the images of FSX (uires\gsimgcertif_*.bmp, 640 x 480) copied by the setup
/// from the user's FSX into the local copy, and given with the pilot's name and the date of the flight that earned them:
/// First Solo Flight (Student lesson 7 completed, FSX End(2)), Private Pilot (3), Instrument Rating (4), Commercial Pilot
/// (5), Airline Transport Pilot (6), the checkrides passed. The earned ones come from the logbook, so also the flights
/// saved before step 7 count.
/// </summary>
public static class Certificates
{
    /// <summary>
    /// A certificate: where its name goes (the line of the image: y and x from-to), where the date goes (centred under
    /// "Chief Examiner"), measured on the FSX images (640 x 480), and the ink of its titles.
    /// </summary>
    public sealed record Certificate(string Kind, string Title, string LessonId, string Image, int LineY, int LineX0, int LineX1,
        int DateX, int DateY, string Ink);

    public static readonly IReadOnlyList<Certificate> All =
    [
        new("solo", "First Solo Flight", "Student_Lesson07", "gsimgcertif_solo", 226, 208, 560, 497, 414, "#1c2468"),
        new("private", "Private Pilot", "Private_Checkride", "gsimgcertif_privpilot", 227, 135, 487, 465, 405, "#5a1020"),
        new("instrument", "Instrument Rating", "Instrument_Checkride", "gsimgcertif_instrument", 221, 140, 492, 470, 405, "#3e4210"),
        new("commercial", "Commercial Pilot", "Commercial_Checkride", "gsimgcertif_commercial", 220, 188, 540, 460, 436, "#18382a"),
        new("atp", "Airline Transport Pilot", "ATP_Checkride", "gsimgcertif_airtransport", 221, 200, 552, 420, 429, "#5a4214"),
    ];

    public static Certificate? Of(string kind) => All.FirstOrDefault(c => c.Kind == kind);

    public static string Folder(string localCopy) => Path.Combine(localCopy, "certificates");

    public static string FileOf(string localCopy, Certificate c) => Path.Combine(Folder(localCopy), c.Kind + ".png");

    /// <summary>The disc files the setup takes (uires\gsimgcertif_*.bmp, without the thumbnails).</summary>
    public static bool IsWanted(string relative) =>
        All.Any(c => string.Equals(relative, Path.Combine("uires", c.Image + ".bmp"), StringComparison.OrdinalIgnoreCase));

    /// <summary>Copies the certificate images of FSX into the local copy as PNG. Returns how many.</summary>
    public static int Copy(string fsxRoot, string localCopy, Action<string>? log = null)
    {
        var copied = 0;
        foreach (var c in All)
        {
            var source = FsxInstallation.ResolveCaseInsensitive(fsxRoot, Path.Combine("uires", c.Image + ".bmp"));
            if (source is null) continue;
            try
            {
                Directory.CreateDirectory(Folder(localCopy));
                using var image = SKBitmap.Decode(source) ?? throw new InvalidDataException("not an image");
                using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(FileOf(localCopy, c), data.ToArray());
                copied++;
            }
            catch (Exception e) { log?.Invoke($"  certificate {c.Kind}: {e.Message}"); }
        }
        return copied;
    }

    /// <summary>A certificate earned: the first flight that earned it (a pass at the normal tolerances before one in Easy).</summary>
    public sealed record Earned(Certificate Certificate, DateTime Date, bool Easy, string FlightId);

    public static IReadOnlyList<Earned> EarnedIn(IEnumerable<LogbookEntry> logbook)
    {
        var list = logbook.ToList();
        var earned = new List<Earned>();
        foreach (var c in All)
        {
            var passes = list.Where(e => e.Kind == FlightKinds.Lesson && e.LessonId == c.LessonId &&
                    (c.Kind == "solo" ? e.Result == "completed" : e.Result == "passed"))
                .OrderBy(e => e.Started).ToList();
            var normal = passes.FirstOrDefault(e => e.Difficulty != nameof(LessonDifficulty.Easy));
            var first = normal ?? passes.FirstOrDefault();
            if (first is not null) earned.Add(new Earned(c, first.Started, normal is null, first.Id));
        }
        return earned;
    }

    /// <summary>
    /// The certificate with the name on its line and the date in the bottom right corner, twice the size of the FSX image
    /// (sharp on today's screens): a PNG, or a one-page PDF (A4 landscape) when <paramref name="pdf"/>.
    /// </summary>
    public static byte[] Render(string localCopy, Certificate c, string? pilot, DateTime date, bool easy, bool pdf = false)
    {
        const float scale = 2;
        using var source = SKBitmap.Decode(FileOf(localCopy, c)) ?? throw new FileNotFoundException("certificate image", FileOf(localCopy, c));
        var w = (int)(source.Width * scale);
        var h = (int)(source.Height * scale);

        void Draw(SKCanvas canvas)
        {
            using (var paint = new SKPaint { IsAntialias = true })
            using (var image = SKImage.FromBitmap(source))
                canvas.DrawImage(image, new SKRect(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.CatmullRom), paint);
            var ink = SKColor.Parse(c.Ink);
            var name = string.IsNullOrWhiteSpace(pilot) ? "" : pilot.Trim();
            if (name.Length > 0)
            {
                using var typeface = SKTypeface.FromFamilyName("Times New Roman", SKFontStyle.BoldItalic) ?? SKTypeface.Default;
                var width = (c.LineX1 - c.LineX0) * scale;
                var size = 26 * scale;
                using var font = new SKFont(typeface, size);
                while (size > 12 * scale && font.MeasureText(name) > width - 8 * scale) { size -= scale; font.Size = size; }
                using var paint = new SKPaint { IsAntialias = true, Color = ink };
                var x = (c.LineX0 + c.LineX1) / 2f * scale - font.MeasureText(name) / 2;
                // above the line with its descenders too (7/12: a short name sat on the line): baseline = the line, less
                // a small gap and the font's descent
                var baseline = (c.LineY - 3) * scale - font.Metrics.Descent;
                canvas.DrawText(name, x, baseline, font, paint);
            }
            using (var typeface = SKTypeface.FromFamilyName("Times New Roman", SKFontStyle.Normal) ?? SKTypeface.Default)
            using (var font = new SKFont(typeface, 12 * scale))
            using (var paint = new SKPaint { IsAntialias = true, Color = ink })
            {
                var text = date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture) + (easy ? " (Easy)" : "");
                canvas.DrawText(text, c.DateX * scale - font.MeasureText(text) / 2, c.DateY * scale, font, paint);
            }
        }

        if (!pdf)
        {
            using var bitmap = new SKBitmap(w, h);
            using (var canvas = new SKCanvas(bitmap)) Draw(canvas);
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }
        // PDF: A4 landscape (842 x 595 pt), the certificate centred with a margin
        using var stream = new MemoryStream();
        using (var document = SKDocument.CreatePdf(stream))
        {
            const float pageW = 842, pageH = 595, margin = 36;
            var fit = Math.Min((pageW - 2 * margin) / w, (pageH - 2 * margin) / h);
            var canvas = document.BeginPage(pageW, pageH);
            canvas.Translate((pageW - w * fit) / 2, (pageH - h * fit) / 2);
            canvas.Scale(fit);
            Draw(canvas);
            document.EndPage();
            document.Close();
        }
        return stream.ToArray();
    }

    /// <summary>A file name for the saved certificate: "Private Pilot - Jane Doe - 2026-12-07.png".</summary>
    public static string FileName(Certificate c, string? pilot, DateTime date, string extension)
    {
        var who = string.IsNullOrWhiteSpace(pilot) ? "" : " - " + pilot.Trim();
        var name = $"{c.Title}{who} - {date:yyyy-MM-dd}.{extension}";
        foreach (var bad in Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*'])) name = name.Replace(bad, '_');
        return name;
    }
}
