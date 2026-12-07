# Mission bridge (developer only)

`RML_Bridge.spb` is a small mission script loaded by every lesson activity through `[ObjectFile]`.
It turns L:vars written by the instructor app (SimConnect) into mission actions that an external
client cannot run directly (`SimConnect_ExecuteAction` answers ACTION_NOT_FOUND):
`DialogAction` (Rod's voice through the sim audio) and `FocusInstrumentAction` (instrument highlight).

It contains **no FSX or Microsoft content**: only triggers and file names. The voice clips are copied
by the installer from the user's own FSX. The developer compiles it once and commits `bin/RML_Bridge.spb`;
the installer project copies it next to the exe (`bridge/RML_Bridge.spb`) when present.

## Build (MSFS 2024 SDK)
`PackageSources/Bridge/RML_Bridge.xml` is generated: edit `clips.txt` or the tables in
`generate_bridge.py`, then run `python generate_bridge.py`.

From a terminal, with MSFS 2024 closed:

```
cd msfs\bridge
"C:\MSFS 2024 SDK\Tools\bin\fspackagetool.exe" RodMachadoBridge.xml
```

The package tool starts the simulator in the background to compile. The result is under
`Packages\rodmachado-bridge\` (find `RML_Bridge.spb`): copy it to `bin\RML_Bridge.spb`.
Alternatively open `RodMachadoBridge.xml` in Developer Mode → Project Editor and use Build All.

## L:vars
| L:var | Value | Action |
|---|---|---|
| `RML_SAY` | n | DialogAction with clip n of `clips.txt` (Rod's FSX recording, original MS ADPCM; the last 7, s3-61…66 and s5-15, come from FS2002) |
| `RML_FOCUS` | n / -n | highlight instrument n (up to 120 s) / stop highlighting it |

`clips.txt` holds only the FSX clip file names (lower case). The installer copies the clips from the
user's FSX next to `RML_Bridge.spb`. The app maps names to indexes with `BridgeClips` (embedded copy of
`clips.txt`) and instruments with `BridgeInstruments`; tests keep both in sync with the XML.

Instructor commands: `rod CLIP` (e.g. `rod p1-1`), `focus` (list), `focus NAME|N [seconds]`.
