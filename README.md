# Delightful Diegetics

Replaces 2D HUD elements and popups with diegetic in-world UI and sensory health feedback for Stationeers.

Requires [StationeersLaunchPad](https://github.com/StationeersLaunchPad/StationeersLaunchPad) (and BepInEx) and `interactive-screen-lod`.

## Building & Deploying

```bash
dotnet build DelightfulDiegetics.csproj -c Release
./deploy.sh
```

`deploy.sh` builds in `Release` and replaces `DelightfulDiegetics.dll` atomically (`.tmp` + `mv -f`) so redeploying while Stationeers is running does not corrupt Mono's `mmap`'d assembly.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). AI tools are used for C# coding assistance only; design, review, and in-game testing are human-led. No AI-generated art, models, or audio.

## Credits & Asset Licences

- Project template based on [stationeers-example-mod](https://github.com/aproposmath/stationeers-example-mod) by [aproposmath](https://github.com/aproposmath).
- **Visor icons**: utility icons adapted from [Pictogrammers Material Design Icons](https://pictogrammers.com/library/mdi/) (Apache 2.0); gas, fluid, avionics, and hazard glyphs generated procedurally via `Stationeers.UiKit` (MIT).
- **Sensory audio**:
  - Public Domain / CC0 foley: [*small cough.wav*](https://freesound.org/people/digiella/sounds/701403/) by digiella (CC0 1.0), [FilmCow Recorded SFX](https://filmcow.itch.io/filmcow-sfx) by Jason Steele (CC0), and Freesound Community (*stomach-growl-pish_01*, CC0 / Pixabay License).
  - Commercial sound libraries (used under licence; raw source files excluded from this repository): *Gamemaster Audio Pro Sound Collection*, *Ultimate SFX Bundle - HD Remaster*, *Rust & Blood - SFX Library*, *ROT - Horror Audio Bundle*, and *Echoes - Audio Super Kit*.
  - Geiger clicks, concussion tinnitus, and fallback heartbeat audio generated procedurally in C# (MIT).

## Licence

[MIT License](LICENSE).
