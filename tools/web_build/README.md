# The villa in the browser (PC and iPad)

Godot 4.8 has no official web export for C#. This build uses the unofficial fork
[ComplexRobot/godot](https://github.com/ComplexRobot/godot) (branch `4.8`, MIT) with the small fixes in
`godot-fork-fixes.patch`. No binaries are committed.

```
tools/web_build/engine.sh ~/villa-web                       # once, about an hour (needs emsdk 6.0.1 activated)
python3 tools/web_build/build.py --editor ~/villa-web/godot/bin/godot.linuxbsd.editor.x86_64.mono \
    --nupkgs ~/villa-web/nuget9 --out /tmp/villa-build      # each new version, about 5 minutes
```

The result is `Spukvilla-web.zip`: the exported page and `Start-Spukvilla.exe` (from `host/`), which serves it over
HTTPS on the home network and passes the network-play packets between the two browsers. `PLAYER-README.txt` tells
the players what to do.

What differs from the Windows game: .NET 9, no zlib and no cryptographic random numbers, network play through
`WebLink` instead of UDP, and tap play is on by default on touch screens.
