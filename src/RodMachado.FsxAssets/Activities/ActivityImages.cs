using System.Globalization;
using RodMachado.Lessons;
using SkiaSharp;

namespace RodMachado.FsxAssets.Activities;

/// <summary>
/// The pictures of an activity in the MSFS 2024 menu (5/12, draft "A"): a chart of the lesson area with the start,
/// the level colour, the level and lesson number, the title and Rod in a small round frame.
/// <list type="bullet">
/// <item>briefing.jpg / loading.jpg 3840×2160: the background of the activity page (the left side stays dark: MSFS puts the
/// briefing text there) and of the loading screen;</item>
/// <item>Activity_Widget.jpg 816×626: the card in the list.</item>
/// </list>
/// The chart data are MSFS 2024's (msfs/charts/chartdata.json, read with SimConnect by the instructor's "chartdata"
/// command); the title and Rod's photo come from the user's FSX when the installer runs, so no Microsoft material is in
/// the repository.
/// </summary>
public static class ActivityImages
{
    public const int Width = 3840, Height = 2160, WidgetWidth = 816, WidgetHeight = 626;

    /// <param name="Label">"STUDENT PILOT · LESSON 1".</param>
    /// <param name="HeadingTrue">Of the aircraft at the start.</param>
    /// <param name="HeadingMagnetic">As Rod says it (FSX variation), shown in the start label; null = not shown.</param>
    /// <param name="StartAirport">On the ground: the airport of the start, shown instead of altitude and heading.</param>
    public sealed record Art(string Label, string Title, SKColor Color, double Lat, double Lon, double HeadingTrue,
        double? HeadingMagnetic, double AltitudeFt, bool OnGround, string? StartAirport = null);

    /// <summary>The colour of each level (draft A: Student green).</summary>
    public static SKColor LevelColor(string level) => level switch
    {
        "Student Pilot" => new SKColor(70, 190, 120),
        "Private Pilot" => new SKColor(80, 160, 235),
        "Instrument Rating" => new SKColor(165, 125, 235),
        "Commercial Pilot" => new SKColor(240, 160, 60),
        "Airline Transport Pilot" => new SKColor(235, 95, 95),
        _ => new SKColor(90, 200, 210),   // solo flights
    };

    /// <summary>"STUDENT PILOT · LESSON 6A", "INSTRUMENT RATING · CHECKRIDE", "SOLO FLIGHT".</summary>
    public static string LabelFor(LessonDefinition lesson)
    {
        if (!lesson.Scripted) return "SOLO FLIGHT";
        var part = lesson.Id[(lesson.Id.IndexOf('_') + 1)..];
        var number = part.StartsWith("Lesson", StringComparison.OrdinalIgnoreCase)
            ? "LESSON " + part[6..].TrimStart('0').ToUpperInvariant()
            : part.ToUpperInvariant();
        return $"{lesson.Level.ToUpperInvariant()}  ·  {number}";
    }

    /// <summary>The title without "Student Lesson 1:" (whatever the language: the text after the first colon).</summary>
    public static string TitleFor(string menuTitle)
    {
        var colon = menuTitle.IndexOf(':');
        return colon >= 0 && colon < menuTitle.Length - 1 ? menuTitle[(colon + 1)..].Trim() : menuTitle.Trim();
    }

    /// <summary>Writes briefing.jpg, loading.jpg and Activity_Widget.jpg in <paramref name="imagesFolder"/>.</summary>
    public static void Write(string imagesFolder, Art art, MapData chart, byte[]? portraitJpeg)
    {
        Directory.CreateDirectory(imagesFolder);
        using (var briefing = Briefing(art, chart, portraitJpeg))
        {
            Save(briefing, Path.Combine(imagesFolder, "briefing.jpg"));
            Save(briefing, Path.Combine(imagesFolder, "loading.jpg"));
        }
        using var widget = Widget(art, chart);
        Save(widget, Path.Combine(imagesFolder, "Activity_Widget.jpg"));
    }

    private static void Save(SKImage image, string path)
    {
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        using var file = File.Create(path);
        data.SaveTo(file);
    }

    // ------------------------------------------------------------------ the two pictures

    public static SKImage Briefing(Art art, MapData chart, byte[]? portraitJpeg)
    {
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        Background(canvas, Width, Height, art.Color, 0.55f, 0.45f, 1500);
        var map = new Projection(art.Lat, art.Lon, 2900, 760, 55);
        Chart(canvas, map, chart, Width, Height, 1f, art.StartAirport);
        Start(canvas, map, art, 1f);

        // dark on the left (MSFS's briefing text) and under the titles
        using (var shade = new SKPaint())
        {
            shade.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(1700, 0),
                [Base.WithAlpha(235), Base.WithAlpha(0)], SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 0, 1700, Height, shade);
            canvas.SaveLayer();
            shade.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 1000), new SKPoint(0, 1350),
                [Base.WithAlpha(0), Base.WithAlpha(225)], SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 1000, Width, Height - 1000, shade);
            using var fade = new SKPaint { BlendMode = SKBlendMode.DstIn };
            fade.Shader = SKShader.CreateLinearGradient(new SKPoint(2000, 0), new SKPoint(2900, 0),
                [SKColors.Black, SKColors.Black.WithAlpha(0)], SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 1000, Width, Height - 1000, fade);
            canvas.Restore();
        }

        Titles(canvas, art, 1150, 1180, Width - 1150 - 120, 1f);
        if (portraitJpeg is not null) Rod(canvas, portraitJpeg, art.Color, 1210, 1720, 300);
        using (var note = Text(Fonts.Regular, 34, new SKColor(90, 105, 125)))
            canvas.DrawText("Chart: MSFS 2024 navigation data  ·  not for navigation", Width - 1080, Height - 50, note.Font, note.Paint);
        return surface.Snapshot();
    }

    public static SKImage Widget(Art art, MapData chart)
    {
        using var surface = SKSurface.Create(new SKImageInfo(WidgetWidth, WidgetHeight, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        Background(canvas, WidgetWidth, WidgetHeight, art.Color, 0.6f, 0.35f, 420);
        var map = new Projection(art.Lat, art.Lon, 500, 230, 22);
        Chart(canvas, map, chart, WidgetWidth, WidgetHeight, 0.4f);
        Start(canvas, map, art, 0.45f, label: false);
        using (var shade = new SKPaint())
        {
            shade.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 380), new SKPoint(0, 500),
                [Base.WithAlpha(0), Base.WithAlpha(235)], SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 380, WidgetWidth, WidgetHeight - 380, shade);
        }
        Titles(canvas, art, 36, 500, WidgetWidth - 60, 0.36f, subtitle: false);
        return surface.Snapshot();
    }

    // ------------------------------------------------------------------ pieces

    private static readonly SKColor Base = new(8, 14, 28);

    private static void Background(SKCanvas canvas, int w, int h, SKColor color, float cx, float cy, float radius)
    {
        canvas.Clear(Base);
        using var glow = new SKPaint();
        // the level colour glowing behind the chart (draft A: a blurred ellipse at 35 %)
        glow.Shader = SKShader.CreateRadialGradient(new SKPoint(w * cx, h * cy), radius,
            [color.WithAlpha(90), color.WithAlpha(40), color.WithAlpha(0)], [0f, 0.55f, 1f], SKShaderTileMode.Clamp);
        canvas.DrawRect(0, 0, w, h, glow);
    }

    /// <summary>Equirectangular around the start: <paramref name="scale"/> pixels per nautical mile.</summary>
    private sealed record Projection(double Lat0, double Lon0, float X0, float Y0, float Scale)
    {
        public SKPoint At(double lat, double lon) => new(
            X0 + (float)((lon - Lon0) * 60 * Math.Cos(Lat0 * Math.PI / 180) * Scale),
            Y0 - (float)((lat - Lat0) * 60 * Scale));
    }

    private static void Chart(SKCanvas canvas, Projection map, MapData chart, int w, int h, float s, string? startAirport = null)
    {
        using var grid = Stroke(new SKColor(22, 36, 56), 3 * s);
        for (var k = -60; k <= 60; k++)
        {
            var lat = Math.Round(map.Lat0 * 6) / 6 + k / 6.0;
            var y = map.At(lat, map.Lon0).Y;
            if (y >= 0 && y <= h) canvas.DrawLine(0, y, w, y, grid);
            var lon = Math.Round(map.Lon0 * 6) / 6 + k / 6.0;
            var x = map.At(map.Lat0, lon).X;
            if (x >= 0 && x <= w) canvas.DrawLine(x, 0, x, h, grid);
        }

        foreach (var airport in chart.Airports)
        {
            var p = map.At(airport.Lat, airport.Lon);
            if (p.X < -300 || p.X > w + 300 || p.Y < -300 || p.Y > h + 300) continue;
            var land = airport.Runways.Where(r => !r.Water).ToList();
            if (land.Count == 0) continue;
            var big = land.Max(r => r.LengthM) > 1200;
            using var runway = Stroke(big ? new SKColor(150, 185, 215) : new SKColor(90, 120, 150), (big ? 16 : 8) * s);
            foreach (var r in land)
            {
                var c = map.At(r.Lat, r.Lon);
                var half = (float)(r.LengthM / 1852 * map.Scale / 2);
                var h0 = r.HeadingTrue * Math.PI / 180;
                var dx = (float)(Math.Sin(h0) * half); var dy = (float)(Math.Cos(h0) * half);
                canvas.DrawLine(c.X - dx, c.Y + dy, c.X + dx, c.Y - dy, runway);
            }
            if (!big) continue;
            using var ring = Stroke(new SKColor(110, 150, 190), 5 * s);
            canvas.DrawCircle(p, 110 * s, ring);
            if (s < 0.5f || airport.Icao == startAirport) continue;   // the card is too small for the names; the start names it
            using var name = Text(Fonts.Bold, 54 * s, new SKColor(170, 200, 225));
            canvas.DrawText(airport.Icao, p.X + 125 * s, p.Y + 18 * s, name.Font, name.Paint);
        }

        foreach (var navaid in chart.Navaids)
        {
            var p = map.At(navaid.Lat, navaid.Lon);
            if (p.X < 0 || p.X > w || p.Y < 0 || p.Y > h) continue;
            if (navaid.Kind == "VOR")
            {
                var color = new SKColor(90, 170, 220);
                using var hex = Stroke(color, 6 * s);
                using var path = new SKPath();
                for (var i = 0; i < 6; i++)
                {
                    var a = i * Math.PI / 3;
                    var q = new SKPoint(p.X + (float)(40 * s * Math.Cos(a)), p.Y + (float)(40 * s * Math.Sin(a)));
                    if (i == 0) path.MoveTo(q); else path.LineTo(q);
                }
                path.Close();
                canvas.DrawPath(path, hex);
                if (s >= 0.5f)
                {
                    using var name = Text(Fonts.Bold, 42 * s, color);
                    canvas.DrawText(navaid.Ident, p.X + 50 * s, p.Y + 55 * s, name.Font, name.Paint);
                }
            }
            else if (navaid.Kind == "NDB")
            {
                var color = new SKColor(170, 110, 170);
                using var ring = Stroke(color, 3 * s);
                foreach (var r in new[] { 18f, 32f, 46f }) canvas.DrawCircle(p, r * s, ring);
                if (s >= 0.5f)
                {
                    using var name = Text(Fonts.Bold, 40 * s, color);
                    canvas.DrawText(navaid.Ident, p.X + 55 * s, p.Y + 45 * s, name.Font, name.Paint);
                }
            }
        }
    }

    // the aircraft seen from above, nose up (rotated to the heading)
    private static readonly (float X, float Y)[] Aircraft =
    [
        (0, -80), (9, -55), (9, -15), (75, 10), (75, 25), (9, 15), (6, 50), (28, 65), (28, 75), (0, 70),
        (-28, 75), (-28, 65), (-6, 50), (-9, 15), (-75, 25), (-75, 10), (-9, -15), (-9, -55),
    ];

    private static void Start(SKCanvas canvas, Projection map, Art art, float s, bool label = true)
    {
        var p = new SKPoint(map.X0, map.Y0);
        var h = art.HeadingTrue * Math.PI / 180;
        float sin = (float)Math.Sin(h), cos = (float)Math.Cos(h);
        if (!art.OnGround)
        {
            using var dash = Stroke(art.Color, 8 * s);
            dash.PathEffect = SKPathEffect.CreateDash([35 * s, 25 * s], 0);
            canvas.DrawLine(p.X + 130 * s * sin, p.Y - 130 * s * cos, p.X + 1100 * s * sin, p.Y - 1100 * s * cos, dash);
        }
        using (var ring = Stroke(art.Color, 6 * s)) canvas.DrawCircle(p, 120 * s, ring);
        using (var path = new SKPath())
        {
            for (var i = 0; i < Aircraft.Length; i++)
            {
                var (x, y) = (Aircraft[i].X * s, Aircraft[i].Y * s);
                var q = new SKPoint(p.X + x * cos - y * sin, p.Y + x * sin + y * cos);
                if (i == 0) path.MoveTo(q); else path.LineTo(q);
            }
            path.Close();
            using var fill = new SKPaint { Color = new SKColor(240, 244, 248), IsAntialias = true };
            canvas.DrawPath(path, fill);
        }
        if (!label) return;
        var text = art.OnGround
            ? "START" + (art.StartAirport is null ? "" : "  " + art.StartAirport)
            : string.Create(CultureInfo.InvariantCulture, $"START  {Math.Round(art.AltitudeFt / 100) * 100:#,0} ft") +
              (art.HeadingMagnetic is { } m ? $"  ·  HDG {((int)Math.Round(m) + 359) % 360 + 1:000}" : "");
        using var paint = Text(Fonts.Bold, 52, art.Color);
        // beside the ring, or under it when it would leave the picture
        var width = paint.Font.MeasureText(text);
        if (p.X + 140 + width <= Width - 60) canvas.DrawText(text, p.X + 140, p.Y - 80, paint.Font, paint.Paint);
        else canvas.DrawText(text, Math.Min(p.X - width / 2, Width - 60 - width), p.Y + 200, paint.Font, paint.Paint);
    }

    private static void Titles(SKCanvas canvas, Art art, float x, float y, float maxWidth, float s, bool subtitle = true)
    {
        // draft A at 4K (s = 1): bar 16x330, label 84, title 150 (top +100), subtitle 48 (top +290)
        var left = x + 60 * s;
        var width = maxWidth - 60 * s;
        float labelSize = 84 * s, titleSize = 150 * s;

        // a long title: smaller, then on two lines; the block grows upwards, the subtitle and Rod stay where they are
        var lines = new List<string> { art.Title };
        var size = Fit(Fonts.Bold, art.Title, titleSize, width);
        if (size < titleSize * 0.75f && art.Title.Contains(' '))
        {
            var words = art.Title.Split(' ');
            var best = 1;
            for (var i = 1; i < words.Length; i++)
                if (Math.Abs(string.Join(' ', words[..i]).Length - art.Title.Length / 2.0) <
                    Math.Abs(string.Join(' ', words[..best]).Length - art.Title.Length / 2.0)) best = i;
            lines = [string.Join(' ', words[..best]), string.Join(' ', words[best..])];
            size = lines.Min(l => Fit(Fonts.Bold, l, titleSize * 0.8f, width));
        }
        var extra = (lines.Count - 1) * size * 1.15f;
        var top = y - extra;

        using (var bar = new SKPaint { Color = art.Color })
            canvas.DrawRect(x, top, Math.Max(5, 16 * s), (subtitle ? 330 : 230) * s + extra, bar);
        using (var label = Text(Fonts.CondensedBold, Fit(Fonts.CondensedBold, art.Label, labelSize, width), art.Color))
            canvas.DrawText(art.Label, left, top + labelSize * 0.8f, label.Font, label.Paint);
        using (var title = Text(Fonts.Bold, size, new SKColor(240, 244, 248)))
            for (var i = 0; i < lines.Count; i++)
                canvas.DrawText(lines[i], left, y + 100 * s + titleSize * 0.82f - (lines.Count - 1 - i) * size * 1.15f,
                    title.Font, title.Paint);
        if (!subtitle) return;
        using var sub = Text(Fonts.Regular, 48 * s, new SKColor(150, 165, 185));
        canvas.DrawText("Learning Center  ·  from your FSX", left, y + 330 * s, sub.Font, sub.Paint);
    }

    /// <summary>The size that fits the width (long titles shrink, never below 60 %).</summary>
    private static float Fit(SKTypeface face, string text, float size, float width)
    {
        using var font = new SKFont(face, size);
        var measured = font.MeasureText(text);
        return measured <= width ? size : Math.Max(size * 0.6f, size * width / measured);
    }

    private static void Rod(SKCanvas canvas, byte[] portraitJpeg, SKColor color, float x, float y, float size)
    {
        using var portrait = SKBitmap.Decode(portraitJpeg);
        if (portrait is null) return;
        var centre = new SKPoint(x + size / 2, y + size / 2);
        using (var ring = Stroke(color, 8)) canvas.DrawCircle(centre, size / 2 + 8, ring);
        canvas.Save();
        using (var clip = new SKPath())
        {
            clip.AddCircle(centre.X, centre.Y, size / 2);
            canvas.ClipPath(clip, antialias: true);
        }
        using (var image = SKImage.FromBitmap(portrait))
            canvas.DrawImage(image, new SKRect(x, y, x + size, y + size), new SKSamplingOptions(SKCubicResampler.Mitchell));
        canvas.Restore();
        using var name = Text(Fonts.Bold, 64, new SKColor(235, 240, 245));
        canvas.DrawText("Rod Machado", x + size + 40, centre.Y - 12, name.Font, name.Paint);
        using var role = Text(Fonts.Regular, 46, new SKColor(160, 175, 195));
        canvas.DrawText("Your flight instructor", x + size + 40, centre.Y + 58, role.Font, role.Paint);
    }

    // ------------------------------------------------------------------ drawing helpers

    private static SKPaint Stroke(SKColor color, float width) => new()
    {
        Color = color, StrokeWidth = width, Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeCap = SKStrokeCap.Round,
    };

    private sealed class TextPaint(SKTypeface face, float size, SKColor color) : IDisposable
    {
        public SKFont Font { get; } = new(face, size) { Edging = SKFontEdging.Antialias, Subpixel = true };
        public SKPaint Paint { get; } = new() { Color = color, IsAntialias = true };
        public void Dispose() { Font.Dispose(); Paint.Dispose(); }
    }

    private static TextPaint Text(SKTypeface face, float size, SKColor color) => new(face, size, color);

    /// <summary>DejaVu (Bitstream Vera licence, Fonts/LICENSE-DejaVu.txt), embedded: the same look on every PC.</summary>
    private static class Fonts
    {
        public static readonly SKTypeface Regular = Load("DejaVuSans.ttf");
        public static readonly SKTypeface Bold = Load("DejaVuSans-Bold.ttf");
        public static readonly SKTypeface CondensedBold = Load("DejaVuSansCondensed-Bold.ttf");

        private static SKTypeface Load(string name)
        {
            using var stream = typeof(ActivityImages).Assembly.GetManifestResourceStream("Fonts." + name);
            if (stream is null) return SKTypeface.Default;
            using var data = SKData.Create(stream);
            return SKTypeface.FromData(data) ?? SKTypeface.Default;
        }
    }
}
