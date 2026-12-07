using RodMachado.Abl;
using RodMachado.FsxAssets.Flights;

namespace RodMachado.FsxAssets.Activities;

/// <summary>
/// Generates the MSFS 2024 activities (Activities &gt; Custom content) for a set of lessons,
/// reading everything from the user's FSX installation.
/// </summary>
/// <param name="chart">MSFS 2024 airports and navaids for the pictures of the activities (msfs/charts/chartdata.json); without
/// them the pictures have the grid and the start only.</param>
public sealed class ActivityPackageBuilder(FsxInstallation fsx, CommunityPackageWriter package, string? bridgeSpb = null,
    RodMachado.Lessons.MapData? chart = null)
{
    public const string MissionsFolder = "Missions/matti157/RodMachadoLessons";

    /// <summary>Folder of the mission bridge (compiled once by the developer, no FSX/Microsoft content).</summary>
    public const string BridgeFolder = MissionsFolder + "/Bridge";

    /// <summary>[ObjectFile] entry that loads the bridge (virtual path without extension).</summary>
    public const string BridgeObjectFile = @"Missions\matti157\RodMachadoLessons\Bridge\RML_Bridge";

    /// <summary>Subtitle shown while Rod speaks a clip (the FSX clips have no transcript).</summary>
    public const string VoiceSubtitle = "Rod Machado";

    private readonly LocPakWriter _strings = new();


    public IReadOnlyList<string> Build(IEnumerable<LessonDefinition> lessons)
    {
        var templates = new Dictionary<string, (FltDocument Ground, FltDocument Cruise)>();
        (FltDocument Ground, FltDocument Cruise) TemplatesFor(RodMachado.Lessons.AircraftProfile profile)
        {
            if (templates.TryGetValue(profile.Id, out var t)) return t;
            var (groundName, cruiseName) = TemplateNames(profile);
            var ground = LoadTemplate(groundName);
            return templates[profile.Id] = (ground, WithAircraftState(ground, LoadTemplate(cruiseName)));
        }
        var portrait = FsxInstallation.ResolveCaseInsensitive(fsx.LessonPagesFolder, "images/Rod.jpg");
        var portraitJpeg = portrait is null ? null : File.ReadAllBytes(portrait);
        var magneticVariation = Navigation.FsxMagneticVariation.Load(fsx.Root);
        var built = new List<string>();
        var bridge = InstallBridge();

        foreach (var lesson in lessons)
        {
            var fsxFlightPath = FsxInstallation.ResolveCaseInsensitive(fsx.LessonsFolder, lesson.FsxFlight)
                ?? throw new FileNotFoundException($"FSX lesson flight not found: {lesson.FsxFlight}");
            var fsxFlight = FltDocument.Load(fsxFlightPath);

            var briefingPath = FsxInstallation.ResolveCaseInsensitive(fsx.LessonPagesFolder, lesson.FsxBriefing);
            var briefingPage = briefingPath is null ? null : AblSource.ReadFile(briefingPath);
            var briefing = briefingPage is null ? null : BriefingConverter.Convert(briefingPage);

            var fsxTitle = fsxFlight.Get("Main", "Title") ?? lesson.Id;
            // the FSX title as it is, in the language of the user's FSX: no level word in front (with the Italian DVD it gave
            // "Student Lezione 1", 5/12); the level is the group of the menu ("1. Student Pilot")
            var title = !lesson.Scripted ? LessonCatalog.SoloTitle(lesson) : fsxTitle;
            var description = fsxFlight.Get("Main", "Description") ?? briefing?.Summary ?? title;

            var key = lesson.Id.ToUpperInvariant();
            var briefingHtml = briefing?.Html ?? $"<p>{System.Net.WebUtility.HtmlEncode(description)}</p>";
            var folder = Path.Combine(package.PackageFolder, MissionsFolder, lesson.Id);
            Directory.CreateDirectory(Path.Combine(folder, "Images"));
            _strings.Add($"BRIEFING.{key}", briefingHtml);
            _strings.Add($"LOADING.{key}", description);

            var (groundTemplate, cruiseTemplate) = TemplatesFor(lesson.Profile);
            var template = ActivityFlightBuilder.StartsInTheAir(fsxFlight) ? cruiseTemplate : groundTemplate;
            var flight = ActivityFlightBuilder.Build(template, fsxFlight, new ActivityFlightBuilder.Texts(
                Title: title,
                Description: description,
                MenuGroup: LessonCatalog.MenuGroup,
                MenuSubGroup: LessonCatalog.MenuSubGroup(lesson),
                Order: LessonCatalog.Order(lesson),
                PackageName: Path.GetFileName(package.PackageFolder),
                BriefingKey: $"BRIEFING.{key}",
                LoadingKey: $"LOADING.{key}",
                ExtraObjectFiles: bridge ? new[] { BridgeObjectFile } : null,
                ShiftToMsfsKpwt: Patches.SceneryCorrections.IsKpwtLesson(lesson.FsxFlight),
                MoveStartBackNm: Patches.StartCorrections.MoveBack(lesson.FsxFlight),
                StartPosition: Patches.StartCorrections.Place(lesson.FsxFlight),
                HandsOffTrim: lesson.Profile.IsC172,
                TakeoffTrimDegrees: lesson.Profile.TakeoffTrimDegrees,
                ElevatorTrimPercentPerDegree: lesson.Profile.ElevatorTrimPercentPerDegree,
                DurationMinutes: Duration(lesson, briefingPage),
                ConditionsInsteadOfDuration: !lesson.Scripted));

            foreach (var (radio, value) in Patches.StartCorrections.Radios(lesson.FsxFlight))
                flight.Set("Avionics.0", radio, value);
            ApplyWeather(flight, fsxFlightPath, folder, title, Weather.WeatherOverrides.For(lesson.FsxFlight), stations: !lesson.Scripted);
            flight.Save(Path.Combine(folder, $"{lesson.Id}.FLT"));

            // the pictures in the menu: a chart of the lesson area with the start (5/12, draft A)
            if (Art(lesson, title, flight, ActivityFlightBuilder.StartsInTheAir(fsxFlight), magneticVariation, chart) is { } art)
                ActivityImages.Write(Path.Combine(folder, "Images"), art, chart ?? new(), portraitJpeg);

            built.Add(title);
        }

        foreach (var language in Languages)
            _strings.Save(package.PackageFolder, language);
        return built;
    }

    /// <summary>What the pictures show: level, title and the start of the activity's flight (as built, corrections included).</summary>
    public static ActivityImages.Art? Art(LessonDefinition lesson, string menuTitle, FltDocument flight, bool inTheAir,
        Navigation.FsxMagneticVariation? magneticVariation, RodMachado.Lessons.MapData? chart)
    {
        var simVars = flight.Section("SimVars.0");
        if (simVars?.Get("Latitude") is not { } latText || simVars.Get("Longitude") is not { } lonText ||
            ActivityFlightBuilder.ParseCoordinate(latText) is not { } lat || ActivityFlightBuilder.ParseCoordinate(lonText) is not { } lon)
            return null;
        static double Number(string? text) => double.TryParse(text, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0;
        var headingTrue = ((Number(simVars.Get("Heading")) % 360) + 360) % 360;
        var airport = inTheAir ? null : chart?.Airports
            .Select(a => (a.Icao, Nm: Math.Sqrt(Math.Pow((a.Lat - lat) * 60, 2) + Math.Pow((a.Lon - lon) * 60 * Math.Cos(lat * Math.PI / 180), 2))))
            .Where(a => a.Nm < 2).OrderBy(a => a.Nm).Select(a => a.Icao).FirstOrDefault();
        return new ActivityImages.Art(ActivityImages.LabelFor(lesson), ActivityImages.TitleFor(menuTitle),
            ActivityImages.LevelColor(lesson.Level), lat, lon, headingTrue,
            magneticVariation is null ? null : headingTrue - magneticVariation.At(lat, lon),
            Number(simVars.Get("Altitude")), !inTheAir, airport);
    }

    /// <summary>
    /// The minutes shown on the briefing screen: from the lesson's briefing page (Briefing* and *Checkride pages). The pages
    /// of the solo flights have no length (their first heading is an article title): reading them gave 172 minutes for
    /// Taxiing and 290 for the holdings ("the 290 degree course"), so a solo flight gets none.
    /// </summary>
    public static int? Duration(LessonDefinition lesson, string? briefingPage) =>
        lesson.Scripted && briefingPage is not null ? BriefingConverter.DurationMinutes(briefingPage) : null;

    /// <summary>
    /// Folder of Rod's voice clips (WaveFolder of StringsSpeakers.spk). How MSFS finds the sound of a
    /// DialogAction, as in all the Asobo tutorials of the base game: the dialog text is a locPak key, the
    /// package-root StringsSpeakers.spk maps the key to a Speaker and a WaveFolder, and the file is
    /// &lt;WaveFolder&gt;/&lt;language&gt;/&lt;key with '.' replaced by '_'&gt;.wav (16-bit PCM). Without the .spk the
    /// sim reads the text with text-to-speech (tested).
    /// </summary>
    public const string VoiceFolder = BridgeFolder + "/Sound";

    public const string VoiceSpeaker = "NARRATOR";

    /// <summary>
    /// Sim languages that get the texts and Rod's voice. The user's FSX is monolingual, so every language
    /// gets the same clips and strings: MSFS picks the folder of its own language, and the base-game
    /// tutorials (de/en/fr/pt-BR only) do not show whether it falls back to en-US.
    /// </summary>
    public static readonly string[] Languages = ["en-US", "it-IT", "de-DE", "fr-FR", "es-ES", "pt-BR"];

    /// <summary>locPak key of a clip: a1-1.wav -> RML.CLIP.A1_1 (same as voice_key in generate_bridge.py).</summary>
    public static string VoiceKey(string clipFileName) =>
        "RML.CLIP." + Path.GetFileNameWithoutExtension(clipFileName).ToUpperInvariant().Replace('-', '_');

    /// <summary>
    /// The bridge, Rod's voice clips from the user's FSX converted to PCM, their locPak keys and the
    /// StringsSpeakers.spk that binds them.
    /// </summary>
    private bool InstallBridge()
    {
        if (bridgeSpb is null || !File.Exists(bridgeSpb)) return false;
        package.AddFile(bridgeSpb, $"{BridgeFolder}/RML_Bridge.spb");

        var waveFolder = VoiceFolder.Replace('/', '\\');
        var speakers = new System.Text.Json.Nodes.JsonObject();
        var folders = Languages.Select(language => Path.Combine(package.PackageFolder, VoiceFolder, language)).ToArray();
        foreach (var folder in folders) Directory.CreateDirectory(folder);
        var fsxRate = 0;   // sample rate of the FSX clips (11,025 Hz): the FS2002 ones (22,050) are brought to it
        foreach (var clip in fsx.VoiceClips())
        {
            var key = VoiceKey(Path.GetFileName(clip));
            var name = key.Replace('.', '_') + ".wav";
            var first = Path.Combine(folders[0], name);
            Audio.MsAdpcmDecoder.ConvertFile(clip, first);
            var rate = Audio.PcmResampler.SampleRate(first);
            if (!fsx.ExtraVoiceClips.Contains(clip)) { if (fsxRate == 0) fsxRate = rate; }
            else if (fsxRate > 0 && rate != fsxRate && Audio.PcmResampler.DownsampleFile(first, fsxRate))
                Console.WriteLine($"  {Path.GetFileName(clip)}: {rate} -> {fsxRate} Hz");
            foreach (var folder in folders.Skip(1))
                LinkOrCopy(first, Path.Combine(folder, name));
            _strings.Add(key, VoiceSubtitle);
            speakers[key] = new System.Text.Json.Nodes.JsonObject { ["Speaker"] = VoiceSpeaker, ["WaveFolder"] = waveFolder };
        }
        var spk = new System.Text.Json.Nodes.JsonObject
        {
            ["LocalisationPackageAdditionalData"] = new System.Text.Json.Nodes.JsonObject { ["Strings"] = speakers },
        };
        File.WriteAllText(Path.Combine(package.PackageFolder, "StringsSpeakers.spk"),
            spk.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        return true;
    }

    /// <summary>Hard link on NTFS (the six language folders then take the disk space of one), else a copy.</summary>
    private static void LinkOrCopy(string source, string target)
    {
        if (OperatingSystem.IsWindows() && CreateHardLink(target, source, IntPtr.Zero)) return;
        File.Copy(source, target, overwrite: true);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);

    /// <summary>
    /// The lesson weather: the FSX .wx next to the flight, when it is the "global weather" format
    /// (Instrument lessons), becomes Weather.WPR next to the activity flight (as in Navigraph's activities).
    /// Otherwise (per-station weather of the Student/Private lessons, all clear sky) the template preset stays.
    /// </summary>
    /// <param name="stations">Also the global weather of a per-station file (the solo flights; the scripted lessons keep
    /// the clear-sky preset of their per-station files, as flown so far).</param>
    private static void ApplyWeather(FltDocument flight, string fsxFlightPath, string folder, string title, Weather.FsxWeather? weatherOverride,
                                     bool stations = false)
    {
        var weather = weatherOverride;
        if (weather is null)
        {
            var wx = FsxInstallation.ResolveCaseInsensitive(Path.GetDirectoryName(fsxFlightPath)!,
                Path.GetFileNameWithoutExtension(fsxFlightPath) + ".wx");
            if (wx is null) return;
            var bytes = File.ReadAllBytes(wx);
            if ((Weather.FsxWeather.TryParse(bytes) ?? (stations ? Weather.FsxWeather.TryParseStations(bytes) : null)) is not { } parsed) return;
            weather = parsed;
        }

        File.WriteAllText(Path.Combine(folder, "Weather.WPR"), weather.ToWpr(title), new System.Text.UTF8Encoding(false));
        var section = flight.GetOrAddSection("Weather");
        section.Lines.Clear();
        section.Set("UseWeatherFile", "True");
        Console.WriteLine($"  weather: {weather}");
    }

    /// <summary>C172 Classic saved in MSFS 2024 (used for lessons that start on the ground).</summary>
    public const string GroundTemplate = "Templates.C172ClassicInFlight.flt";

    /// <summary>C172 Classic saved in MSFS 2024 level at 4500 ft / 100 KIAS with KAP140 ALT+HDG:
    /// its elevator trim keeps the aircraft level until the autopilot takes over.</summary>
    public const string CruiseTemplate = "Templates.C172ClassicCruise.flt";

    /// <summary>Aircraft-state sections taken from the cruise flight; everything else (mission objects,
    /// cabin, time...) stays from the ground template. The cruise flight was saved inside one of our
    /// activities, so its [ObjectFile]/[ResourcePath] point to a .SPB that does not exist and MSFS
    /// would drop the activity from the list.</summary>
    private static readonly string[] AircraftStateSections =
    [
        "SimVars.0", "Controls.0", "AutoPilot.0", "Engine Parameters.1.0", "Propeller.1.0", "Engine Parameters.2.0", "Propeller.2.0",
        "Avionics.0", "Gauges.0", "LocalVars.0", "Switches.0", "Systems.0", "Electrical.0",
    ];

    public static FltDocument WithAircraftState(FltDocument structure, FltDocument state)
    {
        var flt = FltDocument.Parse(structure.ToString());
        foreach (var name in AircraftStateSections)
        {
            var source = state.Section(name);
            if (source is null) continue;
            var target = flt.GetOrAddSection(name);
            target.Lines.Clear();
            target.Lines.AddRange(source.Lines.Where(l => l.Length > 0));
        }
        return flt;
    }

    /// <summary>
    /// The MSFS flights the activities of an aircraft are built from: C172 Classic as before; the other aircraft need
    /// "Templates.&lt;Id&gt;Ground.flt" (on the runway, engines running, ready for takeoff) and "Templates.&lt;Id&gt;Cruise.flt"
    /// (level flight, trimmed, autopilot HDG+ALT), saved from the MSFS 2024 EFB like the C172 ones and embedded
    /// in this project (analisi-commercial-atp-solo.md 4.4). Baron G58: Commercial 3 starts at 8100 ft; 737 MAX: ATP 2 at
    /// FL280 and ATP 3 at 18000 ft (a single cruise template: the start altitude and speed come from the FSX flight).
    /// </summary>
    public static (string Ground, string Cruise) TemplateNames(RodMachado.Lessons.AircraftProfile profile) =>
        profile.Id == RodMachado.Lessons.AircraftProfile.C172Classic.Id
            ? (GroundTemplate, CruiseTemplate)
            : ($"Templates.{profile.Id}Ground.flt", $"Templates.{profile.Id}Cruise.flt");

    /// <summary>True when the flights an aircraft's activities are built from are in this version (the C172 G1000 ones come
    /// from the author's MSFS: until then the C172 lessons cannot be built for it).</summary>
    public static bool HasTemplates(RodMachado.Lessons.AircraftProfile profile)
    {
        var (ground, cruise) = TemplateNames(profile);
        var names = typeof(ActivityPackageBuilder).Assembly.GetManifestResourceNames();
        return names.Contains(ground) && names.Contains(cruise);
    }

    public static FltDocument LoadTemplate(string name = GroundTemplate)
    {
        using var stream = typeof(ActivityPackageBuilder).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded FLT template missing: {name}" +
                (name == GroundTemplate || name == CruiseTemplate ? "" : " (save it from the MSFS 2024 EFB with the aircraft of the lesson, see TemplateNames)"));
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return FltDocument.Parse(AblSource.Decode(memory.ToArray()));
    }
}
