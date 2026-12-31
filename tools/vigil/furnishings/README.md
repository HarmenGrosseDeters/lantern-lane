# Furniture from outside models

`models.json` lists the pieces in `src/LanternLane.Vigil.Godot/Furnishings`: where each comes from (Poly Haven, Objaverse 1.0, Thingi10K),
its height in metres, its triangle budget, which painted skin each material gets, and an optional tint.

**Licences.** Only CC0 and CC BY. No NC, ND, SA, GPL or unclear licences, nothing with a brand, a known character, a real person, or copied
from a game or film. Every new piece gets a row in `Furnishings/CREDITS.md`. Source files are never committed.

```
python3 -I fetch.py /tmp/furniture            # download the sources
python3 -I prepare.py /tmp/furniture          # list materials, shrink base-colour pictures (needs Pillow)
dotnet run -c Release -- /tmp/furniture ../../../src/LanternLane.Vigil.Godot/Furnishings .
```

The C# tool reads each model with geometry3Sharp (`GLTFReader`, STL), welds it (`MergeCoincidentEdges`), reduces it (`Reducer`, boundaries
kept), takes the source's colour at each corner and writes a `.furn` file. It also prints what `MeshRobustRepair` says about each whole
piece and how far the reduced shape is from the source. Only the closed scans keep the repaired mesh: furniture is built from many open
shells, which repair would fuse.

`.furn`: `FURN1`, number of parts; per part the skin name, the triangle count, and per corner position and normal (six floats, metres,
y up) and the source colour (three bytes). `Room3D/Furnishing.cs` loads it; `Room3D/FurnishingShow.tscn` shows all pieces side by side:

```
godot --path src/LanternLane.Vigil.Godot res://Room3D/FurnishingShow.tscn -- --shot=/tmp/pieces.png
```
