#!/usr/bin/env python3
"""Plays the Android version in a running emulator (or a phone) over adb, listening to what the game says.

The game logs its speech when the log tag TDVSPEECH is on. Each step makes a gesture and waits for the words it should
lead to. adb can only touch with one finger; gestures with more are covered by tests/TouchTests.
"""
import os
import re
import subprocess
import sys
import threading
import time

PACKAGE = "io.github.darkinversion.threedvelocity.test"
OUT = "emulator-out"
said = []


def adb(*args, check=True):
    r = subprocess.run(["adb", *args], capture_output=True, text=True, timeout=300)
    if check and r.returncode != 0:
        raise SystemExit(f"adb {' '.join(args)} failed: {r.stdout}{r.stderr}")
    return r.stdout


def listen():
    p = subprocess.Popen(["adb", "logcat", "-v", "raw", "-s", "TDVSPEECH:D"], stdout=subprocess.PIPE, text=True, errors="replace")
    for line in p.stdout:
        line = line.strip()
        if line and not line.startswith("-----"):
            print(f"[{time.time() - start:6.1f}] says: {line}", flush=True)
            said.append(line)


def finish(message=None):
    pid = adb("shell", "pidof", PACKAGE, check=False).strip()
    with open(f"{OUT}/logcat.txt", "w") as f:
        f.write(adb("logcat", "-d", check=False))
    with open(f"{OUT}/screen.png", "wb") as f:
        f.write(subprocess.run(["adb", "exec-out", "screencap", "-p"], capture_output=True).stdout)
    adb("root", check=False)
    time.sleep(3)
    data = f"/data/data/{PACKAGE}/files/data"
    adb("pull", data, OUT, check=False)
    errors = [n for n in os.listdir(f"{OUT}/data") if n.startswith("error")] if os.path.isdir(f"{OUT}/data") else []
    for n in errors:
        print(f"---- {n}\n" + open(f"{OUT}/data/{n}", errors="replace").read())
    if message is None and errors:
        message = "The game wrote an error log."
    if message:
        lines = open(f"{OUT}/logcat.txt", errors="replace").read().splitlines()
        ours = [x for x in lines if pid and f" {pid} " in x or re.search(r"DEBUG|AndroidRuntime|TDV|DOTNET|monodroid", x)]
        print("---- end of the game's part of the log\n" + "\n".join(ours[-150:]))
        trace = f"{OUT}/data/trace.log"
        if os.path.exists(trace):
            print("---- end of trace.log\n" + "\n".join(open(trace, errors="replace").read().splitlines()[-60:]))
        print(f"::error::{message}")
        sys.exit(1)


def expect(pattern, seconds, since):
    end = time.time() + seconds
    while time.time() < end:
        for line in said[since:]:
            if re.search(pattern, line, re.I):
                return line
        time.sleep(0.1)
    return None


def step(name, action, pattern, seconds=15):
    since = len(said)
    print(f"[{time.time() - start:6.1f}] {name}", flush=True)
    action()
    if pattern and expect(pattern, seconds, since) is None:
        finish(f"{name}: never heard /{pattern}/. Heard since: {said[since:]}")


def swipe(dx, dy, ms=150):
    x, y = width // 2, height // 2
    adb("shell", f"input swipe {x} {y} {x + dx} {y + dy} {ms}")


def double_tap():
    x, y = width // 2, height // 2
    adb("shell", f"input tap {x} {y}; input tap {x} {y}")


def tap(fx, fy):
    adb("shell", f"input tap {int(width * fx)} {int(height * fy)}")


def to_item(pattern, tries=16):
    """Swipes right until the menu says the item."""
    for _ in range(tries):
        since = len(said)
        swipe(500, 0)
        line = expect(".", 5, since)
        if line and re.search(pattern, line, re.I):
            return
    finish(f"No menu item like /{pattern}/")


def gravity(x, y, z):
    adb("emu", "sensor", "set", "acceleration", f"{x}:{y}:{z}")


start = time.time()
os.makedirs(OUT, exist_ok=True)
print(adb("install", "-r", sys.argv[1]))
adb("shell", "setprop", "log.tag.TDVSPEECH", "DEBUG")
adb("logcat", "-c")
threading.Thread(target=listen, daemon=True).start()
sizes = re.findall(r"(\d+)x(\d+)", adb("shell", "wm", "size"))[-1]
height, width = sorted(map(int, sizes))  # the game turns the screen sideways
gravity(4.9, 0, 8.5)  # sideways, tilted 30 degrees towards the player

step("start", lambda: adb("shell", "am", "start", "-W", "-n", adb("shell", "cmd", "package", "resolve-activity", "--brief", PACKAGE).strip().splitlines()[-1]),
     "setting up the game's sounds", 60)
step("unpacked, welcome", lambda: None, "welcome to the three-d velocity", 240)
time.sleep(1)
step("skip the welcome", double_tap, None)
time.sleep(1)
step("skip the music", double_tap, "tutorial that teaches you", 60)
time.sleep(1)
step("next choice", lambda: swipe(500, 0), "not now")
step("choose it", double_tap, "main menu", 30)
time.sleep(1)
step("cut the help short", lambda: tap(0.5, 0.5), None)
to_item("mode selection")
step("open it", double_tap, ".")
to_item("death ?match")
step("choose it", double_tap, None)
time.sleep(2)
for _ in range(12):  # through any further questions and scenes to the flight
    since = len(said)
    tap(0.9, 0.1)
    if expect(r"\bknots\b|miles per hour|throttle", 4, since):
        break
    double_tap()
    time.sleep(3)
else:
    finish("Never got a speed readout in flight.")
step("full throttle", lambda: swipe(0, -400, 6000), None)
time.sleep(12)
step("speed", lambda: tap(0.9, 0.1), "knots|throttle")
step("far edge up to take off", lambda: gravity(7.5, 0, 6.3), None)
time.sleep(15)
step("altitude", lambda: tap(0.1, 0.1), "feet|altitude")
gravity(4.9, 0, 8.5)
time.sleep(2)
step("bank right", lambda: gravity(4.2, -4.9, 7.3), r"\d", 25)
time.sleep(8)
step("heading", lambda: tap(0.1, 0.9), r"\d")
gravity(4.9, 0, 8.5)
step("sector", lambda: tap(0.9, 0.9), ".")
time.sleep(4)
step("next target", lambda: swipe(500, 0), None)
time.sleep(5)
step("target", lambda: tap(0.5, 0.5), ".")
step("leave the app", lambda: adb("shell", "input", "keyevent", "KEYCODE_HOME"), None)
time.sleep(4)
step("come back", lambda: adb("shell", "monkey", "-p", PACKAGE, "-c", "android.intent.category.LAUNCHER", "1"), None)
time.sleep(4)
step("altitude again", lambda: tap(0.1, 0.1), "feet|altitude")
step("back gesture asks about leaving", lambda: adb("shell", "input", "keyevent", "KEYCODE_BACK"), ".", 15)
time.sleep(3)
if not adb("shell", "pidof", PACKAGE, check=False).strip():
    finish("The game is no longer running.")
finish()
print("The game started, spoke, took swipes and taps, and flew.")
