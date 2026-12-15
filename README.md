<p align="center">
  <img width="420" alt="osu! logo" src="assets/lazer.png">
</p>

# Lazer

An optimized fork of [ppy/osu](https://github.com/ppy/osu), built together with a matching [osu-framework fork](https://github.com/HerAnsu/osu-framework).

The main goal here is cutting down performance bottlenecks in rendering and beatmap/gameplay processing, along with adding a few useful features and fixing bugs present in the upstream client.

## What's different from upstream

- **Lower latency**: reduced input and audio latency through [HerAnsu/osu-framework](https://github.com/HerAnsu/osu-framework).
- **Renderer & shaders**: lighter rendering pipeline and simplified shaders for better frame pacing.
- **Faster loading & gameplay**: quicker beatmap loading, difficulty calculation, and skin/audio lookups with less memory overhead.
- **Editor improvements**: added a live strain graph on the timeline and various quality-of-life tweaks.
- **Bug fixes**: patched a bunch of upstream crashes and editor/gameplay bugs (audio track crashes, broken slider scaling, hitsound glitches, timeline freezes, etc.).

Full details are in [CHANGELOG.md](CHANGELOG.md).

## Downloads & Branches

Prebuilt portable archives (Windows x64 `.zip` and Linux x64 `.tar.gz`, self-contained with the custom framework bundled) are on the [Releases](https://github.com/HerAnsu/osu/releases) page:

- **`lazer`** — main stable release branch, updated every 1–2 months.
- **`tachyon`** — preview branch tracking newer upstream changes with our optimizations.
- **`optimized`** — beta / pre-release branch with the latest optimizations and experimental changes first.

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
