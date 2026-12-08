# Third-party notices

The MIT license in [LICENSE](LICENSE) covers the code and the documents written for this project. It does **not** cover the material below, which keeps its own owners and terms.

## Not in this repository

Rod Machado's lessons, voice recordings and texts, the FSX Learning Center pages, the lesson flights, the certificates and the Jeppesen SIMCharts belong to their owners (Microsoft Corporation, Rod Machado, Jeppesen). They are **not** in this repository and are never distributed with the mod: the setup copies them from the user's own copy of Microsoft Flight Simulator X (and, for seven sentences, of Microsoft Flight Simulator 2002) to the user's own PC.

## In this repository, not under the MIT license

| What | Where | Owner and terms |
|---|---|---|
| Logos, box art, splash screens and parts of the interface of Microsoft Flight Simulator 2002, 2004 and X | `src/RodMachado.Setup/wwwroot/img`, `src/RodMachado.Instructor/wwwroot/img` and the themes of the panel | Trademarks and exclusive property of Microsoft Corporation, used only as a tribute, with no commercial purpose (see the legal notice in the [README](README.md#legal-notice)). Do not reuse them outside this mod. |
| DejaVu fonts (`DejaVuSans*.ttf`, `rml-sans*.ttf`, `rml-cond*.ttf`) | `src/RodMachado.FsxAssets/Fonts`, `src/RodMachado.Instructor/wwwroot/fonts` | DejaVu fonts license (Bitstream Vera / Arev, free to use and redistribute). |
| Map tiles shown in Flight analysis | downloaded at run time, not stored here | © OpenStreetMap contributors, [ODbL](https://www.openstreetmap.org/copyright). |

## Packages used at build time

| Package | License |
|---|---|
| SkiaSharp | MIT |
| LTRData.DiscUtils (Iso9660, Udf) | MIT |
| Microsoft.Web.WebView2 | Microsoft (BSD-style) license of the WebView2 SDK |
| xUnit, coverlet, Microsoft.NET.Test.Sdk (tests only) | Apache-2.0 / MIT |

`SimConnect.dll` and the MSFS 2024 SDK tools are **not** in the repository: each developer uses the copy of their own MSFS 2024 SDK (see [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)). The released setup includes `SimConnect.dll` from the MSFS 2024 SDK (© Microsoft Corporation), which the instructor needs to talk to the simulator.
