# Borrowed from geometry3Sharp

`SoftVisibility2d.cs` and `PolygonGradient2d.cs` are copies from the branch `feat/2d-gradients-soft-lighting` (464fcec) of
[geometry3Sharp](https://github.com/HarmenGrosseDeters/geometry3Sharp), under the Boost Software License. They are here only for the trial in
`docs/vigil/cellar-depth-trial.md`, because the fixed copy in `external/geometry3Sharp` is older than the branch and is not edited here.

Changed in `SoftVisibility2d.cs`: `Math.Atan2` and a plain `HashSet<long>` instead of two helpers that are internal to the library.

Delete this folder when `external/geometry3Sharp` contains both files.
