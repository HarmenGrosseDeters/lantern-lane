# Lantern Lane

An original 2D top-down co-op ghost-hunting game for ages 10–12, built on top of a standalone pure-C# geometry and simulation core powered by [`geometry3Sharp`](https://github.com/HarmenGrosseDeters/geometry3Sharp).

**[Play the Villa Mystery (top-down co-op) in your browser](https://harmengrossedeters.github.io/lantern-lane/)** · **[Play the 2D Action-Platformer (7 bosses, co-op) in your browser](https://harmengrossedeters.github.io/lantern-lane/platformer/)** *(deployed from `main` via GitHub Pages)*

## Hosts

Both clients share the exact same `LanternLane.Core` simulation (zero duplicated game logic):

- **`src/LanternLane.Web/`** — **Playable in the browser** via Blazor WebAssembly (`net10.0`) with a procedural Canvas 2D renderer, real-time offscreen darkness/bloom lightmap, Web Audio API sound effects, and two-player Gamepad API support.
- **`src/LanternLane.Godot/`** — Thin **Godot 4.8 .NET** desktop client (Godot 4.8 C# does not support Web export).
- **`src/LanternLane.Core/`** — Pure C# library (`net10.0`) referencing `geometry3Sharp` and `geometry3Sharp.Clipper2` directly.
- **`tests/LanternLane.Core.Tests/`** — xUnit test suite covering cone clipping, visibility cutouts, CDT navmesh rebuilds, `2^k` scale invariance, flour footprints, scare resets, trap capture, and determinism.
- **`src/LanternLane.Platformer.Core/`** & **`src/LanternLane.Platformer.Web/`** — 2D co-op action-platformer spin-off in the same universe (Lighter girl & Tinkerer boy with 3-frame run art and `BezierCurve2` capes, 7 multi-phase ghost bosses including *The Collector* finale with unique painted wing backdrops, scrolling approach levels with Boss Rush toggle, `DistLine2Segment2` sloped ramps, wall-slide/wall-jump chimneys, `PolygonFont2d` boss sigils, `Clipper2` carving, `ConstrainedDelaunayMesh2` glass shatter, `MarchingQuads` metaballs, `ConvexHull2` shields, `Arrangement2d` Salt-Light Seals, Cozy/Hero difficulty + speedrun timer, 2-player Gamepad API, and bit-for-bit `2^k` replay checks). Shares artwork with `LanternLane.Web` at build time.
- **`.github/workflows/aot-benchmark.yml`** — Manual `workflow_dispatch` benchmark comparing Blazor WASM AOT vs non-AOT publish sizes and headless Chromium frame times for both web apps.
- **`external/geometry3Sharp/`** — Git submodule pinned to an exact `master` commit SHA. Never edited directly; library bugs are filed as issues on `geometry3Sharp` with procedural repros.

## Run in the Browser (Blazor WebAssembly)

```bash
git clone --recurse-submodules https://github.com/HarmenGrosseDeters/lantern-lane.git
cd lantern-lane
dotnet run --project src/LanternLane.Web/LanternLane.Web.csproj -c Release
```

Or publish a plain static folder (deployable to GitHub Pages or any static server):

```bash
dotnet publish src/LanternLane.Web/LanternLane.Web.csproj -c Release -o out/web
```

## Run Core Tests

```bash
dotnet test LanternLane.sln -c Release
```

## Run on Desktop (Godot 4.8 .NET)

Requires **Godot 4.8 .NET** and the **.NET 10 SDK**. Open `src/LanternLane.Godot/project.godot`, or run:

```bash
godot --path src/LanternLane.Godot
```

### Controls

| Action | Player 1 — The Lighter | Player 2 — The Tinkerer |
| --- | --- | --- |
| Move | Gamepad 0 Left Stick / `WASD` | Gamepad 1 Left Stick / Arrow Keys |
| Aim | Gamepad 0 Right Stick / Mouse (web) | Gamepad 1 Right Stick |
| Interact (hide / bar door / trap) | Gamepad 0 `A` / `E` | Gamepad 1 `A` / `Enter` |
| Toggle Flashlight | Gamepad 0 `B` / `F` | Gamepad 1 `B` / `Right Shift` |
| Toggle Navmesh Debug | `Tab` / Back | `Tab` / Back |
| Restart Run | `R` / Start | `R` / Start |
