#!/usr/bin/env bash
# Builds the Linux game downloads from a checkout with the Three-D-Velocity-Binaries submodule.
#
#   linux/package.sh linux-x64 out          -> out/ThreeDVelocity-linux-x64.tar.gz (+ .AppImage if APPIMAGETOOL is set)
#   linux/package.sh linux-arm64 out        -> out/ThreeDVelocity-linux-arm64.tar.gz
#
# APPIMAGETOOL: path to appimagetool (https://github.com/AppImage/appimagetool). Only used for linux-x64.
set -euo pipefail

rid="${1:?runtime, for example linux-x64}"
out="$(mkdir -p "${2:-out}" && cd "${2:-out}" && pwd)"
root="$(cd "$(dirname "$0")/.." && pwd)"
name="ThreeDVelocity-$rid"
bin="$root/TDV/Three-D-Velocity-Binaries"
stage="$out/$name"

rm -rf "$stage"
dotnet publish "$root/TDV/Three-D Velocity.csproj" -c Release -f net10.0 -r "$rid" -o "$stage"
rm -f "$stage"/*.pdb
# The game's sounds, maps, tracks and manual; the game switches to its own folder when it starts.
for dir in s maps tracks docs; do cp -R "$bin/$dir" "$stage/"; done
# Each jet's own engine sound.
cp "$root/TDV/JetSounds/"*.wav "$stage/s/"
cp "$root/linux/How to play on Linux.txt" "$root/linux/three-d-velocity.desktop" "$root/linux/three-d-velocity.png" \
	"$root/linux/install-desktop-entry.sh" "$root/linux/check-requirements.sh" "$root/LICENSE" "$root/README.md" "$root/changelog.md" "$stage/"
chmod +x "$stage/tdv" "$stage/install-desktop-entry.sh" "$stage/check-requirements.sh"

tar -C "$out" -czf "$out/$name.tar.gz" "$name"
echo "Wrote $out/$name.tar.gz"

if [ "$rid" = "linux-x64" ] && [ -n "${APPIMAGETOOL:-}" ]; then
	appdir="$out/AppDir"
	rm -rf "$appdir"
	mkdir -p "$appdir/usr/lib" "$appdir/usr/share/applications" "$appdir/usr/share/icons/hicolor/256x256/apps"
	cp -R "$stage" "$appdir/usr/lib/three-d-velocity"
	cp "$root/linux/AppRun" "$appdir/AppRun"
	chmod +x "$appdir/AppRun"
	cp "$root/linux/three-d-velocity.desktop" "$appdir/"
	cp "$root/linux/three-d-velocity.desktop" "$appdir/usr/share/applications/"
	cp "$root/linux/three-d-velocity.png" "$appdir/"
	cp "$root/linux/three-d-velocity.png" "$appdir/usr/share/icons/hicolor/256x256/apps/"
	# Extract-and-run, so this also works where FUSE isn't available (containers, CI).
	ARCH=x86_64 APPIMAGE_EXTRACT_AND_RUN=1 "$APPIMAGETOOL" --no-appstream "$appdir" "$out/$name.AppImage"
	rm -rf "$appdir"
	echo "Wrote $out/$name.AppImage"
fi
