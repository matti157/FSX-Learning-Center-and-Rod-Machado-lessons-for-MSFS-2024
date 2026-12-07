# EFIS hoops (Student 6a)

FSX drew the "EFIS hoops" of the ILS lesson (flight `[EFIS] Active=True, Type=Hoops, Mode=ILS`) in its graphics
engine: there is no model file to take from FSX. This folder holds our own model and its SimObject:

- `generate_hoop.py` writes `PackageSources/SimObjects/Misc/RML_Hoop/model/RML_Hoop.gltf` + `.bin`
  (a flat 12-sided yellow band, 40 m across, 2 m wide, like the FSX hoops);
- SimObject layout required by the MSFS 2024 package tool (any unexpected file stops the build): `sim.cfg`
  (title "RML Hoop", category SimpleObject), `model/model.cfg` -> `model/RML_Hoop.xml` (LODs) -> `RML_Hoop.gltf`;
  no texture folder (no textures). First build on 19/11 failed with "Failed to load container file info" with
  model.cfg pointing at the glTF directly and an empty `texture` folder holding a `.keep` file.
- `RodMachadoHoops.xml` is the SDK project. Build once on the developer PC with the MSFS 2024 SDK:
  `"C:\MSFS 2024 SDK\Tools\bin\fspackagetool.exe" RodMachadoHoops.xml -nopause` (the tool may start MSFS to build);
  the output goes to `Packages\rodmachado-hoops\SimObjects\Misc\RML_Hoop`.
- The installer copies the compiled SimObject into `FsxLearningCenter_by_matti157\SimObjects\Misc\RML_Hoop`
  (or the sources, if no build is there).
- The instructor places them with SimConnect along the NAV1 ILS (`EfisHoops`), every 300 m, from the glide slope
  antenna to 6 nm. Test commands: `hoop [m]` (one hoop ahead), `hoop ils`, `hoop off`.
