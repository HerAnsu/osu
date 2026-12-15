<p align="center">
  <img width="420" alt="osu! logo" src="assets/lazer.png">
</p>

# osu! (HerAnsu fork)

[![Release](https://github.com/HerAnsu/osu/actions/workflows/release.yml/badge.svg)](https://github.com/HerAnsu/osu/actions/workflows/release.yml)
[![Latest release](https://img.shields.io/github/v/release/HerAnsu/osu?label=release)](https://github.com/HerAnsu/osu/releases/latest)

Personal fork of [ppy/osu](https://github.com/ppy/osu) (lazer), built against a matching [osu-framework fork](https://github.com/HerAnsu/osu-framework).

Mainly exists because I wanted lower input/audio latency, fewer frame drops on heavy maps, and a handful of editor fixes that weren't in upstream yet.

## What's different from upstream

- **Lower input & audio latency** (in [HerAnsu/osu-framework](https://github.com/HerAnsu/osu-framework)): tighter input polling/dispatch, lower audio buffer overhead.
- **Renderer & shader work**: simplified hot-path math in draw nodes/paths, stripped redundant work from Veldrid batching/FBOs, and trimmed expensive ops (`exp`, `pow`, `length`) in the framework shaders.
- **Beatmap loading & diffcalc**: faster `.osu` decoding (exact IEEE-754 decimal parser, lazy `SliderPath` evaluation during decode), deduplicated `Aim`/`AimWithoutSliders` work, and lower GC pressure in `ScoreProcessor`, `DrainingHealthProcessor`, and skin sample lookups.
- **Editor fixes**: various mapping/timeline/slider bugs patched along the way.

Full commit-by-commit notes are in [CHANGELOG.md](CHANGELOG.md).

## Downloads

Prebuilt portable archives (Windows x64 `.zip` and Linux x64 `.tar.gz`, self-contained with the custom framework bundled) are on the [Releases](https://github.com/HerAnsu/osu/releases/latest) page.

> Unofficial fork — score submission to Bancho isn't supported. Use official [ppy/osu](https://github.com/ppy/osu) for ranked play.

## Building from source

Requires [.NET 10 SDK](https://dotnet.microsoft.com/download). Clone both repos side by side so the framework reference resolves:

```shell
git clone https://github.com/HerAnsu/osu.git
git clone https://github.com/HerAnsu/osu-framework.git
cd osu
```

Link the local framework and run in `Release` (don't benchmark `Debug`, it's much slower):

```shell
# Windows (PowerShell)
./UseLocalFramework.ps1
dotnet run -c Release --project osu.Desktop

# Linux / macOS
./UseLocalFramework.sh
dotnet run -c Release --project osu.Desktop
```

## Upstream & Licence

Forked from [ppy/osu](https://github.com/ppy/osu). Licensed under the [MIT licence](LICENCE); game assets remain under their original terms.
