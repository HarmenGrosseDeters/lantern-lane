# Lantern Lane

An original 2D top-down co-op ghost-hunting game for ages 10–12, built on top of a standalone pure-C# geometry and simulation core powered by [`geometry3Sharp`](https://github.com/HarmenGrosseDeters/geometry3Sharp).

**[Villa Mystery (top-down)](https://harmengrossedeters.github.io/lantern-lane/)** · **[Platformer V1 (7 bosses, sprites)](https://harmengrossedeters.github.io/lantern-lane/platformer/)** · **[Platformer V2 (WebGL2 polygons)](https://harmengrossedeters.github.io/lantern-lane/poly/)** *(deployed from `main` via GitHub Pages)*

## Hosts

Both Villa clients share the exact same `LanternLane.Core` simulation (zero duplicated game logic):

- **`src/LanternLane.Web/`** — **Playable in the browser** via Blazor WebAssembly (`net10.0`) with a procedural Canvas 2D renderer, real-time offscreen darkness/bloom lightmap, Web Audio API sound effects, and two-player Gamepad API support.
- **`src/LanternLane.Godot/`** — Thin **Godot 4.8 .NET** desktop client (official Godot 4.8 C# has no Web export; the villa game has a browser build through a fork, see `tools/web_build`).
- **`src/LanternLane.Core/`** — Pure C# library (`net10.0`) referencing `geometry3Sharp` and `geometry3Sharp.Clipper2` directly.
- **`tests/LanternLane.Core.Tests/`** — xUnit test suite covering cone clipping, visibility cutouts, CDT navmesh rebuilds, `2^k` scale invariance, flour footprints, scare resets, trap capture, and determinism.
- **`src/LanternLane.Platformer.Core/`** & **`src/LanternLane.Platformer.Web/`** — **Platformer V1 (painted sprites):** 2D co-op action-platformer spin-off (Lighter girl & Tinkerer boy with 3-frame run art and `BezierCurve2` capes, 7 multi-phase ghost bosses including *The Collector* finale with unique painted wing backdrops, scrolling approach levels with Boss Rush toggle, `DistLine2Segment2` sloped ramps, wall-slide/wall-jump chimneys, `PolygonFont2d` boss sigils, `Clipper2` carving, `ConstrainedDelaunayMesh2` glass shatter, `MarchingQuads` metaballs, `ConvexHull2` shields, `Arrangement2d` Salt-Light Seals, Cozy/Hero difficulty + speedrun timer, 2-player Gamepad API, and bit-for-bit `2^k` replay checks). Shares artwork with `LanternLane.Web` at build time.
- **`src/LanternLane.Poly.Core/`** & **`src/LanternLane.Poly.Web/`** — **Platformer V2 (WebGL2 polygons):** standalone sibling prototype where every visible foreground object is a polygon mesh with world-space seamless Nano Banana tiles, `Clipper2` cutting + `TriangulationMesh2.TryLocate` UV transfer, CDT glass shatter, Tier A/B deformation, soft blobs, live oracles, and built-in S1/S2 iPad benchmarks (`docs/POLY_SPIKES_REPORT.md`).
- **`src/LanternLane.Vigil.Core/`**, **`src/LanternLane.Vigil.Godot/`** & **`tests/LanternLane.Vigil.Core.Tests/`** — **Vigil (Top-Down Polygon Soulslite RPG, Godot 4.8 .NET 10):** 100 % sprite-less 2D ghost-hunting Soulslite powered by `geometry3Sharp` (`Visibility2d`, `NavMeshPath2d`, `PolygonFracture2d.Voronoi`, `ConvexPartition2d.HertelMehlhorn`, `QualityMesh2`, `Arrangement2d`, `Clipper2Polygons`, `BezierCurve2`, `SegmentQuadtree2d`). Features Ethereal ↔ Manifested ghost states, Perfect Parry / Partial Deflect / Riposte, Dodge i-frames + Near-Miss rewards, 4 shrine-refilled tactical traps, 4 sparse mechanical relics (no skill tree, no loot grind), 4-layer procedural polygon animation (2-Bone IK + grounded footsteps, Verlet cloak/chains, Floater MVC cage & soft-blob ghosts, exact `BezierCurve2` weapon smears), and the 4-room *Die Alte Kapelle* vertical slice with *Der Küster von St. Grauen* boss.
- **`.github/workflows/aot-benchmark.yml`** — Manual `workflow_dispatch` benchmark comparing Blazor WASM AOT vs non-AOT publish sizes and headless Chromium frame times for the web apps.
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

## The villa ghost hunt on two PCs (`LanternLane.Hunt.Godot`)

"Die Spukvilla" can be played by two people on two PCs in the same home network. Each has a full screen and mouse.

1. Both PCs run the same build of the game.
2. First PC: `Esc`, "Zu zweit über das Netzwerk", "Spiel eröffnen". If Windows asks about the firewall, allow private networks.
3. Second PC: the same menu, "Mitspielen", then pick the game from the list or type the address the first PC shows.

The first PC runs the rules and the ghost and turns the night pages. If the connection drops, the computer partner takes over. The game listens only while a game is open, on UDP port 47810, and accepts only local network addresses. It is meant for a home network you trust: the traffic is not encrypted.

## The villa ghost hunt by tapping or clicking

A second way to play, chosen in the menu under "Steuerung": tap where the figure shall go, tap doors, stairs, lamps and stars, tap the symbols for the trap, the ear trumpet and the house plan, and keep the finger down to shine. It needs one button only. The ghost pulls more gently on the rope in this way of playing.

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
