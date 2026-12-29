#!/usr/bin/env bash
# Android build (signed AAB) in a copy of the project, so the main project keeps its desktop platform and settings.
#   tools/build-android.sh [--sync] [--apk] [--dev] [--out <dir>]
# --sync : first copy the current code and assets into the project copy (Library, Generated, Scenes, Settings untouched)
# --apk  : an APK for tests instead of the App Bundle        --dev : development player
# Copy: SD_ANDROID_PROJECT (default ~/.cache/sari-dolmus-scratch/SariDolmus-android; created as a reflink copy if missing).
# Signing: ~/Belgeler/sari-dolmus-anahtar/keystore.properties (see Assets/Editor/BuildAndroid.cs).
set -euo pipefail
shopt -s nullglob
repo="$(cd "$(dirname "$0")/.." && pwd)"
src="$repo/unity/SariDolmus"
proj="${SD_ANDROID_PROJECT:-$HOME/.cache/sari-dolmus-scratch/SariDolmus-android}"
unity="${UNITY:-$HOME/Unity/Hub/Editor/6000.6.9f1/Editor/Unity}"
out="$repo/Build/Android"; sync=0
export SD_REPO="$repo"
while [ $# -gt 0 ]; do case "$1" in
  --sync) sync=1 ;; --apk) export SD_ANDROID_APK=1 ;; --dev) export SD_ANDROID_DEV=1 ;;
  --out) out="$2"; shift ;;
  *) echo "bilinmeyen seçenek: $1" >&2; exit 2 ;;
esac; shift; done

if [ ! -d "$proj" ]; then
  mkdir -p "$(dirname "$proj")"; cp -a --reflink=auto "$src" "$proj"
elif [ "$sync" = 1 ]; then
  for d in Scripts Editor Resources Plugins ThirdParty; do
    [ -d "$src/Assets/$d" ] || continue
    rsync -a --delete "$src/Assets/$d/" "$proj/Assets/$d/"
    [ ! -f "$src/Assets/$d.meta" ] || rsync -a "$src/Assets/$d.meta" "$proj/Assets/"
  done
  [ ! -f "$src/Assets/link.xml" ] || rsync -a "$src"/Assets/link.xml* "$proj/Assets/"
  rsync -a "$src/Packages/manifest.json" "$proj/Packages/"
fi

mkdir -p "$out"
log="$out/build-$(date +%Y%m%d-%H%M%S).log"
export SD_BUILD_OUT="$out"
echo "günlük: $log"
start=$SECONDS; rc=0
timeout -s KILL "${SD_TIMEOUT:-3600}" "$unity" -batchmode -force-vulkan -buildTarget Android -projectPath "$proj" \
  -executeMethod SariDolmus.EditorTools.BuildAndroid.Build -logFile "$log" || rc=$?
echo "süre: $((SECONDS - start)) s, çıkış $rc"
rm -rf "$out"/*_BackUpThisFolder_ButDontShipItWithYourGame   # ~500 MB of IL2CPP output; the symbols are in the bundle
grep -E "ANDROID BUILD|error CS|BuildFailedException|FAILURE|What went wrong" "$log" | sort -u | head -20 || true
exit $rc
