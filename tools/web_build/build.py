#!/usr/bin/env python3
"""Builds the villa for the browser (PC and iPad) and packs it with its start program into a zip.

The repository is left alone: everything the web export needs to differ is changed in a copy.
Usage: build.py --editor <godot editor from engine.sh> --nupkgs <work dir>/nuget9 --out <new dir>
"""
import argparse, os, shutil, subprocess, zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
GAME = "src/LanternLane.Hunt.Godot"

WEB_PRESET = """
[preset.{n}]

name="Web"
platform="Web"
runnable=true
export_filter="all_resources"
include_filter="icon.png,icon.ico,Data/*.json,Data/*.txt,Sounds/*.wav,Sounds/SOUNDS.md,Art/*.jpg,Art/*.png,Art/*.json,Art/rooms/*.jpg,Art/sprites/*.png,Art/props/*.png,Art/manor/*"
exclude_filter=""
export_path=""
script_export_mode=2

[preset.{n}.options]

variant/thread_support=true
variant/extensions_support=false
vram_texture_compression/for_desktop=true
vram_texture_compression/for_mobile=true
html/canvas_resize_policy=2
html/focus_canvas_on_start=true
threads/emscripten_pool_size=8
threads/godot_pool_size=4
"""

WEB_PROPERTIES = """  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <JsonSerializerIsReflectionEnabledByDefault>true</JsonSerializerIsReflectionEnabledByDefault>
  </PropertyGroup>
  <ItemGroup>
    <TrimmerRootAssembly Include="LanternLane.Hunt.Core" />
  </ItemGroup>
</Project>"""


def replace(path, old, new):
    text = path.read_text(encoding="utf-8")
    if old not in text:
        raise SystemExit(f"{path}: expected to find {old!r}")
    path.write_text(text.replace(old, new, 1), encoding="utf-8")


def prepare(source, nupkgs):
    def tracked(folder):
        out = subprocess.check_output(["git", "ls-files", "-z"], cwd=ROOT / folder).decode()
        return [f"{folder}/{name}" for name in out.split("\0") if name]

    # the repository and, one by one, its submodules (geometry3Sharp)
    modules = subprocess.check_output(["git", "config", "-f", ".gitmodules", "--get-regexp", r"\.path$"], cwd=ROOT)
    folders = ["."] + [line.split(" ", 1)[1] for line in modules.decode().splitlines()]
    for name in (name for folder in folders for name in tracked(folder)):
        if (ROOT / name).is_dir():  # a submodule's own entry
            continue
        (source / name).parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / name, source / name)

    for project in ("LanternLane.Core", "LanternLane.Hunt.Core", "LanternLane.Hunt.Godot"):
        replace(source / f"src/{project}/{project}.csproj", "<TargetFramework>net10.0<", "<TargetFramework>net9.0<")
    game = source / GAME
    replace(game / "LanternLane.Hunt.Godot.csproj", "</Project>", WEB_PROPERTIES)
    (game / "Program.cs").write_text("{}\n")  # a web build is a program, and needs a (here empty) start
    (source / "global.json").unlink()
    (source / "nuget.config").write_text(
        '<?xml version="1.0"?>\n<configuration><packageSources>'
        f'<add key="local" value="{nupkgs}" /><add key="nuget" value="https://api.nuget.org/v3/index.json" />'
        "</packageSources></configuration>\n")

    replace(game / "project.godot", "[rendering]\n", "[rendering]\n\ntextures/vram_compression/import_etc2_astc=true\n")
    with open(game / "project.godot", "a") as settings:
        settings.write("\n[audio]\n\ngeneral/default_playback_type.web=0\n")  # the game mixes its own sound
    presets = game / "export_presets.cfg"
    number = presets.read_text().count(".options]")
    with open(presets, "a") as f:
        f.write(WEB_PRESET.format(n=number))
    # The game reads its sounds as plain files; imported, they would be missing from the pack.
    for sound in (game / "Sounds").glob("*.wav"):
        Path(f"{sound}.import").write_text('[remap]\n\nimporter="keep"\n')


def main():
    args = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    args.add_argument("--editor", required=True, type=Path)
    args.add_argument("--nupkgs", required=True, type=Path)
    args.add_argument("--out", required=True, type=Path)
    a = args.parse_args()
    out = a.out.resolve()
    if out.exists() and any(out.iterdir()):
        raise SystemExit(f"{out} is not empty")
    source, pack = out / "source", out / "Spukvilla-iPad"
    web = pack / "web"
    web.mkdir(parents=True)

    prepare(source, a.nupkgs.resolve())
    # A package cache of its own: the net9.0 packages carry the same version number as the official ones.
    env = dict(os.environ, NUGET_PACKAGES=str(out / "packages"), DOTNET_CLI_TELEMETRY_OPTOUT="1")
    subprocess.run([str(a.editor.resolve()), "--headless", "--path", str(source / GAME),
                    "--export-release", "Web", str(web / "index.html")], env=env, check=True)
    if not (web / "index.wasm").exists():
        raise SystemExit("the export made no index.wasm; see the messages above")

    host = out / "host"
    subprocess.run(["dotnet", "publish", str(ROOT / "tools/web_build/host/Start-Spukvilla.csproj"), "-c", "Release",
                    "-r", "win-x64", "--self-contained", "-p:PublishSingleFile=true", "-o", str(host),
                    "--artifacts-path", str(out / "host-obj")], check=True)
    shutil.copy2(host / "Start-Spukvilla.exe", pack)
    shutil.copy2(ROOT / "tools/web_build/PLAYER-README.txt", pack / "README.txt")

    with zipfile.ZipFile(out / "Spukvilla-web.zip", "w", zipfile.ZIP_DEFLATED) as z:
        for f in sorted(pack.rglob("*")):
            z.write(f, f.relative_to(out))
    print(out / "Spukvilla-web.zip")


if __name__ == "__main__":
    main()
