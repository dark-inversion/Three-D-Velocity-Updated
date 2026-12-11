#!/bin/bash
# Opens the Mac app the way Finder does (LaunchServices, through `open`) and checks it is still
# running 20 seconds later without having written an error log. Prints the macOS crash report and
# the game's error log if it is not. Usage: mac-launch-check.sh "path/to/Three-D Velocity.app"
set -u
app="$1"
data="$HOME/Library/Application Support/Three-D Velocity/data"
rm -rf "$HOME/Library/Application Support/Three-D Velocity"

# A download that lost its permissions can't run at all ("permission denied" in Terminal).
for f in "$app/Contents/MacOS/tdv" "$app"/Contents/MacOS/*.dylib; do
  if [ ! -x "$f" ]; then
    echo "::error::$f is not executable. The zip lost its file permissions."
    exit 1
  fi
done

if ! open -n "$app"; then
  echo "::error::macOS refused to open the app (see the message above)."
  exit 1
fi
sleep 20

status=0
if pgrep -f "Three-D Velocity.app/Contents/MacOS/tdv" > /dev/null; then
  echo "The game is running after 20 seconds."
else
  echo "::error::The game was not running 20 seconds after it was opened."
  status=1
  for f in "$HOME"/Library/Logs/DiagnosticReports/tdv*; do
    [ -f "$f" ] && { echo "---- $f ----"; head -80 "$f"; }
  done
fi
for f in "$data"/error*.log; do
  if [ -f "$f" ]; then
    echo "---- $f ----"
    cat "$f"
    echo "::error::The game wrote an error log."
    status=1
  fi
done
pkill -f "Three-D Velocity.app/Contents/MacOS/tdv" || true
rm -rf "$HOME/Library/Application Support/Three-D Velocity"
exit $status
