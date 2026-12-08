# FSX Learning Center and Rod Machado lessons for MSFS 2024: developer guide

This page is for whoever wants to change the mod. The page for users is the [README](../README.md).

The repository holds only code and content written for the mod. Rod Machado's lessons (ABLScript files, texts, voice clips, the FSWeb Learning Center, certificates, charts) are read at install time from the user's own FSX and never committed. The only exceptions are a few interface pictures of FSX, FS2004 and FS2002 (logos, box art, splash screens, control pieces) used by the themes; see the legal notice in the README.

## How it works

```
 FSX of the user ──setup──▶ %LOCALAPPDATA%\FsxLearningCenter\fsx      (local copy of what the lessons need)
                    │
                    └────▶ Community2024\FsxLearningCenter_by_matti157 (activities, voice clips, bridge, panel, EFB app,
                                                                         navaids, hoops)
 MSFS 2024 ──exe.xml──▶ FsxLearningCenter.Instructor.exe  ◀──SimConnect──▶ MSFS 2024
                              │ runs the FSX lesson scripts (ABL interpreter + FSX object model)
                              │ writes L:vars ──▶ RML_Bridge (mission script in every activity): Rod's voice, highlights
                              └ http://127.0.0.1:47317/?t=TOKEN ◀── toolbar panel and EFB app (iframe), any browser
```

- **Activities**: one MSFS 2024 activity per lesson, built by the setup from the FSX `.flt` files of the user (`ActivityPackageBuilder`, `ActivityFlightBuilder`), with the weather of the briefing and the pictures drawn by `ActivityImages`.
- **Instructor** (`src/RodMachado.Instructor`): follows the flight MSFS loads (`FlightWatcher`). For a lesson it starts a `LessonSession`: the FSX lesson script runs in the ABL interpreter with patches (`KnownPatches`), a re-implementation of the FSX object model (`LessonContext`), and an autopilot layer that drives each airplane's own autopilot (`LessonAutopilot`). Outside the lessons it records free flights (`FreeFlightRecorder`).
- **Bridge** (`msfs/bridge`): SimConnect cannot run mission actions such as `DialogAction` or `FocusInstrumentAction`. Every activity loads `RML_Bridge.spb`, whose triggers watch L:vars written by the instructor (`L:RML_SAY`, `L:RML_FOCUS`, `L:RML_STOPQ`, `L:RML_FILTER`, `L:RML_FADE`, `L:RML_PANEL`, ...). See [msfs/bridge/README.md](../msfs/bridge/README.md).
- **Panel** (`msfs/panel`): the toolbar panel is an iframe on the instructor's local web server (`PanelServer`). Port and token come from `config.js`, written by the setup. The EFB app (`html_ui/efb_ui/efb_apps/FsxLearningCenter`) is plain JavaScript on the EFB container (`window.EFB_API`, `window.msfssdk`) and shows the same page.
- **Command center page** (`src/RodMachado.Instructor/wwwroot`): `app.js` (tabs, Commands, Learning, Logbook, certificates), `analysis.js` (map, profile, radios, export). It runs in Coherent GT (the MSFS browser), so: no `?.`/`??`, no `<select>`, no `gap`/`inset`/`object-fit`, text fields need `Coherent.trigger("FOCUS_INPUT_FIELD")` (sent by the panel host on `postMessage({rml:'focus-input'})`), sizes in rem.

## Solution layout (`RodMachadoLessons.slnx`)

| Project | What it is |
|---|---|
| `src/RodMachado.Abl` | Lexer, parser and interpreter of the ABLScript of the FSX lessons |
| `src/RodMachado.Lessons` | Lesson runtime: FSX object model, tolerances, hints, outcomes, logbook, flight log, free flights, logs (`LogFiles`), `ModInfo` (names and folders) |
| `src/RodMachado.FsxAssets` | Reading the user's FSX (installed, DVD, ISO via DiscUtils): local copy, activities, charts, certificates, patches, weather, FSWeb search, PDF summary |
| `src/RodMachado.Msfs` | MSFS 2024: SimConnect client, lesson simulator (`MsfsLessonSim`), map data, installations, `exe.xml`, compatibility probes |
| `src/RodMachado.Installer` | The installation (command line, also run in-process by the setup) |
| `src/RodMachado.Setup` | The graphical setup: WinForms + WebView2 showing `wwwroot/index.html` (themes FSX, FS2004, FS2002) |
| `src/RodMachado.Instructor` | The instructor: lesson sessions, free flights, web server of the panel, desktop window, developer console (Debug) |
| `tests/*` | xUnit tests; those that need real FSX files read `FSX_ROOT` and are skipped without it |
| `tools/RodMachado.LessonBench` | Runs every lesson with a robot student on a simple flight model, without MSFS ([README](../tools/RodMachado.LessonBench/README.md)) |
| `msfs/` | Sources compiled with the MSFS 2024 SDK: bridge, panel, navaids, hoops; charts data; compatibility data; UI prototypes |

## Build

Requirements: Windows x64, .NET 10 SDK (Visual Studio 2026). For the `msfs/` packages: the MSFS 2024 SDK.

```
dotnet build RodMachadoLessons.slnx                 # Debug: developer console and test aids included
dotnet build RodMachadoLessons.slnx -c Release      # Release: what users get
dotnet test  tests/RodMachado.Lessons.Tests         # set FSX_ROOT to an FSX folder (or the local copy) for the full set
```

On Linux or macOS add `-p:EnableWindowsTargeting=true` (build and tests work; the setup and the instructor run on Windows only).

Building the setup also builds the instructor: the installer copies it from `src/RodMachado.Instructor/bin/<configuration>/net10.0-windows` (or from an `instructor` folder next to the setup, for a packaged build). Run `FsxLearningCenter.Setup.exe` from `src/RodMachado.Setup/bin/...` to install what you built.

### The file users download

`pwsh tools/publish.ps1` (Windows, with the MSFS 2024 SDK) builds **one file**, `publish/FsxLearningCenter.Setup.exe` (about 120 MB), plus `publish/FsxLearningCenter-<version>.zip` with it inside (for flightsim.to). Users double-click the exe: the setup starts and installs everything.

- The instructor is published **self-contained** (`win-x64`, .NET 10 with ASP.NET Core) and zipped (`instructor.zip`): the setup copies it alone to `%LOCALAPPDATA%\FsxLearningCenter\app`, and MSFS 2024 starts it in the background, where a missing runtime would fail silently.
- The file folders of the setup (`wwwroot`, `bridge`, `navaids`, `hoops`, `panel`, `charts`) are zipped too (`files.zip`, a few MB).
- The setup is published as a **single self-contained file** (`PublishSingleFile`, compressed, natives included) with the two zips as embedded resources (`PayloadDir` in `RodMachado.Setup.csproj`). It runs from memory; `Payload.Root` unpacks `files.zip` once into `%TEMP%\FsxLearningCenter.Setup\<version>` (older versions are removed) and `InstructorInstall` unpacks `instructor.zip` straight into the app folder. In a normal build `Payload.Root` is the program's folder, as before.
- Why zips and not files of the single-file bundle: the bundler always leaves out `hostfxr.dll` and `hostpolicy.dll`, even in a subfolder, and the self-contained instructor needs them. (`IncludeAllContentForSelfExtract` would also extract the whole setup to disk at every new version, and the .NET 11 SDK flags it as legacy.)
- English resources only; symbols are dropped from every publish (`Directory.Build.targets`).
- The script stops if `SimConnect.dll` or one of the SDK-compiled packages (`msfs/*/bin`, hoops) is missing, or if the setup is not a single file.

### Debug and Release

- **Release** (published): the instructor only follows MSFS 2024 (`--auto`), with no developer console and no test aids.
- **Debug**: the instructor started without `--auto` opens a developer console (`help` lists the commands: `lesson ID`, `auto`, `compat`, `chartdata`, `focus`, `inputs`, `event`, `hoop`, `flowwatch`, ...). In the desktop window, Ctrl+Shift+J/K/L jump to late points of a lesson (`LessonTestJump`), to fly its end again.

### Packages compiled with the MSFS 2024 SDK

The compiled files are committed, so a normal build does not need the SDK:

| Folder | Compiled file | Rebuild |
|---|---|---|
| `msfs/bridge` | `bin/RML_Bridge.spb` | edit `clips.txt` or `generate_bridge.py`, run `python generate_bridge.py`, then `fspackagetool.exe RodMachadoBridge.xml` ([README](../msfs/bridge/README.md)) |
| `msfs/panel` | `bin/RodMachadoLessons.spb` | `fspackagetool.exe RodMachadoPanel.xml`; the HTML/JS in `PackageSources/html_ui` is copied as is |
| `msfs/navaids` | `bin/RML_Navaids.bgl` | `python generate_navaids.py`, then `fspackagetool.exe RodMachadoNavaids.xml`; copy the BGL to `bin` |
| `msfs/hoops` | `Packages/rodmachado-hoops/SimObjects` | `python generate_hoop.py`, then `fspackagetool.exe RodMachadoHoops.xml` ([README](../msfs/hoops/README.md)) |

The SDK leaves `_PackageInt` folders with the paths of the machine that built them: they are ignored by git, and so are the other outputs of the package tool. The compiled files above are added with `git add -f`.

The themes were rebuilt from screenshots of the original simulators (`msfs/ui-prototype/reference`, not published) and from their interface bitmaps (`msfs/ui-prototype`, `cut_sprites.py` and `bitmap_css.py`).

`msfs/charts/chartdata.json` (airports and navaids of MSFS 2024 around every lesson, for the activity pictures) comes from the Debug command `chartdata`, run in a free flight.

## On the user's PC

| Where | What |
|---|---|
| `%LOCALAPPDATA%\FsxLearningCenter\` | `settings.json`, `ui.json` (panel state), local copy of FSX (`fsx`, with the certificate pictures), `flights` (saved flights), `logbook.json`, `mapdata.json`, map tiles (`tiles`) |
| `%LOCALAPPDATA%\FsxLearningCenter\app` | the instructor |
| `%LOCALAPPDATA%\FsxLearningCenter\logs` | the logs (30 days) |
| `Community2024\FsxLearningCenter_by_matti157` | the package |
| `LocalCache\exe.xml` of MSFS 2024 | the entry that starts the instructor (backup `exe.xml.fsxlearningcenter-backup`) |
| `Documents\FSX Learning Center` | what the pilot saves: certificates, exported flights, log zips |

## Logs and bug reports

`LogFiles` (in `RodMachado.Lessons`) writes everything to `%LOCALAPPDATA%\FsxLearningCenter\logs`, kept 30 days:

- `instructor-*.log`: the console of the instructor, with time stamps: flights loaded, free flights, commands from the panel, errors with their stack, errors of the panel's script (`/api/clientlog`);
- `lesson-*.log`: one per lesson run, very detailed (script states, Rod's sentences, simulator state, autopilot);
- `setup-*.log`: the installations.

The user's folder is written as `%USERPROFILE%` and the pilot's name as `<pilot>`. Users send the zip made by *Commands → Report a problem*: it has the logs, `settings.json` (without the name) and `about.txt`.

## Conventions

- Lesson fixes go in `KnownPatches` (with the reason and the source) and are tested against the real scripts when `FSX_ROOT` is set.
- Texts the user sees are in English; the lessons speak the language of the user's FSX.
- Names: "FSX Learning Center and Rod Machado lessons for MSFS 2024" outside MSFS, "Learning Center" in the toolbar and the panel, "FSX Learning Center" in the tablet, "FSX Rod Machado" in the Activities (`ModInfo`, `LessonCatalog.MenuGroup`).
- The version is in `Directory.Build.props`.

## Continuous integration and contributions

- `.github/workflows/build.yml` builds the solution in Release and runs the tests on Windows at every push and pull request. Without FSX on the runner, the tests that read the real lesson scripts skip themselves: run them on your PC with `FSX_ROOT` set.
- Dependabot proposes NuGet and GitHub Actions updates once a month.
- Issue forms are in `.github/ISSUE_TEMPLATE` (bug, lesson that differs from FSX, idea); blank issues are off and questions go to Discussions.
- Rules for pull requests: [CONTRIBUTING.md](../CONTRIBUTING.md). Version history: [CHANGELOG.md](../CHANGELOG.md); the version number is in `Directory.Build.props`.
