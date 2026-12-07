namespace RodMachado.FsxAssets.Activities;

/// <summary>A lesson to publish as an MSFS 2024 activity.</summary>
/// <param name="Id">Folder/file name inside the package, e.g. "Private_Lesson01".</param>
/// <param name="Level">Menu sub-group, e.g. "Private Pilot".</param>
/// <param name="FsxFlight">Path of the FSX .flt, relative to the FSX "lessons" folder.</param>
/// <param name="FsxBriefing">Path of the briefing page, relative to FSX "FSWeb\Lessons".</param>
/// <param name="Aircraft">Id of the <see cref="RodMachado.Lessons.AircraftProfile"/> flown in MSFS 2024.</param>
/// <param name="Scripted">False for the FSX solo flights (lessons\Solo): a .FLT with weather and a briefing, no script
/// and no voice.</param>
public sealed record LessonDefinition(string Id, string Level, string FsxFlight, string FsxBriefing, string Aircraft = "C172",
                                      bool Scripted = true)
{
    public RodMachado.Lessons.AircraftProfile Profile =>
        RodMachado.Lessons.AircraftProfile.Resolve(Aircraft) ?? RodMachado.Lessons.AircraftProfile.C172;
}

/// <summary>The lessons the installer publishes. Only file locations: all content comes from FSX.</summary>
public static class LessonCatalog
{
    /// <summary>The group of the lessons in the MSFS Activities (7/12: "FSX Rod Machado", there only).</summary>
    public const string MenuGroup = "FSX Rod Machado";

    /// <summary>Student pilot lessons (C172; 6a/6b share one briefing page).</summary>
    public static IReadOnlyList<LessonDefinition> Student { get; } =
    [
        new("Student_Lesson01", "Student Pilot", "student/Lesson 1.FLT", "Student/BriefingStudentlessons01.htm"),
        new("Student_Lesson02", "Student Pilot", "student/Lesson 2.flt", "Student/BriefingStudentlessons02.htm"),
        new("Student_Lesson03", "Student Pilot", "student/Lesson 3.FLT", "Student/BriefingStudentlessons03.htm"),
        new("Student_Lesson04", "Student Pilot", "student/Lesson 4.flt", "Student/BriefingStudentlessons04.htm"),
        new("Student_Lesson05", "Student Pilot", "student/Lesson 5.flt", "Student/BriefingStudentlessons05.htm"),
        new("Student_Lesson06a", "Student Pilot", "student/lesson 6a.FLT", "Student/BriefingStudentlessons06.htm"),
        new("Student_Lesson06b", "Student Pilot", "student/lesson 6b.FLT", "Student/BriefingStudentlessons06.htm"),
        new("Student_Lesson07", "Student Pilot", "student/lesson 7.flt", "Student/BriefingStudentlessons07.htm"),
    ];

    /// <summary>Every lesson flown in the C172 (Student, Private, Instrument): the ones the installer publishes today.</summary>
    public static IReadOnlyList<LessonDefinition> C172 => [.. Student, .. Private, .. Instrument];

    /// <summary>
    /// Every scripted lesson: the C172 ones plus Commercial (Baron G58) and ATP (737 MAX 8). The installer publishes all
    /// of them; the flight templates of the two airliners are embedded in the FsxAssets assembly.
    /// </summary>
    public static IReadOnlyList<LessonDefinition> All => [.. C172, .. Commercial, .. Atp];

    /// <summary>Everything the installer publishes: the scripted lessons, then the solo flights.</summary>
    public static IReadOnlyList<LessonDefinition> Published => [.. All, .. Solo];

    /// <summary>The lesson script: the FSX .flt with the .abl extension (relative to "lessons").</summary>
    public static string ScriptPath(LessonDefinition lesson) => Path.ChangeExtension(lesson.FsxFlight, ".abl");

    /// <summary>
    /// The group in the menu, numbered as Navigraph Academy does, so the levels come in Rod's order and not in the alphabet
    /// (5/12: "Solo flights" came before "Student pilot"): "1. Student Pilot" … "6. Solo Flights".
    /// </summary>
    public static string MenuSubGroup(LessonDefinition lesson)
    {
        var levels = Published.Select(l => l.Level).Distinct().ToList();
        return $"{levels.IndexOf(lesson.Level) + 1}. {lesson.Level}";
    }

    /// <summary>The position of the activity in the menu ([Main] Difficulty, 1 = first): the catalogue order.</summary>
    public static int Order(LessonDefinition lesson) =>
        Published.Select((l, i) => (l, i)).First(x => x.l.Id == lesson.Id).i + 1;

    /// <summary>A scripted lesson or a solo flight.</summary>
    public static LessonDefinition? Find(string id) =>
        Published.FirstOrDefault(l => l.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private static readonly Dictionary<string, string> SoloLevels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Private"] = "Private", ["Inst"] = "Instrument", ["Comm"] = "Commercial", ["ATP"] = "ATP",
    };

    /// <summary>
    /// The title of a solo flight, from its FSX file name ("Solo-Inst-Holding-Direct.FLT" → "Solo Flight: Instrument
    /// Holding Direct"): the FSX titles are the file names, one with a typo ("Colo-Comm-Engine Failure").
    /// </summary>
    public static string SoloTitle(LessonDefinition lesson)
    {
        var parts = Path.GetFileNameWithoutExtension(lesson.FsxFlight).Split('-', StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();
        if (parts.Length > 0 && SoloLevels.TryGetValue(parts[0], out var level)) parts[0] = level;
        return "Solo Flight: " + string.Join(' ', parts);
    }

    /// <summary>Commercial Pilot lessons: FSX Baron 58, flown in the MSFS 2024 Baron G58 (Deluxe edition).</summary>
    public static IReadOnlyList<LessonDefinition> Commercial { get; } =
    [
        new("Commercial_Lesson01", "Commercial Pilot", "comm/lesson 1.flt", "Commercial/BriefingCommercialLessons01.htm", "BaronG58"),
        new("Commercial_Lesson02", "Commercial Pilot", "comm/lesson 2.flt", "Commercial/BriefingCommercialLessons02.htm", "BaronG58"),
        new("Commercial_Lesson03", "Commercial Pilot", "comm/lesson 3.flt", "Commercial/BriefingCommercialLessons03.htm", "BaronG58"),
        new("Commercial_Checkride", "Commercial Pilot", "comm/commercial checkride.flt", "Commercial/CommercialLessonsCheckride.htm", "BaronG58"),
    ];

    /// <summary>Airline Transport Pilot lessons: FSX 737-800, flown in the MSFS 2024 737 MAX 8.</summary>
    public static IReadOnlyList<LessonDefinition> Atp { get; } =
    [
        new("ATP_Lesson01", "Airline Transport Pilot", "atp/lesson 1.flt", "ATP/BriefingATPLessons01.htm", "B737Max8"),
        new("ATP_Lesson02", "Airline Transport Pilot", "atp/lesson 2.flt", "ATP/BriefingATPLessons02.htm", "B737Max8"),
        new("ATP_Lesson03", "Airline Transport Pilot", "atp/lesson 3.flt", "ATP/BriefingATPLessons03.htm", "B737Max8"),
        new("ATP_Checkride", "Airline Transport Pilot", "atp/atp checkride.flt", "ATP/ATPLessonsCheckride.htm", "B737Max8"),
    ];

    /// <summary>
    /// The FSX solo flights (no script, published since 4/12/2026). Solo-Private-Xwind has no page of its own in FSWeb:
    /// the Commercial crosswind landing page is the one that describes it.
    /// </summary>
    public static IReadOnlyList<LessonDefinition> Solo { get; } =
    [
        new("Solo_Private_SteepTurns", "Solo Flights", "Solo/Solo-Private-Steep Turns.FLT", "Private/PrivatelessonsSoloSteepTurns.htm", "C172", Scripted: false),
        new("Solo_Private_Taxiing", "Solo Flights", "Solo/Solo-Private-Taxiing.FLT", "Private/PrivatelessonsSoloTaxiing.htm", "C172", Scripted: false),
        new("Solo_Private_TrafficPattern", "Solo Flights", "Solo/Solo-Private-Traffic Pattern.FLT", "Private/PrivatelessonsSoloTrafficPattern.htm", "C172", Scripted: false),
        new("Solo_Private_Xwind", "Solo Flights", "Solo/Solo-Private-Xwind.FLT", "Commercial/CommercialLessonsSoloCrosswindLanding.htm", "C172", Scripted: false),
        new("Solo_Instrument_Scan", "Solo Flights", "Solo/Solo-Inst-Scan.FLT", "Instrument/InstrumentlessonsSoloScanning.htm", "C172", Scripted: false),
        new("Solo_Instrument_VOR", "Solo Flights", "Solo/Solo-Inst-VOR.FLT", "Instrument/InstrumentlessonsSoloVOR.htm", "C172", Scripted: false),
        new("Solo_Instrument_ILS", "Solo Flights", "Solo/Solo-Inst-ILS.FLT", "Instrument/InstrumentlessonsSoloILS.htm", "C172", Scripted: false),
        new("Solo_Instrument_HoldingDirect", "Solo Flights", "Solo/Solo-Inst-Holding-Direct.FLT", "Instrument/InstrumentlessonsSolo3Ways.htm", "C172", Scripted: false),
        new("Solo_Instrument_HoldingParallel", "Solo Flights", "Solo/Solo-Inst-Holding-Parallel.FLT", "Instrument/InstrumentlessonsSolo3Ways.htm", "C172", Scripted: false),
        new("Solo_Instrument_HoldingTeardrop", "Solo Flights", "Solo/Solo-Inst-Holding-Teardrop.FLT", "Instrument/InstrumentlessonsSolo3Ways.htm", "C172", Scripted: false),
        new("Solo_Commercial_EngineFailure", "Solo Flights", "Solo/Solo-Comm-Engine Failure.FLT", "Commercial/CommercialLessonsSoloEnginefailure.htm", "BaronG58", Scripted: false),
        new("Solo_Commercial_ShortfieldLanding", "Solo Flights", "Solo/Solo-Comm-Shortfield Landing.FLT", "Commercial/CommercialLessonsSoloShortfieldLanding.htm", "BaronG58", Scripted: false),
        new("Solo_Commercial_ShortfieldTakeoff", "Solo Flights", "Solo/Solo-Comm-Shortfield Takeoff.FLT", "Commercial/CommercialLessonsSoloShortfieldTakeoff.htm", "BaronG58", Scripted: false),
        new("Solo_ATP_Takeoff", "Solo Flights", "Solo/Solo-ATP-Takeoff.FLT", "ATP/ATPlessonsSoloJetTakeoff.htm", "B737Max8", Scripted: false),
        new("Solo_ATP_Descent", "Solo Flights", "Solo/Solo-ATP-Descent.FLT", "ATP/ATPlessonsSoloDescents.htm", "B737Max8", Scripted: false),
        new("Solo_ATP_Landing", "Solo Flights", "Solo/Solo-ATP-Landing.FLT", "ATP/ATPlessonsSoloJetLanding.htm", "B737Max8", Scripted: false),
        new("Solo_ATP_FullIls", "Solo Flights", "Solo/Solo-ATP-Full ILS.FLT", "ATP/ATPlessonsSoloILSApproach.htm", "B737Max8", Scripted: false),
    ];

    public static IReadOnlyList<LessonDefinition> Private { get; } =
    [
        new("Private_Lesson01", "Private Pilot", "priv/lesson 1.flt", "Private/briefingprivatelessons01.htm"),
        new("Private_Lesson02", "Private Pilot", "priv/Lesson 2.FLT", "Private/briefingprivatelessons02.htm"),
        new("Private_Lesson03", "Private Pilot", "priv/Lesson 3.FLT", "Private/briefingprivatelessons03.htm"),
        new("Private_Lesson04", "Private Pilot", "priv/Lesson 4.FLT", "Private/briefingprivatelessons04.htm"),
        new("Private_Lesson05", "Private Pilot", "priv/Lesson 5.FLT", "Private/BriefingPrivatelessons05.htm"),
        new("Private_Checkride", "Private Pilot", "priv/Private Pilot checkride.FLT", "Private/PrivatelessonsCheckride.htm"),
    ];

    /// <summary>Instrument lessons (C172, IMC weather converted from the FSX .wx files).</summary>
    public static IReadOnlyList<LessonDefinition> Instrument { get; } =
    [
        new("Instrument_Lesson01", "Instrument Rating", "instr/Lesson 1.flt", "Instrument/BriefingInstrumentLessons01.htm"),
        new("Instrument_Lesson02", "Instrument Rating", "instr/Lesson 2.FLT", "Instrument/BriefingInstrumentLessons02.htm"),
        new("Instrument_Lesson03", "Instrument Rating", "instr/Lesson 3.flt", "Instrument/BriefingInstrumentLessons03.htm"),
        new("Instrument_Checkride", "Instrument Rating", "instr/Rating Checkride.FLT", "Instrument/InstrumentLessonsCheckride.htm"),
    ];
}
