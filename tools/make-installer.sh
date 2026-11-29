#!/usr/bin/env bash
# Linux counterpart of make-installer.ps1: packs a Windows build (BuildWindows.Build output) into ONE setup exe.
# The same tools/installer/Setup.cs is compiled with the Roslyn compiler and the .NET Framework 4.7.1 reference
# assemblies that ship inside the Unity editor, so no Windows, Mono or .NET install is needed.
#   tools/make-installer.sh [build_dir] [version]   (defaults: Build/SariDolmus, GameVersion.Current)
# Needs: python3 with Pillow (icon). UNITY_EDITOR_DATA overrides the editor's Data folder.
set -euo pipefail

repo="$(cd "$(dirname "$0")/.." && pwd)"
build="${1:-$repo/Build/SariDolmus}"
version="${2:-$(grep -oP 'Current\s*=\s*"\K[^"]+' "$repo/unity/SariDolmus/Assets/Scripts/Core/GameSettings.cs")}"
data="${UNITY_EDITOR_DATA:-$HOME/Unity/Hub/Editor/6000.6.9f1/Editor/Data}"
csc="$(ls "$data"/DotNetSdk/sdk/*/Roslyn/bincore/csc.dll | head -1)"
dotnet="$data/DotNetSdk/dotnet"
ref="$data/MonoBleedingEdge/lib/mono/4.7.1-api"

[[ -f "$build/SariDolmus.exe" ]] || { echo "SariDolmus.exe not found in $build (run BuildWindows.Build first)" >&2; exit 1; }
[[ -f "$csc" && -x "$dotnet" ]] || { echo "Roslyn compiler not found under $data" >&2; exit 1; }

stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
mkdir -p "$repo/dist"

# 1) the game as one zip (Unity's "DoNotShip" / "DontShipItWithYourGame" debug folders are left out)
size_kb="$(python3 -I - "$build" "$stage/game.zip" <<'EOF'
import os, sys, zipfile
src, out = sys.argv[1], sys.argv[2]
total = 0
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as z:
    for root, dirs, files in os.walk(src):
        dirs[:] = sorted(d for d in dirs if "DoNotShip" not in d and "DontShipItWithYourGame" not in d)
        for f in sorted(files):
            p = os.path.join(root, f)
            z.write(p, os.path.relpath(p, src).replace(os.sep, "/"))
            total += os.path.getsize(p)
print(total // 1024)
EOF
)"

# 2) icon = the game's own icon (BuildWindows draws it into Assets/Generated/Build/AppIcon.png). The compiler only
# accepts classic BMP icon entries (PNG ones fail with CS7065; ImageMagick writes PNG here), so Pillow writes BMP.
icon_png="$repo/unity/SariDolmus/Assets/Generated/Build/AppIcon.png"
icon_arg=()
if [[ -f "$icon_png" ]]; then
    python3 -I -c 'import sys; from PIL import Image
Image.open(sys.argv[1]).convert("RGBA").save(sys.argv[2], format="ICO", bitmap_format="bmp",
    sizes=[(128, 128), (64, 64), (48, 48), (32, 32), (16, 16)])' "$icon_png" "$stage/setup.ico"
    icon_arg=("-win32icon:$stage/setup.ico")
fi

# 3) setup program with the version and size filled in, the game zip embedded as a resource
sed -e "s/__VERSION__/$version/" -e "s/__SIZEKB__/$size_kb/" "$repo/tools/installer/Setup.cs" > "$stage/Setup.cs"
target="$repo/dist/SariDolmus_Kurulum_$version.exe"
"$dotnet" "$csc" -nologo -noconfig -nostdlib+ -target:winexe -optimize+ -platform:anycpu "-out:$target" \
    "${icon_arg[@]}" "-resource:$stage/game.zip,game.zip" \
    "-r:$ref/mscorlib.dll" "-r:$ref/System.dll" "-r:$ref/System.Core.dll" "-r:$ref/Microsoft.CSharp.dll" \
    "-r:$ref/System.Windows.Forms.dll" "-r:$ref/System.Drawing.dll" \
    "-r:$ref/System.IO.Compression.dll" "-r:$ref/System.IO.Compression.FileSystem.dll" "$stage/Setup.cs"
echo "INSTALLER OK: $target ($(( $(stat -c %s "$target") / 1048576 )) MB, game $(( size_kb / 1024 )) MB unpacked)"
