using System.Globalization;
using RodMachado.Lessons;
using SkiaSharp;

namespace RodMachado.FsxAssets;

/// <summary>
/// Step 9 (7/12): the printable summary of a saved flight, a PDF (A4 portrait) in Documents\FSX Learning Center\Flights:
/// the line of the logbook (pilot, aircraft, from/to, result, hours), the path seen from above with the airports of
/// MSFS around it, the altitude profile with the ground, and for a lesson Rod's notes and the notices.
/// </summary>
public static class FlightSummary
{
    private const float PageW = 595, PageH = 842, Margin = 40;
    private static readonly SKColor Ink = new(0x10, 0x20, 0x4a), Soft = new(0x5a, 0x66, 0x80), Frame = new(0x20, 0x29, 0x7b),
        Path = new(0xe0, 0x18, 0x18), Ground = new(0xe4, 0x8a, 0x00), Airport = new(0xb0, 0x10, 0x8c), Grid = new(0xd0, 0xd6, 0xe4);
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static byte[] Render(SavedFlight f, LogbookEntry? entry, string? pilot, MapData? map)
    {
        using var stream = new MemoryStream();
        using (var document = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = FlightExport.NameOf(f), Creator = ModInfo.LongName, Producer = ModInfo.LongName,
        }))
        {
            using var regular = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Normal) ?? SKTypeface.Default;
            using var bold = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold) ?? SKTypeface.Default;
            var page = new Pager(document, regular, bold, f);
            Header(page, f, pilot);
            Facts(page, f, entry, pilot);
            if (f.Track.Count > 1)
            {
                page.Need(220);
                DrawPath(page.Canvas, new SKRect(Margin, page.Y, PageW - Margin, page.Y + 210), f.Track, map, regular);
                page.Y += 218;
                page.Need(115);
                DrawProfile(page.Canvas, new SKRect(Margin, page.Y, PageW - Margin, page.Y + 105), f.Track, regular);
                page.Y += 112;
            }
            if (f.Detail.Length > 0) { page.Section("Result"); page.Paragraph(f.Detail); }
            if (f.RodLines.Count > 0) { page.Section("Rod's notes"); foreach (var line in f.RodLines) page.Paragraph("• " + line); }
            if (f.Warnings.Count > 0) { page.Section("Notices"); foreach (var w in f.Warnings) page.Paragraph($"{w.Count}× {w.Text}"); }
            page.End();
        }
        return stream.ToArray();
    }

    private static void Header(Pager page, SavedFlight f, string? pilot)
    {
        page.Text(ModInfo.LongName + " · Flight summary", 9, Soft, false);
        page.Y += 4;
        page.Text(FlightExport.NameOf(f), 18, Frame, true);
        page.Y += 2;
        var duration = TimeSpan.FromSeconds(f.DurationSeconds);
        page.Text($"{f.Started.ToString("dddd d MMMM yyyy, HH:mm", Inv)} · {(int)duration.TotalHours}:{duration.Minutes:00} h", 10, Soft, false);
        page.Y += 6;
        using var line = new SKPaint { Color = Frame, StrokeWidth = 1.2f, IsAntialias = true };
        page.Canvas.DrawLine(Margin, page.Y, PageW - Margin, page.Y, line);
        page.Y += 12;
    }

    private static void Facts(Pager page, SavedFlight f, LogbookEntry? entry, string? pilot)
    {
        var stats = entry?.Stats ?? f.Stats ?? FlightStats.Of(f.Track, f.SimUtcStart);
        string H(double seconds) => (seconds / 3600).ToString("0.0", Inv);
        var rows = new List<(string, string)>
        {
            ("Pilot", string.IsNullOrWhiteSpace(pilot) ? "-" : pilot!),
            ("Aircraft", entry?.Aircraft ?? f.Aircraft ?? "-"),
            ("From", entry?.Departure ?? f.Departure ?? "-"),
            ("To", entry?.Arrival ?? f.Arrival ?? "-"),
            ("Result", f.Kind == FlightKinds.Free ? "Free flight" : f.ResultTitle),
            ("Difficulty", f.Kind == FlightKinds.Free ? "-" : f.Difficulty),
            ("Landings", (entry?.Landings ?? stats.Landings).ToString(Inv)),
            ("Distance", stats.DistanceNm.ToString("0.0", Inv) + " nm"),
            ("Max altitude", stats.MaxAltitudeFeet.ToString("#,0", Inv) + " ft"),
            ("Max airspeed", stats.MaxIasKnots.ToString("0", Inv) + " kt"),
            ("Hours: day / night / instruments", stats.Timed
                ? $"{H(Math.Max(0, stats.AirborneSeconds - stats.NightSeconds))} / {H(stats.NightSeconds)} / {H(stats.InstrumentSeconds)}"
                : $"{H(stats.AirborneSeconds)} / 0.0 / 0.0 (saved before the logbook)"),
            ("Total time", H(f.DurationSeconds) + " h"),
        };
        // two columns of label and value
        const float col = (PageW - 2 * Margin) / 2;
        for (var i = 0; i < rows.Count; i += 2)
        {
            page.Need(16);
            for (var j = 0; j < 2 && i + j < rows.Count; j++)
            {
                var (label, value) = rows[i + j];
                var x = Margin + j * col;
                page.TextAt(label, x, page.Y, 8.5f, Soft, false);
                page.TextAt(Fit(value, col - 8, page, 10.5f), x, page.Y + 12, 10.5f, Ink, true);
            }
            page.Y += 28;
        }
        page.Y += 4;
    }

    private static string Fit(string text, float width, Pager page, float size)
    {
        using var font = new SKFont(page.Bold, size);
        if (font.MeasureText(text) <= width) return text;
        while (text.Length > 1 && font.MeasureText(text + "…") > width) text = text[..^1];
        return text + "…";
    }

    // the path from above: flat around the centre (cos of the latitude), north up, the airports of MSFS in the box
    private static void DrawPath(SKCanvas c, SKRect box, IReadOnlyList<TrackPoint> track, MapData? map, SKTypeface face)
    {
        using var border = new SKPaint { Color = Frame, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, IsAntialias = true };
        using var fill = new SKPaint { Color = new SKColor(0xf6, 0xf8, 0xee) };
        c.DrawRect(box, fill);
        double minLat = track.Min(p => p.Lat), maxLat = track.Max(p => p.Lat), minLon = track.Min(p => p.Lon), maxLon = track.Max(p => p.Lon);
        var lat0 = (minLat + maxLat) / 2;
        var kx = Math.Cos(lat0 * Math.PI / 180);
        double w = Math.Max((maxLon - minLon) * kx, 0.02), h = Math.Max(maxLat - minLat, 0.02);
        var scale = Math.Min((box.Width - 30) / w, (box.Height - 30) / h);
        double cx = (minLon + maxLon) / 2, cy = lat0;
        SKPoint P(double lat, double lon) => new((float)(box.MidX + (lon - cx) * kx * scale), (float)(box.MidY - (lat - cy) * scale));
        c.Save();
        c.ClipRect(box);
        using var font = new SKFont(face, 7.5f);
        if (map is not null)
        {
            using var rwy = new SKPaint { Color = new SKColor(0x3c, 0x3c, 0x46), StrokeWidth = 2, IsAntialias = true };
            using var apt = new SKPaint { Color = Airport, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, IsAntialias = true };
            using var lbl = new SKPaint { Color = Airport, IsAntialias = true };
            foreach (var a in map.Airports)
            {
                var pa = P(a.Lat, a.Lon);
                if (!box.Contains(pa) || !a.Runways.Any(r => !r.Water)) continue;
                foreach (var r in a.Runways.Where(r => !r.Water))
                {
                    var half = r.LengthM / 1852 / 2 / 60;
                    var dLat = half * Math.Cos(r.HeadingTrue * Math.PI / 180);
                    var dLon = half * Math.Sin(r.HeadingTrue * Math.PI / 180) / Math.Cos(r.Lat * Math.PI / 180);
                    c.DrawLine(P(r.Lat + dLat, r.Lon + dLon), P(r.Lat - dLat, r.Lon - dLon), rwy);
                }
                c.DrawCircle(pa, 6, apt);
                c.DrawText(a.Icao, pa.X + 8, pa.Y - 4, font, lbl);
            }
        }
        using var path = new SKPath();
        path.MoveTo(P(track[0].Lat, track[0].Lon));
        foreach (var p in track.Skip(1)) path.LineTo(P(p.Lat, p.Lon));
        using var red = new SKPaint { Color = Path, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, IsAntialias = true, StrokeJoin = SKStrokeJoin.Round };
        c.DrawPath(path, red);
        using var dot = new SKPaint { Color = Ink, IsAntialias = true };
        c.DrawCircle(P(track[0].Lat, track[0].Lon), 3, dot);
        using var end = new SKPaint { Color = Ink, Style = SKPaintStyle.Stroke, StrokeWidth = 1.2f, IsAntialias = true };
        c.DrawCircle(P(track[^1].Lat, track[^1].Lon), 4, end);
        c.Restore();
        c.DrawRect(box, border);
        // scale bar and north
        var nm = NiceNm(box.Width / 4 / scale * 60);
        var len = (float)(nm / 60 * scale);
        using var bar = new SKPaint { Color = Ink, StrokeWidth = 1, IsAntialias = true };
        c.DrawLine(box.Left + 10, box.Bottom - 10, box.Left + 10 + len, box.Bottom - 10, bar);
        c.DrawText($"{nm.ToString("0.#", Inv)} nm", box.Left + 14 + len, box.Bottom - 7, font, bar);
        c.DrawText("N ↑", box.Right - 22, box.Top + 12, font, bar);
    }

    private static double NiceNm(double v)
    {
        foreach (var n in new[] { 0.5, 1, 2, 5, 10, 20, 50, 100, 200, 500 }) if (n >= v * 0.6) return n;
        return 1000;
    }

    private static void DrawProfile(SKCanvas c, SKRect box, IReadOnlyList<TrackPoint> track, SKTypeface face)
    {
        using var border = new SKPaint { Color = Frame, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, IsAntialias = true };
        using var font = new SKFont(face, 7.5f);
        using var ink = new SKPaint { Color = Soft, IsAntialias = true };
        var dist = new double[track.Count];
        for (var i = 1; i < track.Count; i++)
        {
            var a = track[i - 1]; var b = track[i];
            var dx = (b.Lon - a.Lon) * 60 * Math.Cos((a.Lat + b.Lat) / 2 * Math.PI / 180); var dy = (b.Lat - a.Lat) * 60;
            dist[i] = dist[i - 1] + Math.Sqrt(dx * dx + dy * dy);
        }
        var total = Math.Max(dist[^1], 0.1);
        var top = Math.Max(500, track.Max(p => Math.Max(p.AltFeet, p.GroundFeet)) * 1.1);
        var bottom = Math.Min(0, track.Min(p => p.GroundFeet));
        var inner = new SKRect(box.Left + 34, box.Top + 6, box.Right - 6, box.Bottom - 16);
        float X(double d) => (float)(inner.Left + d / total * inner.Width);
        float Y(double ft) => (float)(inner.Bottom - (ft - bottom) / (top - bottom) * inner.Height);
        using var grid = new SKPaint { Color = Grid, StrokeWidth = 0.5f };
        var step = NiceFeet((top - bottom) / 4);
        for (var ft = Math.Ceiling(bottom / step) * step; ft <= top; ft += step)
        {
            c.DrawLine(inner.Left, Y(ft), inner.Right, Y(ft), grid);
            c.DrawText(ft.ToString("#,0", Inv), box.Left + 3, Y(ft) + 3, font, ink);
        }
        c.DrawText($"0 - {total.ToString("0.0", Inv)} nm", inner.Left, box.Bottom - 4, font, ink);
        using var groundPath = new SKPath();
        groundPath.MoveTo(X(0), inner.Bottom);
        for (var i = 0; i < track.Count; i++) groundPath.LineTo(X(dist[i]), Y(track[i].GroundFeet));
        groundPath.LineTo(X(total), inner.Bottom);
        groundPath.Close();
        using var groundFill = new SKPaint { Color = Ground.WithAlpha(90), IsAntialias = true };
        c.DrawPath(groundPath, groundFill);
        using var alt = new SKPath();
        alt.MoveTo(X(0), Y(track[0].AltFeet));
        for (var i = 1; i < track.Count; i++) alt.LineTo(X(dist[i]), Y(track[i].AltFeet));
        using var red = new SKPaint { Color = Path, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, IsAntialias = true };
        c.DrawPath(alt, red);
        c.DrawRect(box, border);
    }

    private static double NiceFeet(double v)
    {
        foreach (var n in new double[] { 100, 200, 500, 1000, 2000, 5000, 10000 }) if (n >= v) return n;
        return 20000;
    }

    /// <summary>Pages of the PDF: text flows to the next page with the header repeated small and the page number at the foot.</summary>
    private sealed class Pager(SKDocument document, SKTypeface regular, SKTypeface bold, SavedFlight flight)
    {
        public SKTypeface Bold => bold;
        public float Y;
        private SKCanvas? _canvas;
        private int _number;
        public SKCanvas Canvas => _canvas ??= Begin();

        private SKCanvas Begin()
        {
            var c = document.BeginPage(PageW, PageH);
            c.Clear(SKColors.White);
            _number++;
            Y = Margin;
            if (_number > 1)
            {
                _canvas = c;
                Text(FlightExport.NameOf(flight) + " (continued)", 9, Soft, false);
                Y += 8;
            }
            return c;
        }

        public void Need(float height)
        {
            _ = Canvas;
            if (Y + height <= PageH - Margin - 16) return;
            Foot();
            document.EndPage();
            _canvas = null;
            _ = Canvas;
        }

        private void Foot()
        {
            using var font = new SKFont(regular, 8);
            using var paint = new SKPaint { Color = Soft, IsAntialias = true };
            Canvas.DrawText($"{ModInfo.LongName} · page {_number}", Margin, PageH - Margin + 10, font, paint);
        }

        public void End() { Foot(); document.EndPage(); }

        public void Text(string text, float size, SKColor color, bool isBold)
        {
            Need(size + 4);
            Y += size;
            TextAt(text, Margin, Y - size, size, color, isBold);
            Y += 3;
        }

        public void TextAt(string text, float x, float top, float size, SKColor color, bool isBold)
        {
            using var font = new SKFont(isBold ? bold : regular, size);
            using var paint = new SKPaint { Color = color, IsAntialias = true };
            Canvas.DrawText(text, x, top + size, font, paint);
        }

        public void Section(string title)
        {
            Need(40);
            Y += 6;
            Text(title, 11, Frame, true);
            Y += 2;
        }

        // words wrapped on the width of the page
        public void Paragraph(string text)
        {
            const float size = 9.5f;
            using var font = new SKFont(regular, size);
            var width = PageW - 2 * Margin;
            var line = "";
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var next = line.Length == 0 ? word : line + " " + word;
                if (font.MeasureText(next) > width && line.Length > 0) { Text(line, size, Ink, false); line = (text.StartsWith('•') ? "   " : "") + word; }
                else line = next;
            }
            if (line.Length > 0) Text(line, size, Ink, false);
            Y += 2;
        }
    }
}
