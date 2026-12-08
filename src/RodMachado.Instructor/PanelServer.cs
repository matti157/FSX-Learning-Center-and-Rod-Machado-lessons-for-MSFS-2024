using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RodMachado.Lessons;
using RodMachado.Msfs;
using RodMachado.FsxAssets;

namespace RodMachado.Instructor;

/// <summary>
/// The instructor's local web server (127.0.0.1 only) for the command center: the toolbar panel of MSFS shows its
/// page in an iframe; any browser on this PC can open it too (http://127.0.0.1:PORT/?t=TOKEN), e.g. on a second
/// monitor. /api/* needs the token of settings.json (the installer writes it into the panel's config.js).
/// </summary>
public sealed class PanelServer : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly int _port;

    private PanelServer(WebApplication app, int port)
    {
        _app = app;
        _port = port;
    }

    public string Url => $"http://127.0.0.1:{_port}/";

    /// <summary>Starts the server, or returns null (logged) when the port is busy or Kestrel cannot start.</summary>
    public static PanelServer? TryStart(LessonConsole console, int port, string token, string fsxRoot, FlightLog flights, Func<string> mapData,
                                       Action<string> log)
    {
        try
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
            builder.Logging.ClearProviders();
            builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);
            var app = builder.Build();
            Map(app, console, token, fsxRoot, mapData, flights, log);
            app.StartAsync().GetAwaiter().GetResult();
            log($"command center: http://127.0.0.1:{port}/?t={token}");
            return new PanelServer(app, port);
        }
        catch (Exception e)
        {
            log($"command center web server not started on port {port}: {e.Message}");
            return null;
        }
    }

    private static void Map(WebApplication app, LessonConsole console, string token, string fsxRoot, Func<string> mapData, FlightLog flights,
                            Action<string> log)
    {
        // an error in a request goes to the log with its stack (the users' reports, 8/12)
        app.Use(async (context, next) =>
        {
            try { await next(context); }
            catch (Exception e)
            {
                log($"[error] {context.Request.Method} {context.Request.Path}: {e}");
                throw;
            }
        });
        var fsWeb = Path.Combine(fsxRoot, "FSWeb");
        static string Title(RodMachado.FsxAssets.Activities.LessonDefinition l) => !l.Scripted
            ? RodMachado.FsxAssets.Activities.LessonCatalog.SoloTitle(l)
            : l.Id.Replace("_Lesson0", " lesson ").Replace("_Lesson", " lesson ").Replace("_Checkride", " checkride").Replace('_', ' ');
        bool Authorized(HttpContext c) =>
            string.Equals(c.Request.Query["t"].ToString(), token, StringComparison.Ordinal) ||
            string.Equals(c.Request.Headers["X-RML-Token"].ToString(), token, StringComparison.Ordinal);

        // the page and its assets (embedded in the instructor)
        app.MapGet("/", () => Asset("index.html"));
        foreach (var name in new[] { "app.css", "app.js", "analysis.js" })
            app.MapGet("/" + name, () => Asset(name));
        // the pictures of the themes (logos, backgrounds, controls cut from the uires bitmaps of FSX, FS2004, FS2002)
        app.MapGet("/img/{name}", (HttpContext c, string name) =>
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^[a-z0-9_]+\.(png|jpg)$")) return Results.NotFound();
            c.Response.Headers.CacheControl = "max-age=86400";
            return Asset("img." + name);
        });
        // the fonts of the page (DejaVu Sans and Sans Condensed, Latin subset): the MSFS panel has neither Tahoma nor Verdana,
        // and its own font has no degree sign nor accented letters (6/12: squares after the heading and in Italian text)
        app.MapGet("/fonts/{name}", (HttpContext c, string name) =>
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^rml-[a-z-]+\.ttf$")) return Results.NotFound();
            c.Response.Headers.CacheControl = "max-age=86400";
            return Asset("fonts." + name);
        });
        // the theme chosen in the setup or in the panel (settings.json): the page takes the look of FSX, FS2004 or FS2002
        // Commands, "Start with MSFS 2024" (step 2, 7/12): our entry in MSFS 2024's exe.xml, on by default; MSFS reads
        // exe.xml when it starts, so a change counts from the next start
        app.MapGet("/api/autostart", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            return Results.Json(new { on = RodMachado.FsxAssets.UserSettings.Load().AutoStart });
        });
        app.MapPost("/api/autostart", (HttpContext c, bool on) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var settings = RodMachado.FsxAssets.UserSettings.Load();
            settings.AutoStart = on;
            try { settings.Save(); } catch (IOException) { }
            var exe = File.Exists(ExeXml.InstalledExe) ? ExeXml.InstalledExe : Environment.ProcessPath ?? ExeXml.InstalledExe;
            foreach (var line in ExeXml.SetAutoStart(MsfsInstallation.Detect(), on, exe)) log("autostart: " + line);
            return Results.Json(new { on });
        });
        app.MapGet("/api/theme", (HttpContext c) =>
        {
            NoCache(c);
            var theme = (RodMachado.FsxAssets.UserSettings.Load().Theme ?? "FSX").ToLowerInvariant();
            return Results.Json(new { theme = theme is "fs2004" or "fs2002" ? theme : "fsx" });
        });
        // the theme changed from the Commands tab (6/12): saved for the panel and for the next setup
        app.MapPost("/api/theme", (HttpContext c, string theme) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var name = theme.ToLowerInvariant() switch { "fs2004" => "FS2004", "fs2002" => "FS2002", "fsx" => "FSX", _ => null };
            if (name is null) return Results.BadRequest();
            var settings = RodMachado.FsxAssets.UserSettings.Load();
            settings.Theme = name;
            settings.Save();
            return Results.Ok();
        });

        app.MapGet("/api/state", (HttpContext c, long? since) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            return Results.Json(new { status = console.Snapshot(), messages = console.Since(since ?? 0) });
        });

        // "Differences with FSX" tab: the blue notices of every lesson (LessonHints), lesson by lesson
        app.MapGet("/api/differences", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            return Results.Json(new
            {
                general = RodMachado.Lessons.LessonDifferences.General.Select(i => new { when = i.When, notice = i.Notice }),
                lessons = RodMachado.FsxAssets.Activities.LessonCatalog.Published.Select(l => new
                {
                    id = l.Id,
                    level = l.Level,
                    title = Title(l),
                    items = RodMachado.Lessons.LessonDifferences.For(l.Id).Select(i => new { when = i.When, notice = i.Notice }),
                }),
            });
        });

        // "Charts" tab (fasi finali §6): the lesson charts of the local copy, and those of each lesson. No charts (base DVD
        // without Acceleration): an empty list, and the page shows no tab
        app.MapGet("/api/charts", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            var available = RodMachado.FsxAssets.LessonCharts.Available(fsxRoot);
            var ids = available.Select(a => a.Id).ToHashSet();
            return Results.Json(new
            {
                charts = available.Select(a => new { id = a.Id, group = a.Group, title = a.Title }),
                lessons = RodMachado.FsxAssets.Activities.LessonCatalog.Published
                    .Select(l => new { id = l.Id, title = Title(l), charts = RodMachado.FsxAssets.LessonCharts.For(l.Id).Where(ids.Contains).ToList() })
                    .Where(l => l.charts.Count > 0),
            });
        });
        // the chart images (PNG or JPEG of the local copy), by id
        app.MapGet("/charts/{id}", (HttpContext c, string id) =>
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"^[A-Za-z0-9-]+$")
                || RodMachado.FsxAssets.LessonCharts.FileOf(fsxRoot, id) is not { } file) return Results.NotFound();
            c.Response.Headers.CacheControl = "max-age=3600";
            return Results.File(file, file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg");
        });

        // "Progression" tab: the phases of the lesson running, with Rod's sentences (the script's notes on them)
        app.MapGet("/api/progression", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            return Results.Json(new
            {
                lessonId = console.LessonId,
                phases = console.Phases.Select(p => new
                {
                    index = p.Index,
                    title = p.Title,
                    states = p.States.Count,
                    clips = p.Clips.Select(k => new { clip = k.Clip, note = k.Note }),
                }),
            });
        });

        app.MapPost("/api/command", (HttpContext c, string name, string? value) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            console.Enqueue(new ConsoleCommand(name, value));
            return Results.Ok();
        });

        // script errors of the page (the MSFS panel has no developer tools): in the instructor's console
        // state of the page (tab, text sizes, map view, documentation page...): the MSFS panel forgets everything when
        // it is closed, so it is kept by the instructor (%LOCALAPPDATA%\FsxLearningCenter\ui.json)
        var uiFile = Path.Combine(RodMachado.FsxAssets.UserSettings.DefaultFolder, "ui.json");
        app.MapGet("/api/ui", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            string json;
            try { json = File.Exists(uiFile) ? File.ReadAllText(uiFile) : "{}"; } catch (IOException) { json = "{}"; }
            return Results.Content(json, "application/json; charset=utf-8");
        });
        app.MapPost("/api/ui", async (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            using var reader = new StreamReader(c.Request.Body);
            var text = await reader.ReadToEndAsync();
            if (text.Length > 20_000) return Results.BadRequest();
            try { System.Text.Json.JsonDocument.Parse(text).Dispose(); } catch (System.Text.Json.JsonException) { return Results.BadRequest(); }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(uiFile)!);
                await File.WriteAllTextAsync(uiFile, text);
            }
            catch (IOException) { }
            return Results.Ok();
        });

        // the flown path, live (flight analysis tab during and after the lesson)
        app.MapGet("/api/track", (HttpContext c, int? from) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            var (epoch, points) = console.TrackFrom(from ?? 0);
            return Results.Json(new { epoch, from = from ?? 0, points });
        });

        // saved flights (FlightLog): the list, and one flight with its path
        app.MapGet("/api/flights", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            return Results.Json(flights.List());
        });
        app.MapGet("/api/flights/{id}", (HttpContext c, string id) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var path = flights.PathOf(id);
            return path is not null && File.Exists(path) ? Results.File(path, "application/json; charset=utf-8") : Results.NotFound();
        });

        // the logbook (step 6): every flight, newest first, with its hours as FSX shows them (one decimal) and whether its file
        // is still kept (Details: lessons 12 months, free flights 3 months)
        app.MapGet("/api/logbook", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            var nearest = FlightLog.NearestAirport;
            var rows = flights.Logbook.Entries.Reverse().Select(e => e.WithAirports(nearest)).Select(e =>
            {
                var total = e.DurationSeconds;
                var night = Math.Min(total, e.Stats?.NightSeconds ?? 0);
                var path = flights.PathOf(e.Id);
                return new
                {
                    id = e.Id, kind = e.Kind, started = e.Started, title = e.Title, resultTitle = e.ResultTitle, result = e.Result,
                    difficulty = e.Kind == FlightKinds.Free ? "" : e.Difficulty, aircraft = e.Aircraft ?? "", from = e.Departure ?? "", to = e.Arrival ?? "",
                    landings = e.Landings, dayHours = Hours(total - night), nightHours = Hours(night),
                    instrumentHours = Hours(Math.Min(total, e.Stats?.InstrumentSeconds ?? 0)), totalHours = Hours(total),
                    timed = e.Stats?.Timed ?? false, hasFile = path is not null && File.Exists(path),
                };
            }).ToList();
            return Results.Json(rows);
        });
        app.MapPost("/api/logbook/delete", (HttpContext c, string id) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var removed = flights.Delete(id);
            if (removed) console.FlightSaved();   // the lists of Flight analysis and Logbook read again
            return Results.Json(new { removed });
        });

        // the logs (8/12): the folder to zip for a report, a zip made here, the errors of the panel's script
        app.MapGet("/api/logs", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            return Results.Json(new { folder = LogFiles.Folder, keepDays = LogFiles.KeepDays });
        });
        app.MapPost("/api/logs/zip", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            try
            {
                var path = LogFiles.Zip(DateTime.Now);
                log($"logs zipped for a report: {path}");
                return Results.Json(new { path });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Results.Json(new { error = e.Message }); }
        });
        app.MapPost("/api/logs/open", (HttpContext c, string? what) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            // the folder of the logs, or the one with the zips (Documents\FSX Learning Center\Logs)
            var folder = what == "zips" ? Path.Combine(ModInfo.DocumentsFolder, "Logs") : LogFiles.Folder;
            try
            {
                Directory.CreateDirectory(folder);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
                return Results.Json(new { ok = true });
            }
            catch (Exception e) { return Results.Json(new { error = e.Message }); }
        });
        var clientErrors = 0;
        // errors of the page (the MSFS panel has no developer tools): the message in ?msg=, or in the body. One route only:
        // two handlers on the same route made every call fail with an ambiguous match (8/12, found by the CI build).
        app.MapPost("/api/clientlog", async (HttpContext c, string? msg) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (string.IsNullOrWhiteSpace(msg))
            {
                using var reader = new StreamReader(c.Request.Body);
                msg = await reader.ReadToEndAsync();
            }
            // at most 100 lines per run: a script error repeated every second must not fill the log
            if (Interlocked.Increment(ref clientErrors) <= 100 && !string.IsNullOrWhiteSpace(msg))
                log($"[panel] {msg[..Math.Min(1000, msg.Length)]}");
            return Results.Json(new { ok = true });
        });
        // the pilot's name (step 7): on the certificates; set in the setup, changed in Commands
        app.MapGet("/api/pilot", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            return Results.Json(new { name = UserSettings.Load().PilotName ?? "" });
        });
        app.MapPost("/api/pilot", (HttpContext c, string? name) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var settings = UserSettings.Load();
            var clean = (name ?? "").Trim();
            settings.PilotName = clean.Length == 0 ? null : clean[..Math.Min(40, clean.Length)];
            LogFiles.AddPrivate(settings.PilotName);   // never in the logs
            settings.Save();
            return Results.Json(new { name = settings.PilotName ?? "" });
        });

        // the certificates (step 7): those earned (from the logbook), the FSX images with the pilot's name and the date,
        // saved as PNG or PDF in Documents\FSX Learning Center\Certificates
        app.MapGet("/api/certificates", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            var earned = Certificates.EarnedIn(flights.Logbook.Entries);
            return Results.Json(new
            {
                pilot = UserSettings.Load().PilotName ?? "",
                images = Certificates.All.Any(x => File.Exists(Certificates.FileOf(fsxRoot, x))),
                earned = earned.Where(e => File.Exists(Certificates.FileOf(fsxRoot, e.Certificate))).Select(e => new
                {
                    kind = e.Certificate.Kind, title = e.Certificate.Title, date = e.Date, easy = e.Easy, flightId = e.FlightId,
                }),
            });
        });
        IResult? CertificateOf(string kind, out Certificates.Earned? earned)
        {
            earned = Certificates.EarnedIn(flights.Logbook.Entries).FirstOrDefault(e => e.Certificate.Kind == kind);
            return earned is null || !File.Exists(Certificates.FileOf(fsxRoot, earned.Certificate)) ? Results.NotFound() : null;
        }
        app.MapGet("/certificates/{kind}.png", (HttpContext c, string kind, bool? thumb) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (CertificateOf(kind, out var e) is { } notFound) return notFound;
            NoCache(c);
            // the small one of the list: the FSX image as it is
            if (thumb == true) return Results.File(Certificates.FileOf(fsxRoot, e!.Certificate), "image/png");
            return Results.File(Certificates.Render(fsxRoot, e!.Certificate, UserSettings.Load().PilotName, e.Date, e.Easy), "image/png");
        });
        app.MapPost("/api/certificates/save", (HttpContext c, string kind, string format) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (CertificateOf(kind, out var e) is { } notFound) return notFound;
            var pdf = string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase);
            var pilot = UserSettings.Load().PilotName;
            try
            {
                var folder = Path.Combine(RodMachado.Lessons.ModInfo.DocumentsFolder, "Certificates");
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, Certificates.FileName(e!.Certificate, pilot, e.Date, pdf ? "pdf" : "png"));
                File.WriteAllBytes(path, Certificates.Render(fsxRoot, e.Certificate, pilot, e.Date, e.Easy, pdf));
                log($"certificate saved: {path}");
                return Results.Json(new { path });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Results.Json(new { error = ex.Message });
            }
        });

        // export of a saved flight (step 9): GPX (GPS programs, maps), KML (Google Earth) or the printable summary (PDF), in
        // Documents\FSX Learning Center\Flights
        app.MapPost("/api/export", (HttpContext c, string id, string format) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var kind = (format ?? "").ToLowerInvariant();
            if (kind is not ("gpx" or "kml" or "pdf")) return Results.BadRequest();
            var flight = flights.Load(id);
            if (flight is null) return Results.Json(new { error = "this flight is no longer kept" });
            var entry = flights.Logbook.Entries.FirstOrDefault(e => e.Id == id);
            var departure = entry?.Departure ?? flight.Departure;
            var arrival = entry?.Arrival ?? flight.Arrival;
            try
            {
                var bytes = kind switch
                {
                    "gpx" => RodMachado.Lessons.FlightExport.Gpx(flight, departure, arrival),
                    "kml" => RodMachado.Lessons.FlightExport.Kml(flight, departure, arrival),
                    _ => FlightSummary.Render(flight, entry, UserSettings.Load().PilotName, RodMachado.Lessons.MapData.FromJson(mapData())),
                };
                var folder = Path.Combine(RodMachado.Lessons.ModInfo.DocumentsFolder, "Flights");
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, RodMachado.Lessons.FlightExport.FileName(flight, kind));
                File.WriteAllBytes(path, bytes);
                log($"flight exported: {path}");
                return Results.Json(new { path });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Results.Json(new { error = ex.Message });
            }
        });

        // OpenStreetMap tiles for the map background, through a disk cache (OSM tile usage policy: identify the
        // application, cache the tiles, at most 2 downloads at a time) and the attribution on the map
        app.MapGet("/tiles/{z:int}/{x:int}/{y:int}", async (HttpContext c, int z, int x, int y) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (z is < 1 or > 17 || x < 0 || y < 0 || x >= 1 << z || y >= 1 << z) return Results.NotFound();
            var bytes = await Tiles.GetAsync(z, x, y);
            if (bytes is null) return Results.NotFound();
            c.Response.Headers.CacheControl = "max-age=604800";
            return Results.Bytes(bytes, "image/png");
        });

        // airports, runways and navaids of MSFS 2024 around the aircraft (MsfsMapData), for the flight analysis map
        app.MapGet("/api/navdata", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            return Results.Content(mapData(), "application/json; charset=utf-8");
        });

        // FSX Learning Center pages (Lesson Briefing and FSX Learning): read-only, inside FSX\FSWeb of the local copy.
        // A frameset (Coherent GT has no frames) leads to its main frame; the glossary gets its letters (FSX shows them in
        // a frame of their own above it).
        app.MapGet("/fsweb/{**path}", (string path) =>
        {
            var root = Path.GetFullPath(fsWeb);
            var file = RodMachado.Abl.FolderIncludeResolver.ResolveCaseInsensitive(root, path ?? "");
            if (file is null) return Results.NotFound();
            var full = Path.GetFullPath(file);
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
                return Results.NotFound();
            if (full.EndsWith(".htm", StringComparison.OrdinalIgnoreCase) || full.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            {
                var html = RodMachado.FsxAssets.FsWebSearch.ReadHtml(full);
                if (RodMachado.FsxAssets.FsWebPages.MainFrame(html) is { } frame)
                {
                    var target = new Uri(new Uri("http://x/fsweb/" + Path.GetRelativePath(root, full).Replace(Path.DirectorySeparatorChar, '/')), frame);
                    return Results.Redirect(target.AbsolutePath + target.Fragment);
                }
                if (Path.GetFileName(full).Equals("Glossary_bottom.htm", StringComparison.OrdinalIgnoreCase))
                    return Results.Content(RodMachado.FsxAssets.FsWebPages.WithGlossaryLetters(html), "text/html; charset=utf-8");
            }
            return Results.File(full, FsWebType(full));
        });

        // FSX Learning (step 4): the key commands FSX -> MSFS, the MSFS names in the language of the simulator
        app.MapGet("/api/keycommands", (HttpContext c) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            string Name(RodMachado.Lessons.FsxKeyCommands.Control k)
            {
                string? n = null;
                try { n = RodMachado.Lessons.LessonHints.CommandName?.Invoke(k.Key); } catch (Exception) { }
                return string.IsNullOrWhiteSpace(n) ? k.English : n.Trim();
            }
            return Results.Json(RodMachado.Lessons.FsxKeyCommands.All.Select(r => new
            {
                group = r.Group, function = r.Function, fsx = r.FsxKeys, msfs = r.Msfs.Select(Name), note = r.Note, lessons = r.Lessons,
            }));
        });
        // FSX Learning: search in every page of the Learning Center, Rod's articles and the glossary
        var search = new RodMachado.FsxAssets.FsWebSearch(Path.GetFullPath(fsWeb));
        app.MapGet("/api/lcsearch", (HttpContext c, string? q) =>
        {
            if (!Authorized(c)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            NoCache(c);
            var hits = search.Find(q ?? "");
            return Results.Json(new { query = q ?? "", hits = hits.Select(h => new { path = h.Path, title = h.Title, snippet = h.Snippet }) });
        });
        // the lesson page of the Learning Center first (Rod's article, 20/11): its "Fly This Lesson Now" link
        // leads to the briefing page, as in FSX ("Student/BriefingStudentlessons07.htm" -> "Student/Studentlessons07.htm")
        app.MapGet("/doc", (HttpContext c) =>
        {
            if (console.BriefingPage is not { } page)
                return Results.Content("<p style='font-family:Tahoma'>No lesson in progress.</p>", "text/html");
            var path = page.Replace('\\', '/');
            var slash = path.LastIndexOf('/');
            var name = path[(slash + 1)..];
            if (name.StartsWith("briefing", StringComparison.OrdinalIgnoreCase))
            {
                var guide = path[..(slash + 1)] + name["briefing".Length..];
                if (RodMachado.Abl.FolderIncludeResolver.ResolveCaseInsensitive(Path.GetFullPath(fsWeb), "Lessons/" + guide) is not null) path = guide;
            }
            return Results.Redirect("/fsweb/Lessons/" + string.Join('/', path.Split('/').Select(Uri.EscapeDataString)));
        });
    }

    private static readonly TileCache Tiles = new(Path.Combine(RodMachado.FsxAssets.UserSettings.DefaultFolder, "tiles"));

    private static void NoCache(HttpContext c) => c.Response.Headers.CacheControl = "no-store";

    /// <summary>The type of an FSX page with its own charset (iso-8859-1 in the meta of the FSX pages; windows-1252 when it
    /// says none): sent as UTF-8, the accented letters of the Italian pages became squares (6/12).</summary>
    private static double Hours(double seconds) => Math.Round(Math.Max(0, seconds) / 3600, 2);

    private static string FsWebType(string path)
    {
        var type = ContentType(path);
        if (!type.StartsWith("text/html", StringComparison.Ordinal)) return type;
        var head = new byte[2048];
        int read;
        using (var stream = File.OpenRead(path)) read = stream.Read(head, 0, head.Length);
        var match = System.Text.RegularExpressions.Regex.Match(System.Text.Encoding.ASCII.GetString(head, 0, read), @"charset\s*=\s*[""']?([A-Za-z0-9_-]+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return "text/html; charset=" + (match.Success ? match.Groups[1].Value : "windows-1252");
    }

    private static IResult Asset(string name)
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("RodMachado.Instructor.wwwroot." + name);
        return stream is null ? Results.NotFound() : Results.Stream(stream, ContentType(name));
    }

    private static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" or ".htm" => "text/html; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".js" => "text/javascript; charset=utf-8",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".ttf" => "font/ttf",
        ".svg" => "image/svg+xml",
        _ => "application/octet-stream",
    };

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
