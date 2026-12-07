# Lesson bench (test tool, not shipped)

Runs every Rod Machado lesson against a simple flight model with a robot student, without MSFS, and reports where a
lesson cannot be completed (stuck state, time out, crash, script error, radio out of range).

    dotnet run --project tools/RodMachado.LessonBench -- <FSX root or local copy> <repo root> \
        --mapdata %LOCALAPPDATA%\FsxLearningCenter\mapdata.json [--coverage fsx|msfs] [--lesson Id,Id] [--out dir]

- The lesson is built as the instructor builds it: patches, Bremerton shift, runway polygons, FSX magnetic variation,
  start corrections, radios and autopilot of the FSX .flt.
- `BenchSim`: point-mass aircraft (power-required curve per aircraft), FSX navaids (msfs/compat/fsx-navaids.json) at
  their MSFS positions (mapdata.json), runways from mapdata.json. `--coverage msfs`: VOR/ILS ranges x0.65 (assumption
  from the ATP 2 measurements), except the VORs of our navaid package.
- `Pilot`: flies the script's tolerance targets, Rod's texts (headings, altitudes, speeds, radios, gear, flaps, keys),
  "Rod is flying" = hands off, takeoff and landing on the script's runway.
- Output: `summary.md` and one log per lesson in the out folder.
- `--old-autopilot-section`: read only `[AutoPilot.0]` as before 30/11 (Student 3 stays in the first climb demo).
- `--jump 1|2`: 10 s after the start, the test jump of the lesson (1 = Ctrl+Shift+J, 2 = Ctrl+Shift+K in the instructor), to try the end of a lesson again.
- Not in the solution on purpose: it changes nothing in the shipped projects.
