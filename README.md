# Lantern Lane

An original 2D top-down co-op ghost-hunting game for ages 10–12, built with **Godot 4.8 .NET** on top of a standalone pure-C# geometry/simulation core powered by [`geometry3Sharp`](https://github.com/HarmenGrosseDeters/geometry3Sharp).

## Repository Layout

- `src/LanternLane.Core/` — Plain C# library (`net10.0`) with all geometry, navigation, AI, and simulation logic. Zero Godot dependencies.
- `src/LanternLane.Godot/` — Thin Godot 4.8 .NET client that only renders `WorldSnapshot` frames, synthesizes procedural sound effects, and reads gamepad/keyboard input.
- `tests/LanternLane.Core.Tests/` — xUnit test suite covering flashlight cone clipping, visibility polygons, hiding cutouts, CDT navmesh rebuilds, `2^k` scale invariance, flour footprints, scare meter resets, and determinism.
- `external/geometry3Sharp/` — Git submodule pinned to an exact `master` commit SHA. Never edited directly; library bugs are filed as issues on `geometry3Sharp` with procedural repros.

## Running Core Tests

```bash
git clone --recurse-submodules https://github.com/HarmenGrosseDeters/lantern-lane.git
cd lantern-lane
dotnet test LanternLane.sln -c Release
```

## Running the Game (Godot 4.8 .NET)

Requires **Godot 4.8 .NET** and the **.NET 10 SDK**. Open `src/LanternLane.Godot/project.godot` in Godot 4.8 .NET, or run:

```bash
godot --path src/LanternLane.Godot
```

### Controls (MVP)

| Action | Player 1 — The Lighter | Player 2 — The Tinkerer |
| --- | --- | --- |
| Move | Gamepad 0 Left Stick / `WASD` | Gamepad 1 Left Stick / Arrow Keys |
| Aim | Gamepad 0 Right Stick / Mouse (optional) | Gamepad 1 Right Stick |
| Interact (hide / bar door / trap) | Gamepad 0 `A` / `E` | Gamepad 1 `A` / `Enter` |
| Toggle Flashlight | Gamepad 0 `B` / `F` | Gamepad 1 `B` / `Right Shift` |
| Toggle Navmesh Debug | `Tab` / Back | `Tab` / Back |
| Restart Run | `R` / Start | `R` / Start |
