# FSX Learning Center and Rod Machado lessons for MSFS 2024

[![Build and test](https://github.com/matti157/FSX-Learning-Center-and-Rod-Machado-lessons-for-MSFS-2024/actions/workflows/build.yml/badge.svg)](https://github.com/matti157/FSX-Learning-Center-and-Rod-Machado-lessons-for-MSFS-2024/actions/workflows/build.yml)
[![Version](https://img.shields.io/badge/version-0.9.0-blue)](CHANGELOG.md)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)
![MSFS 2024](https://img.shields.io/badge/MSFS-2024-0b3d91)

**Rod Machado's flying lessons are back.** The interactive, voice-guided lessons that taught a whole generation to fly in Microsoft Flight Simulator 2002, 2004 and X, rebuilt for **Microsoft Flight Simulator 2024**, with Rod's voice, his checkrides, his certificates and the FSX Learning Center.

![Rod Machado's lesson in MSFS 2024](docs/images/hero.jpg)

> [!IMPORTANT]
> **You need your own copy of Microsoft Flight Simulator X.** This mod does **not** contain or redistribute Rod Machado's lessons, his voice, his texts, the lesson flights, the FSX Learning Center, the certificates, the charts or any other content owned by Microsoft, Rod Machado or Jeppesen. FSX is the **data source**: during the setup the mod reads that content from **your own copy** (Steam Edition, installed FSX, DVD or ISO image), copies it to your PC and converts it for MSFS 2024. It never leaves your PC. No FSX, no lessons.
>
> The only pieces of the original games inside the mod are a few interface pictures for the FSX, FS2004 and FS2002 themes (logos, box art, buttons), used as a tribute: see the [legal notice](#legal-notice).

Free mod by **matti157**, version **0.9.0**.

### Before you take off

Let's be honest from the start: **this was not an easy port**. These lessons were written in 2006 for a different simulator, with different physics, different airplanes, different airports and a world that has changed in twenty years. Rod's scripts expect FSX to answer the way FSX did, and MSFS 2024 has opinions of its own.

So: **not everything will be perfect**. Sometimes Rod may ask for a power setting that feels a bit off, or be stricter (or kinder) than you expect at some point of a lesson. Most of these spots have been found, flown again and patched; the ones that could not be patched are explained in the *FSX differences* tab, and *Easy* mode is there for the rest. If you find a new one, please [tell me](#something-wrong): every report makes the next pilot's lesson better.

---

## What you get

- **43 activities in the MSFS 2024 menu**, under *Activities → FSX Rod Machado*, in Rod's order:
  - 8 **Student Pilot** lessons, from the first flight to your first solo;
  - 6 **Private Pilot** lessons, checkride included;
  - 4 **Instrument Rating** lessons, checkride included;
  - 4 **Commercial Pilot** lessons in the Beechcraft Baron G58, checkride included;
  - 4 **Airline Transport Pilot** lessons in the Boeing 737 MAX 8, checkride included;
  - 17 **solo flights** to practise on your own.
- **Rod talks to you and watches you fly**, as he did in FSX: the original lesson scripts run again, with his tolerances, his corrections and his "you did a great job".
- **Learning Center** panel in the toolbar, and as an app in the cockpit tablet:
  - **Messages**: what Rod says, with tips on where things are in the MSFS cockpits;
  - **Lesson Briefing**: Rod's article for the lesson; the simulator waits, paused, until you are ready;
  - **Progression**: the phases of the lesson, to skip ahead;
  - **FSX Learning**: the whole FSX Learning Center (Ground School, Key Topics, glossary), with a search and the FSX keys translated into MSFS commands;
  - **Charts**: the Jeppesen charts and the Seattle sectional of the lessons (with FSX Acceleration or the Steam Edition);
  - **Flight analysis**: your path on a map with airports, VOR, NDB and ILS, and the altitude profile. Click a VOR, NDB or ILS to tune your radios;
  - **Logbook**: every lesson and free flight, with day, night and instrument hours, as the FSX Pilot Records;
  - **Certificates**: pass a checkride and earn the FSX certificate, with your name, to save as an image or a PDF.
- **Free flights recorded too**, with their logbook line. Export any flight as **GPX**, **KML for Google Earth** or a **printable PDF summary**.
- **Easy mode**, with wider tolerances, if Rod is too strict.
- **The look you grew up with**: FSX, FS2004 or FS2002 theme for the setup and the panel, plus a night version.

![Activities menu](docs/images/activities.jpg)

![Every lesson opens with its own briefing screen](docs/images/pre-briefing.jpg)

| | |
|---|---|
| ![Lesson Briefing](docs/images/briefing.png) | ![Flight analysis](docs/images/flight-analysis.png) |
| ![Logbook and certificates](docs/images/logbook.png) | ![A certificate](docs/images/certificate.png) |
| ![FS2004 theme](docs/images/theme-fs2004.png) | ![FS2002 theme](docs/images/theme-fs2002.png) |
| ![FSX Learning](docs/images/fsx-learning.png) | ![Charts](docs/images/charts.png) |
| ![The cockpit tablet](docs/images/efb.png) | ![Setup](docs/images/setup.png) |

---

## The story behind it

I am a programmer and analyst. I built this mod in about three and a half weeks, from 15 November to 8 December 2026, after my 9 hours of daily work... until late at night, and on weekends :) More than 300 commits, two thirds of them between 10 PM and 5 AM. All so that Rod could teach again, in a simulator that deserves him.

### "Isn't this just AI slop?"

Fair question, so here is the honest answer. **Yes, most of the code was typed by an AI** (Claude, by Anthropic). With a full-time job and a few weeks of evenings, it was that or no mod at all.

But slop is what you get when nobody is at the controls. Here somebody was, every night:

- **the decisions were mine**: which road to take every time there were three (and there were always three), what to rebuild and what to leave as Rod wrote it, where a compromise was acceptable and where it was not, the look of every screen;
- **the limits were mine**: nothing taken from Microsoft's games beyond what your own copy gives you, no tricks on MSFS, no shortcuts on licences, no personal data;
- **the testing was mine**: lessons flown in MSFS 2024, crashed, flown again, their logs sent back, the fix tried again the next night. The AI does not own a joystick.

Think of it as a very fast co-pilot who never gets tired of reading log files. The captain still decides where the airplane goes, and still takes the blame for a bad landing. Slop does not get its takeoff trim retuned over seven test flights.

**The mod is completely free.** If you like it and want to reward the time it took, you can make a donation on **[paypal.me/matti157](https://www.paypal.me/matti157)**. Thank you!

---

## Not a simple conversion

Copying the files over would have taken an afternoon. Making the lessons **work** took weeks of test flights, log files read line by line, and a lot of compromises between "what Rod wrote" and "what MSFS 2024 does". Some examples:

**Different physics.** The flight models of MSFS 2024 are far more detailed than those of FSX, and they do not always agree with Rod's numbers.

- In the Airline Transport lessons Rod says "set about 55% N1" to cruise at 280 knots. The LEAP engines of the 737 MAX 8 need much more N1 than the CFM56 of the FSX 737-800 for the same thrust: at 55% the MAX slowed from 297 to 251 knots in two minutes, and Rod ended the lesson because "you seem to be distracted". The windows Rod checks were widened, flight after flight, until a pilot flying by the book passes.
- With the FSX takeoff trim the 737 lifted off **by itself** at 95 knots, long before Rod's "rotate". The trim was retuned over seven test flights.
- The Baron G58 flies different speeds and manifold pressures from the FSX Baron 58, so the checks of the Commercial lessons were adapted to it.
- When Rod holds the power in FSX, the simulator obeys. In MSFS 2024 your physical throttle lever has a say too: the lessons tell you where to put it before Rod hands the airplane back.

**A different world.**

- Runways have been renumbered since 2006 (Bremerton was 01/19 on the charts, it is 02/20 now) and Rod's runway checks had to learn the new numbers.
- Many NDBs and marker beacons used by the lessons have been switched off in the real world, so they are missing in MSFS 2024. This mod brings them back, at the FSX positions and frequencies, in a small navaid package of its own. Some VORs are received much closer than in FSX (Paine: 60 nm in FSX, about 39 in MSFS 2024), so they got their FSX range back too.
- The ILS glide slopes are not always the same angle (Paine 16R: 2.80° in FSX, 3.00° today).
- The weather files of FSX do not exist in MSFS 2024: each lesson now has the weather Rod describes in his briefing.

**Different airplanes and autopilots.** When Rod takes the controls, the mod flies the real autopilot of each airplane: the KAP 140 of the C172, the GFC 700 of the G1000, the Baron's and the 737's. Figuring out the 737 needed dedicated test probes: its autothrottle engages only if you arm it first and then press SPD (just like the real one), and its APP mode, once on, does not want to switch off. Rod's instruments are also highlighted in the MSFS cockpits, which put them in different places.

**Pieces that simply were not there.** FSX drew the "EFIS hoops" of the ILS lesson with its own graphics engine: this mod has its own 3D model of them. Rod's voice plays through the simulator, with his subtitles, and stops when you press Ctrl+] as in FSX.

**And a lot of testing.** More than 40 targeted fixes to the lesson scripts, each with its reason written down; about 70 hints that tell you where things are in the MSFS cockpits; a "robot student" that flies all the scripted lessons in about a minute, to catch what a fix breaks elsewhere; and many, many real flights in MSFS 2024. Where a fix would have changed an exam, it was **not** made: the checkrides keep Rod's tolerances, and the hints tell you how to meet them. An exam is an exam.

---

## What you need

- **Windows 10 or 11, 64-bit.** Nothing else to install: .NET is included in the download.
- **Microsoft Flight Simulator 2024** on PC. The mod never installs into MSFS 2020.
- **Your copy of Microsoft Flight Simulator X**, any of:
  - the Steam Edition;
  - FSX installed from the DVDs;
  - DVD 1 in the drive;
  - an `.iso` image of DVD 1.

  After the installation FSX is no longer needed.
- Optional: the **FSX Acceleration** disc (included in the Steam Edition) for the **lesson charts**.
- Optional: an image of **FS2002 CD 1**, for 7 sentences of Rod that FSX does not have (Student 3 and 5).

### Which lessons with which edition of MSFS 2024

| Edition | Student, Private, Instrument and their solo flights | Commercial (Baron G58) | Airline Transport (737 MAX 8) |
|---|---|---|---|
| Standard | yes, with the **C172 G1000** | no | yes |
| Deluxe, Premium Deluxe, Aviator | yes, with the C172 Classic | yes | yes |

Bought the C172 Classic or the Baron G58 on the Marketplace, or got them with MSFS 2020 Deluxe? They count too: the setup looks for the airplanes you have and shows what it will install before installing. With the C172 G1000, Rod describes the classic instruments and the lessons tell you where they are on the G1000. For the most faithful lessons, use the C172 Classic.

---

## Install

1. Download **`FsxLearningCenter.Setup.exe`** from the [latest release](../../releases/latest): one file, everything is inside.
2. **Close MSFS 2024.**
3. Double-click it. The first start takes a few seconds (the setup unpacks itself). The setup is not signed, so Windows SmartScreen may say "unknown publisher": choose *More info → Run anyway*.
4. Choose where your FSX is (the setup finds it by itself when it can), type your pilot's name for the certificates, and install.
5. Start MSFS 2024 and open **Activities → FSX Rod Machado**.

The setup also installs the **instructor**, the small program that runs Rod's lessons. MSFS 2024 starts it in the background, without windows, and closes it when you quit. You can turn this off in the setup or in the panel (*Commands → Start with MSFS 2024*): then start *FSX Learning Center and Rod Machado lessons for MSFS 2024* from the Start menu before flying a lesson.

### Before your first lesson: the MSFS assistances

Rod expects to be your only instructor. In the MSFS 2024 assistance options, **turn off**:

- **gyro drift**: FSX had none, and Rod expects the heading indicator to be right;
- **anti-stall protection**: Rod teaches stalls and how to recover;
- **auto-trim**: Rod teaches you to trim;
- **assisted takeoff** and **assisted landing**;
- the **piloting tips and notifications**: they talk over Rod.

**Assisted rudder** is up to you; off is closer to the crosswind and slip lessons. The assistances count for every flight, so turn them back on after the lessons if you like them.

---

## Something wrong?

The instructor keeps a log of the last 30 days. In the panel, choose **Commands → Report a problem → Make the zip**, then open an issue with the [*Something does not work* form](../../issues/new?template=1-bug-report.yml) and attach the zip, with a few words: which lesson, at what time, what you did. If Rod says something that does not match MSFS 2024, use the [*lesson behaves differently* form](../../issues/new?template=2-lesson-differs.yml). Questions and ideas are welcome in [Discussions](../../discussions). Your Windows user name and your pilot's name are not in the logs.

### Uninstall

For now by hand, with MSFS 2024 closed:

1. turn off *Commands → Start with MSFS 2024* (or untick it in the setup);
2. delete `FsxLearningCenter_by_matti157` from your `Community2024` folder;
3. delete `%LOCALAPPDATA%\FsxLearningCenter` (your flights and logbook are there: keep a copy if you want them);
4. delete *FSX Learning Center and Rod Machado lessons for MSFS 2024* from the Start menu.

---

## Credits

- **Rod Machado**, for lessons that made flying simple and fun.
- **Microsoft and ACES Studio**, for FS2002, FS2004 and FSX; **Microsoft and Asobo Studio**, for MSFS 2024.
- Map tiles © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors.
- Built with .NET, SkiaSharp, DiscUtils and Microsoft WebView2.

For developers: see [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) and [CONTRIBUTING.md](CONTRIBUTING.md). What changed in each version: [CHANGELOG.md](CHANGELOG.md).

## License

The code of the mod is released under the [MIT license](LICENSE). Pictures, fonts and contents of third parties keep their own owners and terms: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Legal notice

Microsoft Flight Simulator 2002, Microsoft Flight Simulator 2004, Microsoft Flight Simulator X and Microsoft Flight Simulator 2024, their names, logos and box art are trademarks and the exclusive property of Microsoft Corporation. This mod uses some pictures of their interfaces (logos, box art, splash screens, parts of controls) only as a tribute to the beauty of the original games, with no commercial purpose. It is free, and it is not affiliated with, endorsed or sponsored by Microsoft, Asobo Studio or Rod Machado in any way.

Rod Machado's lessons, voice and texts, the FSX Learning Center and the certificates are not in this repository: the setup takes them from the user's own copy of FSX (and, for seven sentences, of FS2002), and they stay on the user's PC.
