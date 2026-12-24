#!/usr/bin/env bash
# Packs the game's sounds, maps and tracks into android/Assets, from the Three-D-Velocity-Binaries submodule.
# The app unpacks them the first time it starts (GameDataInstaller.cs), and again only if the stamp changes.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$here/.."
stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
for dir in s maps tracks docs; do cp -R "$root/TDV/Three-D-Velocity-Binaries/$dir" "$stage/"; done
cp "$root/TDV/JetSounds/"*.wav "$stage/s/"
mkdir -p "$here/Assets"
rm -f "$here/Assets/gamedata.zip"
(cd "$stage" && find . -type f | sort | zip -q -X -@ "$here/Assets/gamedata.zip")
# A checksum of every file's name and contents, and how many bytes they are unpacked.
sum="$(cd "$stage" && find . -type f -print0 | sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1)"
bytes="$(find "$stage" -type f -printf '%s\n' | awk '{n += $1} END {printf "%d", n}')"
echo "$sum $bytes" > "$here/Assets/gamedata.txt"
ls -l "$here/Assets"
