# Delightful Diegetics

Replaces Stationeers 2D HUD panels and popups with in-world displays and sensory health cues.

Requires [StationeersLaunchPad](https://github.com/StationeersLaunchPad/StationeersLaunchPad) (BepInEx) and `interactive-screen-lod`.

## Features

- **Fabricator Monitors**: Direct 3D crosshair screens on survival printers (`SimpleFabricatorBase`), replacing the 2D recipe popup. Includes custom CRT fascia meshes with bolted maintenance hatches for all 7 MkI printers, DLC filtering, and continuous print queuing when materials are missing.
- **Console Circuitboards & Motherboards**: Non-destructive `Stationeers.UiKit` live and config screens for Gas Display, Power Control, Hash Display, Graph Display, Door Control, Mode Control, Solar Control, Air Control, Airlock Control, and Advanced Airlock Control (plus optional CCTV support). Split-pane terminal screens for Sorter, Logic, Comms (dish attitude schematic, inline hail, RF carrier scope), Map (terrain, minables, fog, sector inspector, beacons), Rocket (telemetry, flight profile, unified orbital star map and site inspector), and Programmable Chip (syntax-highlighted IC10 editor with menu bar, `#include` preprocessor, optimising minifier, Open/Save As/Backups file dialog with folders, and `StationeersIC10Editor` launcher mode). Adapts for `1x1`, `1x2`, `2x1`, Large, and Modular consoles, with optional safe interior-default airlock cancel and Emergency Override.
- **Handheld Labeller & Utility Cartridges**: Monochrome LCD and arm-IK zoom on the Labeller for renames, logic values, and plain Signage text signs. Redesigned screens with Alt-zoom for Atmos Analyser, Network Analyser, Configuration, Deep Miner, Tracker, Access Controller, Ore Scanner, and craftable Medical (`CartridgeMedical`) cartridges.
- **Cable & Pipe Analyser LCDs**: Read-only monochrome LCD readouts on Cable, Gas Pipe, and Liquid Pipe Analysers (pressure, temperature, top-3 gas/liquid icons, electrical load) with preset-linked tooltip suppression.
- **Helmet Visor & Biometrics HUD**: 3D visor projection for suit telemetry, exterior atmosphere, ECG/droid diagnostics, EVA flight data, compass, warnings, and inline multiplayer comms.
- **Contextual HUD & Hand Reminder**: Auto-hides hands and clothing strips until needed (Alt, slot hotkeys, or open inventory). Adds first-person tool jostle and stereo foley when picking up with a full hand.
- **Modals & In-World Stationpedia**: Replaces vanilla 2D text/confirmation dialogues with `Stationeers.UiKit` modals, enables inline keyboard typing on 3D screens, and adds craftable Stationpedia tablet cartridge and console circuitboard kiosks.

## Building & Deploying

```bash
dotnet build DelightfulDiegetics.csproj -c Release
./build.sh
```

`build.sh` builds `Release`, runs the test suite, and swaps `DelightfulDiegetics.dll` atomically (`.tmp` + `mv -f`) to avoid Mono `mmap` corruption during live redeploys.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). AI tools are used for C# coding assistance only; design, review, and testing are human-led. No AI-generated art, models, or audio.

## Credits & Asset Licences

- Template based on [stationeers-example-mod](https://github.com/aproposmath/stationeers-example-mod) by [aproposmath](https://github.com/aproposmath).
- IC10 editor concepts and file format compatibility informed by [StationeersIC10Editor](https://github.com/aproposmath/StationeersIC10Editor) by [aproposmath](https://github.com/aproposmath) (MIT).
- **Visor & medical monitor icons**: Human-made Signage/ISO PNGs and icons adapted from [Pictogrammers Material Design Icons](https://pictogrammers.com/library/mdi/) (Apache 2.0); avionics prograde/retrograde reticles and tiling hazard stripes generated in C# via `Stationeers.UiKit` (MIT).
- **Sensory audio**:
  - CC-BY 4.0: [Old PC startup / POST beep (#262223)](https://freesound.org/people/magedu/sounds/262223/) by [magedu](https://freesound.org/people/magedu/) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/), trimmed and faded).
  - CC0 / Public Domain: [*small cough.wav*](https://freesound.org/people/digiella/sounds/701403/) by digiella (CC0 1.0), [FilmCow Recorded SFX](https://filmcow.itch.io/filmcow-sfx) by Jason Steele (CC0), and Freesound Community (*stomach-growl-pish_01*, CC0 / Pixabay License).
  - Licensed commercial libraries (raw files excluded from repo): *Gamemaster Audio Pro Sound Collection*, *Ultimate SFX Bundle - HD Remaster*, *Rust & Blood - SFX Library*, *ROT - Horror Audio Bundle*, and *Echoes - Audio Super Kit*.
  - Geiger clicks, tinnitus, and fallback heartbeat generated in C# (MIT).

## Licence

[MIT License](LICENSE).
