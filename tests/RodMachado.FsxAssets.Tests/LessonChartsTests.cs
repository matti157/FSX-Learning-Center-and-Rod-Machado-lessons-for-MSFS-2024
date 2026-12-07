using RodMachado.FsxAssets;
using RodMachado.FsxAssets.Activities;
using SkiaSharp;

namespace RodMachado.FsxAssets.Tests;

/// <summary>The lesson charts of the Center (fasi finali §6).</summary>
public class LessonChartsTests
{
    [Fact]
    public void EveryLessonWithChartsIsALessonAndEveryChartIsKnown()
    {
        var lessons = LessonCatalog.Published.Select(l => l.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var charts = LessonCharts.All.Select(c => c.Id).ToHashSet();
        foreach (var lesson in LessonCharts.Lessons)
        {
            Assert.Contains(lesson, lessons);
            Assert.All(LessonCharts.For(lesson), id => Assert.Contains(id, charts));
        }
        Assert.Equal(["KPAE-VOR", "KPAE"], LessonCharts.For("Instrument_Lesson01"));
        Assert.Contains("GLASR-FOUR-ARRIVAL", LessonCharts.For("ATP_Lesson02"));
        Assert.Empty(LessonCharts.For("Instrument_Lesson03"));
        Assert.Empty(LessonCharts.For(null));
    }

    [Fact]
    public void TheChartsAreCopiedAsPngAndTheTabNeedsTheLessonCharts()
    {
        var fsx = Path.Combine(Path.GetTempPath(), "rml-charts-" + Guid.NewGuid().ToString("N"));
        var copy = fsx + "-copy";
        try
        {
            // a base DVD: no charts, or the legend only → no Charts tab
            Directory.CreateDirectory(Path.Combine(fsx, "Charts", "lessons"));
            Write(Path.Combine(fsx, "Charts", "legend.jpg"), 10, 20, SKEncodedImageFormat.Jpeg);
            Assert.Equal(1, LessonCharts.Copy(fsx, copy));
            Assert.Empty(LessonCharts.Available(copy));

            // Steam or Acceleration: the GIF charts (any case) become PNG, GLASR FOUR is turned upright
            Write(Path.Combine(fsx, "Charts", "lessons", "kpae.GIF"), 40, 60, SKEncodedImageFormat.Png);
            Write(Path.Combine(fsx, "Charts", "lessons", "GLASR-FOUR-ARRIVAL.gif"), 40, 60, SKEncodedImageFormat.Png);
            Assert.Equal(3, LessonCharts.Copy(fsx, copy));
            Assert.Equal(["KPAE", "GLASR-FOUR-ARRIVAL", "legend"], LessonCharts.Available(copy).Select(c => c.Id));
            Assert.EndsWith("KPAE.png", LessonCharts.FileOf(copy, "KPAE"));
            using var glasr = SKBitmap.Decode(LessonCharts.FileOf(copy, "GLASR-FOUR-ARRIVAL"));
            Assert.Equal((60, 40), (glasr.Width, glasr.Height));
            Assert.Null(LessonCharts.FileOf(copy, "../secret"));
        }
        finally
        {
            Folders.TryDelete(fsx);
            Folders.TryDelete(copy);
        }
    }

    /// <summary>The 16 charts of FSX, when they are there (needs FSX_ROOT with charts\Lessons).</summary>
    [Fact]
    public void TheChartsOfFsxAreAllKnown()
    {
        var root = Environment.GetEnvironmentVariable("FSX_ROOT");
        var folder = string.IsNullOrEmpty(root) ? null : FsxInstallation.ResolveFolderCaseInsensitive(root, Path.Combine("charts", "Lessons"));
        if (folder is null) return;
        var known = LessonCharts.All.Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.All(Directory.EnumerateFiles(folder), f => Assert.Contains(Path.GetFileNameWithoutExtension(f), known));
    }

    private static void Write(string path, int width, int height, SKEncodedImageFormat format)
    {
        // a GIF is not encodable with SkiaSharp: a PNG under a .gif name is decoded the same way
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Gray);
        using var data = bitmap.Encode(format, 90);
        File.WriteAllBytes(path, data.ToArray());
    }
}
