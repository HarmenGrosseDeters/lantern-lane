#!/bin/sh
# Makes LanternLaneVigil-Windows-x64.zip, which starts straight into Room3D/DuelRoom3D.tscn (feature "duel" in project.godot).
# Needs Godot 4.8 .NET with its export templates, the .NET 10 SDK and zip. Works on Linux too.
# usage: tools/vigil/export_windows.sh <godot> [folder for the result, default build]
set -eu
godot=$1
root=$(cd "$(dirname "$0")/../.." && pwd)
mkdir -p "${2:-$root/build}"
out=$(cd "${2:-$root/build}" && pwd)
name=LanternLaneVigil-Windows-x64
rm -rf "$out/$name" "$out/$name.zip"
mkdir -p "$out/$name"
cd "$root/src/LanternLane.Vigil.Godot"
"$godot" --headless --path . --import >"$out/import.log" 2>&1
"$godot" --headless --path . --export-release "Windows Desktop" "$out/$name/LanternLaneVigil.exe" >"$out/export.log" 2>&1
if grep "ERROR:" "$out/export.log"; then exit 1; fi
for f in LanternLane.Vigil.Godot.dll LanternLane.Vigil.Core.dll geometry3Sharp.dll GodotSharp.dll hostfxr.dll coreclr.dll; do
  ls "$out/$name"/data_*/"$f" >/dev/null
done
# Notepad and cmd want Windows line ends
for f in LIESMICH.txt "Alte Raeume.bat" "Starkes Licht.bat" Villa.bat Gruft.bat Duell.bat Rolle.bat Lichtmagie.bat Ruestung.bat Stabkampf2D.bat Koeder.bat Biegen.bat Zweikampf.bat; do sed 's/\r$//; s/$/\r/' "$root/docs/vigil/zip/$f" >"$out/$name/$f"; done
# the makers of the furniture ask to be named wherever their models go (CC BY)
cp Furnishings/CREDITS.md "$out/$name/CREDITS.md"
cp Side2D/ART.md "$out/$name/BILDER.md"
(cd "$out" && zip -q -r "$name.zip" "$name")
ls -l "$out/$name.zip"
