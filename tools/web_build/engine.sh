#!/usr/bin/env bash
# Builds the Godot editor, the web template and the .NET 9 assemblies that the browser build of the villa needs.
# Takes about an hour on 4 cores. Needs: git, python3 with scons and zstandard, emsdk 6.0.1 (activated),
# the .NET 10 SDK with the workloads wasm-tools and wasm-tools-net9.
# Usage: engine.sh <work dir>
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
mkdir -p "$1"; work=$(cd "$1" && pwd)

# Unofficial fork of Godot 4.8 with C# web export (MIT), at the commit this was tried with.
[ -d "$work/godot" ] || git clone -b 4.8 https://github.com/ComplexRobot/godot "$work/godot"
cd "$work/godot"
git checkout -q 513fb48
git apply --reverse --check "$here/godot-fork-fixes.patch" 2>/dev/null || git apply "$here/godot-fork-fixes.patch"

editor=bin/godot.linuxbsd.editor.x86_64.mono
scons -j"$(nproc)" platform=linuxbsd target=editor module_mono_enabled=yes vulkan=no accesskit=no wayland=no speechd=no dbus=no fontconfig=no
$editor --headless --generate-mono-glue modules/mono/glue
python3 modules/mono/build_scripts/build_assemblies.py --godot-output-dir=./bin --godot-platform=linuxbsd --push-nupkgs-local "$work/nuget"

# The browser runtime is .NET 9, so the game's assemblies are built a second time for net9.0, from a copy.
rm -rf "$work/net9"; mkdir -p "$work/net9/bin"
cp -r modules version.py "$work/net9/"
cp -r bin/GodotSharp "$work/net9/bin/"
sed -i 's#<TargetFramework>net10.0</TargetFramework>#<TargetFramework>net9.0</TargetFramework>#' \
    "$work"/net9/modules/mono/glue/GodotSharp/{GodotPlugins,GodotSharp,GodotSharpEditor}/*.csproj
(cd "$work/net9" && python3 modules/mono/build_scripts/build_assemblies.py --godot-output-dir=./bin --godot-platform=linuxbsd --push-nupkgs-local "$work/nuget9")

scons -j"$(nproc)" platform=web target=template_release module_mono_enabled=yes
templates="${XDG_DATA_HOME:-$HOME/.local/share}/godot/export_templates/4.8.stable.mono"
mkdir -p "$templates"
cp bin/godot.web.template_release.wasm32.mono.zip "$templates/web_release.zip"
cp bin/godot.web.template_release.wasm32.mono.zip "$templates/web_debug.zip"
echo "Editor: $work/godot/$editor"
echo "Packages for net9.0: $work/nuget9"
