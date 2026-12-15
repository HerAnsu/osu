<p align="center">
  <img width="420" alt="osu! logo" src="assets/lazer.png">
</p>

# Lazer

An optimized fork of [ppy/osu](https://github.com/ppy/osu), built together with a matching [osu-framework fork](https://github.com/HerAnsu/osu-framework).

The main goal here is cutting down performance bottlenecks in rendering and beatmap/gameplay processing, along with adding a few useful features and fixing bugs present in the upstream client.

## What's different from upstream

- **Lower input & audio latency** (via [HerAnsu/osu-framework](https://github.com/HerAnsu/osu-framework)): tighter input polling/dispatch and lower audio buffer overhead.
- **Renderer & shaders**: faster hot-path math in draw nodes and paths, less overhead in Veldrid batching/FBOs, and lighter fragment/vertex shaders (fewer `exp`, `pow`, and `length` calls).
- **Beatmap loading, diffcalc & gameplay**: faster `.osu` decoding (exact IEEE-754 decimal parsing and lazy `SliderPath` evaluation), deduplicated `Aim`/`AimWithoutSliders` work, and lower GC pressure in `ScoreProcessor`, `DrainingHealthProcessor`, and skin sample lookups.
- **Added features**: live difficulty strain waveform on the editor summary timeline, plus quality-of-life tweaks in the editor and mapping tools.
- **Upstream bug fixes**:
  - Track disposal / missing audio crashes when opening or resuming maps ([#29299](https://github.com/ppy/osu/issues/29299)).
  - Editor popover transforms sticking to old selections ([#36069](https://github.com/ppy/osu/issues/36069)) and crashes when scaling selections off-screen or along playfield edges ([#39051](https://github.com/ppy/osu/issues/39051), [#38061](https://github.com/ppy/osu/issues/38061)).
  - Sample banks getting corrupted to `(multiple)` when editing additions ([#38145](https://github.com/ppy/osu/issues/38145)).
  - Deafening slider tick/repeat sample barrage when scrubbing backwards ([#38852](https://github.com/ppy/osu/issues/38852)), lingering slider ticks ([#38467](https://github.com/ppy/osu/issues/38467)), and false unsnap warnings on repeat sliders ([#36165](https://github.com/ppy/osu/issues/36165)).
  - Timeline freezes and duplicate visual points on maps with dense timing sections ([#38903](https://github.com/ppy/osu/issues/38903)).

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
