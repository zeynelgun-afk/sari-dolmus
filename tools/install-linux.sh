#!/usr/bin/env bash
# Installs the Linux build (BuildWindows.BuildLinux output) for the current user:
#   game files  -> ~/Oyunlar/SariDolmus   (override: SD_INSTALL_DIR)
#   launcher    -> ~/.local/share/applications/sari-dolmus.desktop
#   icon        -> ~/.local/share/icons/hicolor/256x256/apps/sari-dolmus.png
# Usage: tools/install-linux.sh [build_dir]   (default: <repo>/Build/SariDolmus-Linux)
# Uninstall: tools/install-linux.sh --remove
set -euo pipefail

repo="$(cd "$(dirname "$0")/.." && pwd)"
dest="${SD_INSTALL_DIR:-$HOME/Oyunlar/SariDolmus}"
apps="$HOME/.local/share/applications"
icons="$HOME/.local/share/icons/hicolor/256x256/apps"

if [[ "${1:-}" == "--remove" ]]; then
    rm -rf -- "$dest"
    rm -f -- "$apps/sari-dolmus.desktop" "$icons/sari-dolmus.png"
    update-desktop-database "$apps" 2>/dev/null || true
    echo "Sarı Dolmuş kaldırıldı."
    exit 0
fi

build="${1:-$repo/Build/SariDolmus-Linux}"
if [[ ! -x "$build/SariDolmus.x86_64" ]]; then
    echo "Derleme bulunamadı: $build/SariDolmus.x86_64" >&2
    exit 1
fi

mkdir -p "$dest" "$apps" "$icons"
# replace the old install but keep nothing stale from it (saves live in ~/.config/unity3d, not here)
rsync -a --delete --exclude "*_BackUpThisFolder_ButDontShipItWithYourGame" "$build/" "$dest/"
chmod +x "$dest/SariDolmus.x86_64"

icon_src="$repo/unity/SariDolmus/Assets/Generated/Build/AppIcon.png"
icon="applications-games"
if [[ -f "$icon_src" ]]; then
    cp "$icon_src" "$icons/sari-dolmus.png"
    icon="sari-dolmus"
fi

cat > "$apps/sari-dolmus.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=Sarı Dolmuş
Comment=Adana'da dolmuş sürme oyunu
Exec="$dest/SariDolmus.x86_64"
Path=$dest
Icon=$icon
Terminal=false
Categories=Game;Simulation;
StartupWMClass=SariDolmus.x86_64
EOF
update-desktop-database "$apps" 2>/dev/null || true
echo "Kuruldu: $dest (uygulama menüsünde: Sarı Dolmuş)"
