using RodMachado.FsxAssets;
using RodMachado.Lessons;
using SkiaSharp;

namespace RodMachado.FsxAssets.Tests;

/// <summary>The FSX certificates (step 7): which are earned, copied by the setup, drawn with name and date.</summary>
public class CertificatesTests
{
    private static LogbookEntry Line(string id, string lessonId, string result, string difficulty, DateTime started) =>
        new(id, FlightKinds.Lesson, lessonId, lessonId, started, started.AddMinutes(30), 1800, result, result, difficulty, null, null, null, 1, null);

    [Fact]
    public void EarnedFromTheLogbookTheFirstPassAtNormalBeforeEasy()
    {
        var logbook = new[]
        {
            Line("a", "Student_Lesson07", "completed", "Normal", new DateTime(2026, 11, 20)),
            Line("b", "Student_Lesson07", "completed", "Normal", new DateTime(2026, 11, 25)),
            Line("c", "Private_Checkride", "failed", "Normal", new DateTime(2026, 11, 26)),
            Line("d", "Private_Checkride", "passed", "Easy", new DateTime(2026, 11, 27)),
            Line("e", "Private_Checkride", "passed", "Normal", new DateTime(2026, 12, 1)),
            Line("f", "Instrument_Checkride", "passed", "Easy", new DateTime(2026, 12, 2)),
            Line("g", "Commercial_Checkride", "interrupted", "Normal", new DateTime(2026, 12, 3)),
            Line("h", "Student_Lesson06a", "completed", "Normal", new DateTime(2026, 12, 4)),
        };
        var earned = Certificates.EarnedIn(logbook);
        Assert.Equal(["solo", "private", "instrument"], earned.Select(e => e.Certificate.Kind));
        Assert.Equal(("a", false), (earned[0].FlightId, earned[0].Easy));
        Assert.Equal(("e", false), (earned[1].FlightId, earned[1].Easy));      // the normal pass wins over the earlier Easy one
        Assert.Equal(("f", true), (earned[2].FlightId, earned[2].Easy));       // only in Easy: marked
    }

    [Fact]
    public void TheSetupCopiesTheImagesAndTheyAreDrawnWithNameAndDate()
    {
        var root = Path.Combine(Path.GetTempPath(), "rml-cert-" + Guid.NewGuid().ToString("N"));
        try
        {
            var uires = Path.Combine(root, "fsx", "uires");
            Directory.CreateDirectory(uires);
            using (var bitmap = new SKBitmap(640, 480))
            {
                using (var canvas = new SKCanvas(bitmap)) canvas.Clear(SKColors.White);
                using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);   // SkiaSharp reads it whatever the extension
                File.WriteAllBytes(Path.Combine(uires, "GSIMGCERTIF_SOLO.BMP"), data.ToArray());
                File.WriteAllBytes(Path.Combine(uires, "gsimgcertif_privpilot.bmp"), data.ToArray());
            }
            var local = Path.Combine(root, "copy");
            Assert.Equal(2, Certificates.Copy(Path.Combine(root, "fsx"), local));
            Assert.True(File.Exists(Path.Combine(local, "certificates", "solo.png")));

            var solo = Certificates.Of("solo")!;
            var png = Certificates.Render(local, solo, "Jane Doe", new DateTime(2026, 12, 7), false);
            using (var image = SKBitmap.Decode(png))
            {
                Assert.Equal((1280, 960), (image.Width, image.Height));
                // something was written on the name line and under "Chief Examiner"
                Assert.Contains(Enumerable.Range(solo.LineX0 * 2, (solo.LineX1 - solo.LineX0) * 2), x => image.GetPixel(x, (solo.LineY - 12) * 2) != SKColors.White);
                Assert.Contains(Enumerable.Range((solo.DateX - 40) * 2, 160), x => image.GetPixel(x, (solo.DateY - 4) * 2) != SKColors.White);
            }
            var pdf = Certificates.Render(local, solo, "Jane Doe", new DateTime(2026, 12, 7), true, pdf: true);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void FileNamesAndDiscFiles()
    {
        Assert.Equal("Private Pilot - Ja_ne D_oe - 2026-12-07.png", Certificates.FileName(Certificates.Of("private")!, " Ja/ne D:oe ", new DateTime(2026, 12, 7), "png"));
        Assert.Equal("First Solo Flight - 2026-12-07.pdf", Certificates.FileName(Certificates.Of("solo")!, null, new DateTime(2026, 12, 7), "pdf"));
        Assert.True(Certificates.IsWanted(Path.Combine("uires", "gsimgcertif_airtransport.bmp")));
        Assert.False(Certificates.IsWanted(Path.Combine("uires", "gsimgcertif_airtransport_thumb.bmp")));
    }
}
