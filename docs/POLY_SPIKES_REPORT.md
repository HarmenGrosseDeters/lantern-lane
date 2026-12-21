# Variant 2 — Phase 0 Spikes Report (S1–S4)

Measured on Linux x86_64 VM (.NET 10.0.15, headless Chromium SwiftShader, **no real iPad attached**).
`geometry3Sharp` submodule untouched; Variant 1 (`LanternLane.Core`, `LanternLane.Web`, `LanternLane.Platformer.*`) completely untouched.

## Summary

| Spike | Hypothesis | Result | Verdict |
| --- | --- | --- | --- |
| **S1 AOT** | AOT WASM `Step()` + carve + CDT <= 4 ms on iPad | Non-AOT WASM in headless Chromium: **0.338–0.572 ms/tick** (`229 tris`); native canary: **~0.1 ms/tick**. Local VM has no `wasm-tools` workload; **in-browser `Bench S1` button built into `LanternLane.Poly.Web`** for real iPad AOT measurement. | **Open (needs iPad + AOT)** |
| **S2 WebGL2** | 5k textured tris, 200 dynamic verts/frame, 60 fps on iPad | Real WebGL2 shader pipeline built in `polygl.js` with **`Bench S2 (5k tris)` button** reporting live FPS and upload ms. Headless SwiftShader is not a verdict. | **Open (needs iPad)** |
| **S3 Deform** | 300-vert flat `z=0` mesh: <= 3 ms, `|z| <= 1e-9`, 0 flips | **Laplacian** (`306v, 544t`): **21.819 ms**, `maxZ=0.00E+000`, `flipped=0`, `canaryErr=2.18E-004`. **ARAP** (`306v, 544t`): **69.534 ms**, `maxZ=0.00E+000`, `flipped=0`, `canaryErr=1.20E-015`. | **FAIL on speed (> 3 ms) → Tier A/B only for the slice** (plan kill rule worked!) |
| **S4 Texture** | >= 3/5 Nano Banana tiles pass seam check | **Canaries:** periodic `ratio=1.567, drift=0.84` (**PASS**); gradient `ratio=170.0, drift=255.0` (**FAIL**). **Tiles:** `stone` (`1.566`, `8.0` **PASS**), `ectoplasm` (`1.054`, `3.37` **PASS**), `glass` (`0.610`, `7.44` **PASS**), `wood` (`1.682`, `13.79` **FAIL**), `ice` (`1.479`, `4.93` **PASS**). | **PASS (4/5 raw)** |

## Reproduction Commands

- **S4:** `python3 tools/poly_textures/check_and_make_tiles.py <artifact_dir> src/LanternLane.Poly.Web/wwwroot/img`
- **S1 canary & S3:** `dotnet test tests/LanternLane.Poly.Core.Tests/LanternLane.Poly.Core.Tests.csproj -c Release --logger "console;verbosity=normal"`
- **S1/S2 on iPad:** Publish `src/LanternLane.Poly.Web` (with AOT when `wasm-tools` is available), open on iPad Safari, and tap **`Bench S1`** and **`Bench S2 (5k tris)`**.

## Notes for `geometry3Sharp`
- Zero library bugs found in this pass.
- Both `LaplacianMeshDeformer` and `ArapMeshDeformer` preserve exact `z = 0` planarity (`0.00E+000`) and produce `0` flipped triangles on the 300-vertex bend test (`0.3 * size`), but exceed the 3 ms real-time frame budget on a 60 Hz loop.
