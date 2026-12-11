#!/bin/sh
# Adds Three-D Velocity to your applications menu, pointing at this folder. Run it again if you move the folder.
# To remove it: rm ~/.local/share/applications/three-d-velocity.desktop ~/.local/share/icons/hicolor/256x256/apps/three-d-velocity.png
set -e
here="$(cd "$(dirname "$0")" && pwd)"
data="${XDG_DATA_HOME:-$HOME/.local/share}"
mkdir -p "$data/applications" "$data/icons/hicolor/256x256/apps"
cp "$here/three-d-velocity.png" "$data/icons/hicolor/256x256/apps/three-d-velocity.png"
# Quote the path for the Exec line, in case the folder name has spaces.
sed "s|^Exec=tdv\$|Exec=\"$here/tdv\"|; s|^Icon=.*|Icon=three-d-velocity|" "$here/three-d-velocity.desktop" \
	> "$data/applications/three-d-velocity.desktop"
command -v update-desktop-database > /dev/null 2>&1 && update-desktop-database "$data/applications" || true
echo "Three-D Velocity is now in your applications menu."
