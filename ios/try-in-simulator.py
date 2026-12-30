#!/usr/bin/env python3
"""Plays the iPhone trial in a booted simulator, listening to what the game says (see SimulatorTest.cs, and
android/try-in-emulator.py, which this follows).

Run: try-in-simulator.py TDV.app
"""
import glob
import json
import os
import re
import shutil
import subprocess
import sys
import threading
import time

PACKAGE = "io.github.darkinversion.threedvelocity.trial"
OUT = "simulator-out"
said, started, finished, moves, errors = [], [], [], [], []
start = time.time()


def simctl(*args, check=True, **more):
    r = subprocess.run(["xcrun", "simctl", *args], capture_output=True, text=True, timeout=600, **more)
    if check and r.returncode != 0:
        raise SystemExit(f"simctl {' '.join(args)} failed: {r.stdout}{r.stderr}")
    return r.stdout.strip()


def note(text):
    print(f"[{time.time() - start:6.1f}] {text}", flush=True)


def listen(path):
    while not os.path.exists(path):
        time.sleep(0.1)
    with open(path, errors="replace") as f:
        rest = ""
        while True:
            rest += f.read()
            *lines, rest = rest.split("\n")
            for line in lines:
                _, tag, text = (line.split(" ", 2) + ["", ""])[:3]
                if tag == "TDVSPEECH":
                    note("says: " + text)
                    said.append(text)
                elif tag == "TDVVOICE":
                    how, text = text.split(" ", 1)
                    if how != "stopped":
                        (started if how == "started" else finished).append(text)
                elif tag == "TDVTOUCH":
                    note("touch: " + text)
                    if text.startswith("phone "):
                        moves.append(text[6:])
                else:
                    note(f"{tag}: {text}")
                    if "unhandled" in text:
                        errors.append(text)
            time.sleep(0.05)


def crash(path):
    """The useful part of a crash report."""
    with open(path, errors="replace") as f:
        f.readline()
        r = json.load(f)
    lines = [f"{k}: {json.dumps(r.get(k))}" for k in ("procLaunch", "captureTime", "exception", "termination", "asi", "vmRegionInfo")]
    for frame in r["threads"][r.get("faultingThread", 0)]["frames"][:45]:
        image = r["usedImages"][frame["imageIndex"]].get("name", "?")
        lines.append(f"  {image} {frame.get('symbol', hex(frame['imageOffset']))}")
    return "\n".join(lines)


def finish(message=None):
    simctl("io", "booted", "screenshot", f"{OUT}/screen.png", check=False)
    os.makedirs(f"{OUT}/data", exist_ok=True)
    if os.path.isdir(data):
        shutil.copytree(data, f"{OUT}/data", dirs_exist_ok=True)
    for n in os.listdir(f"{OUT}/data"):
        if n.startswith("error"):
            print(f"---- {n}\n" + open(f"{OUT}/data/{n}", errors="replace").read())
            message = message or "The game wrote an error log."
    if not message and errors:
        message = "Unhandled error."
    print(f"The phone's voice started {len(started)} lines and finished {len(finished)} of them; the rest were cut short by the next.")
    if message:
        trace = f"{OUT}/data/trace.log"
        if os.path.exists(trace):
            print("---- end of trace.log\n" + "\n".join(open(trace, errors="replace").read().splitlines()[-60:]))
        print("---- app log\n" + open(f"{OUT}/app.txt", errors="replace").read()[-6000:])
        print("---- system log\n" + simctl("spawn", "booted", "log", "show", "--last", "12m", "--style", "compact", "--predicate",
              'process == "tdv"', check=False)[-9000:])
        for path in glob.glob(os.path.expanduser("~/Library/Logs/DiagnosticReports/tdv*")):
            shutil.copy(path, OUT)
            print(f"---- {path}\n" + crash(path), flush=True)
        print(f"::error::{message}")
        sys.exit(1)


def send(*lines):
    with open(f"{data}/test-input.txt", "a") as f:
        f.write("".join(line + "\n" for line in lines))


def fingers(count, dx=0.0, dy=0.0, taps=1, hold=0.0, at=None):
    """Fingers that go down together and move by parts of the screen's width and height."""
    lines = []
    points = [at] if at else [(0.4 + 0.1 * i - dx / 2, 0.5 - dy / 2) for i in range(count)]
    for _ in range(taps):
        lines += [f"down {i} {x} {y}" for i, (x, y) in enumerate(points)]
        lines.append("sleep 20")
        if dx or dy:
            for n in range(1, 7):
                lines += [f"move {i} {x + dx * n / 6} {y + dy * n / 6}" for i, (x, y) in enumerate(points)] + ["sleep 12"]
        if hold:
            lines.append(f"sleep {int(hold * 1000)}")
        lines += [f"up {i} {x + dx} {y + dy}" for i, (x, y) in enumerate(points)] + ["sleep 60"]
    send(*lines)
    time.sleep(hold + 0.25 * taps)


def swipe(dx, dy, hold=0.0):
    fingers(1, dx, dy, hold=hold)


def double_tap():
    fingers(1, taps=2)


def tap(x, y):
    fingers(1, at=(x, y))


def gravity(x, y, z):
    send(f"gravity {x} {y} {z}")


def expect(pattern, seconds, since):
    end = time.time() + seconds
    while time.time() < end:
        for line in said[since:]:
            if re.search(pattern, line, re.I):
                return line
        if app.poll() is not None:
            return None
        time.sleep(0.1)
    return None


def step(name, action, pattern, seconds=15):
    since = len(said)
    note(name)
    action()
    if pattern:
        line = expect(pattern, seconds, since)
        if line is None:
            finish(f"{name}: never heard /{pattern}/. Heard since: {said[since:]}")
        return line


def to_item(pattern, tries=16):
    for _ in range(tries):
        line = step("next", lambda: swipe(0.25, 0), ".")
        if re.search(pattern, line, re.I):
            return
    finish(f"No menu item like /{pattern}/")


def readout(name, x, y, pattern):
    line = step(name, lambda: tap(x, y), pattern)
    swipe(0, 0, hold=1)  # the flight stops while a readout is spoken, until something is pressed
    return line


os.makedirs(OUT, exist_ok=True)
simctl("install", "booted", sys.argv[1])
data = simctl("get_app_container", "booted", PACKAGE, "data") + "/Library/Application Support/data"
app = subprocess.Popen(["xcrun", "simctl", "launch", "--console", "booted", PACKAGE], stdout=open(f"{OUT}/app.txt", "w"), stderr=subprocess.STDOUT,
                       env=dict(os.environ, SIMCTL_CHILD_TDV_SIMULATOR_TEST="1"))
threading.Thread(target=listen, args=(f"{data}/test-log.txt",), daemon=True).start()

step("start", lambda: None, "welcome to the three-d velocity", 240)
time.sleep(12)  # let the voice be heard in the recording
gravity(4.9, 0, 8.5)  # sideways, tilted 30 degrees towards the player
step("skip the welcome and the music", double_tap, "tutorial that teaches you", 90)
time.sleep(1)
step("next choice", lambda: swipe(0.25, 0), "not now")
step("choose it", double_tap, "main menu", 30)
time.sleep(4)
to_item("mode selection")
step("open it", double_tap, ".")
to_item("practice range")
step("choose it", double_tap, "main menu")
time.sleep(1)
step("two-finger swipe up to the first item", lambda: fingers(2, dy=-0.4), "start a new game")
step("start", double_tap, None)
time.sleep(4)
for _ in range(25):
    since = len(said)
    tap(0.9, 0.1)
    if expect(r"airspeed|\bknots;|throttle .* percent", 4, since):
        break
    double_tap()
    time.sleep(3)
else:
    finish("Never got a speed readout in flight.")
step("full throttle", lambda: swipe(0, -0.4, hold=6), None)
time.sleep(12)
readout("speed", 0.9, 0.1, "knots")
step("far edge up to take off", lambda: gravity(7.5, 0, 6.3), "nose up", 20)
time.sleep(12)
height = readout("altitude", 0.1, 0.1, "feet|altitude")
step("far edge back to level", lambda: gravity(4.9, 0, 8.5), "nose level", 25)
time.sleep(2)
before = readout("heading before", 0.1, 0.9, ".")
gravity(4.2, 4.9, 7.3)  # the right side down
time.sleep(5)
gravity(4.9, 0, 8.5)
time.sleep(4)
after = readout("heading after banking right", 0.1, 0.9, ".")
if before == after:
    finish("Tilting right didn't turn the jet.")
step("sector", lambda: tap(0.9, 0.9), "sector")
swipe(0, 0, hold=1)
note("fire")
fingers(2, hold=3)
time.sleep(3)
gravity(0.3, 9.8, 0.4)  # over to the right: a barrel roll
time.sleep(4)
gravity(4.9, 0, 8.5)
time.sleep(3)
if "rollRight" not in moves:
    finish("Turning the phone over didn't start a roll.")
step("commands", lambda: fingers(3), "commands")
step("close them", lambda: send("back"), "commands closed")
step("back asks about leaving", lambda: send("back"), ".")
time.sleep(4)
if app.poll() is not None:
    finish("The game is no longer running.")
if not finished:
    finish("The phone's voice never finished a line.")
finish()
print("The game started, spoke, took gestures and flew.")
