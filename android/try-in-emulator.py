#!/usr/bin/env python3
"""Plays the Android version in a running emulator (or a phone) over adb, listening to what the game says.

The game logs its speech when the log tag TDVSPEECH is on. Each step makes a gesture and waits for the words it should
lead to. Touches go straight to the emulator's touch screen (which needs root), since adb's own can't use two fingers and
are too slow for a double tap.

Run: try-in-emulator.py APK [flight] [strike] [missions] [story] [editors] [online] [update]     flight must come first after a fresh install.
"""
import hashlib
import importlib.util
import json
import os
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import threading
import time
from pathlib import Path

PACKAGE = "io.github.darkinversion.threedvelocity.test"
OUT = "emulator-out"
said = []
moves = []  # rolls and the like that the game made of the phone's movements


def adb(*args, check=True):
    r = subprocess.run(["adb", *args], capture_output=True, text=True, timeout=300)
    if check and r.returncode != 0:
        raise SystemExit(f"adb {' '.join(args)} failed: {r.stdout}{r.stderr}")
    return r.stdout


def listen():
    p = subprocess.Popen(["adb", "logcat", "-v", "raw", "-s", "TDVSPEECH:D", "TDVTOUCH:D"], stdout=subprocess.PIPE, text=True, errors="replace")
    for line in p.stdout:
        line = line.strip()
        if re.fullmatch(r"\d \w+ \w+ -?\d+,-?\d+", line):  # what the game made of a touch
            print(f"[{time.time() - start:6.1f}] touch: {line}", flush=True)
        elif re.fullmatch(r"phone \w+", line):
            print(f"[{time.time() - start:6.1f}] {line}", flush=True)
            moves.append(line.split()[1])
        elif line and not line.startswith("-----"):
            print(f"[{time.time() - start:6.1f}] says: {line}", flush=True)
            said.append(line)


def finish(message=None):
    pid = adb("shell", "pidof", PACKAGE, check=False).strip()
    with open(f"{OUT}/logcat.txt", "w") as f:
        f.write(adb("logcat", "-d", check=False))
    with open(f"{OUT}/screen.png", "wb") as f:
        f.write(subprocess.run(["adb", "exec-out", "screencap", "-p"], capture_output=True).stdout)
    windows = adb("shell", "dumpsys window | grep -E 'mCurrentFocus|mFocusedApp|Window #|mRotation='", check=False)
    data = f"/data/data/{PACKAGE}/files/data"
    adb("pull", data, OUT, check=False)
    errors = [n for n in os.listdir(f"{OUT}/data") if n.startswith("error")] if os.path.isdir(f"{OUT}/data") else []
    for n in errors:
        print(f"---- {n}\n" + open(f"{OUT}/data/{n}", errors="replace").read())
    if message is None and errors:
        message = "The game wrote an error log."
    if message:
        print("---- windows\n" + windows)
        lines = open(f"{OUT}/logcat.txt", errors="replace").read().splitlines()
        ours = [x for x in lines if pid and f" {pid} " in x or re.search(r"DEBUG|AndroidRuntime|TDV|Immersive|DOTNET|monodroid", x)]
        print("---- end of the game's part of the log\n" + "\n".join(ours[-150:]))
        trace = f"{OUT}/data/trace.log"
        if os.path.exists(trace):
            lines = open(trace, errors="replace").read().splitlines()
            print("---- end of trace.log, without the busy lines\n" + "\n".join([x for x in lines
                if not re.search(r"check for |interact in |online data for |ready to terminate|first move check|In pause state", x)][-150:]))
            print("---- its last lines\n" + "\n".join(lines[-40:]))
        print(f"::error::{message}")
        sys.exit(1)


NUMBER_WORD = ("(?:(?:thir|four|fif|six|seven|eigh|nine)teen|(?:twen|thir|for|fif|six|seven|eigh|nine)ty|zero|one|two|three|four|five|six"
               "|seven|eight|nine|ten|eleven|twelve|hundred|thousand)")


def heard(pattern, line):
    """Whether the line has the pattern as it was said, with numbers in words, or with them in digits."""
    digits = re.sub(rf"\b{NUMBER_WORD}(?: {NUMBER_WORD})*\b", lambda m: str(number(m.group())), line, flags=re.I)
    return re.search(pattern, line, re.I) or re.search(pattern, digits, re.I)


def expect(pattern, seconds, since):
    end = time.time() + seconds
    while time.time() < end:
        for line in said[since:]:
            if heard(pattern, line):
                return line
        time.sleep(0.1)
    return None


def step(name, action, pattern, seconds=15):
    since = len(said)
    print(f"[{time.time() - start:6.1f}] {name}", flush=True)
    action()
    if pattern and expect(pattern, seconds, since) is None:
        finish(f"{name}: never heard /{pattern}/. Heard since: {said[since:]}")


def find_touch_screen():
    """The touch screen's device file and its largest X, Y and pressure (0 if it has none)."""
    for part in adb("shell", "getevent -p").split("add device")[1:]:
        ranges = dict((code, int(top)) for code, top in re.findall(r"\b(00\w\w)\s+: value \S+ min \S+ max (\d+)", part))
        if "0035" in ranges and "0036" in ranges:
            name = re.search(r"/dev/input/event\d+", part).group()
            if "multi_touch_1\"" in part or "multi_touch" not in part:
                print("Touch screen:", name, ranges)
                return name, ranges["0035"], ranges["0036"], ranges.get("003a", 0)
    raise SystemExit("No touch screen found.")


def touch(*strokes, taps=1, hold=0.0, steps=6):
    """Fingers that go down together: each stroke is (x1, y1, x2, y2) as parts of the screen held sideways."""
    frames, lines = [b""], []

    def send(kind, code, value):  # struct input_event of 64-bit Linux; the time is filled in by the device
        frames[-1] += struct.pack("<qqHHi", 0, 0, kind, code, value)

    def place(x, y):  # sideways to the screen's own upright directions
        send(3, 53, int((1 - y) * max_x))
        send(3, 54, int(x * max_y))

    def show():  # a file for every moment: a process for every event would be far too slow
        send(0, 0, 0)
        lines.append(f"cat /data/local/tmp/touch/{len(frames) - 1} > {device}")
        frames.append(b"")

    for _ in range(taps):
        for i, (x, y, _x, _y) in enumerate(strokes):
            send(3, 47, i)
            send(3, 57, i + 1)
            place(x, y)
            if max_pressure:
                send(3, 58, max_pressure // 2)  # without pressure Android takes it for a finger above the screen
        send(1, 330, 1)
        show()
        if any(s[:2] != s[2:] for s in strokes):
            for n in range(1, steps + 1):
                for i, (x, y, x2, y2) in enumerate(strokes):
                    send(3, 47, i)
                    place(x + (x2 - x) * n / steps, y + (y2 - y) * n / steps)
                show()
        if hold:
            lines.append(f"sleep {hold}")
        for i in range(len(strokes)):
            send(3, 47, i)
            send(3, 57, -1)
        send(1, 330, 0)
        show()
    with tempfile.TemporaryDirectory() as folder:
        for i, frame in enumerate(frames):
            with open(f"{folder}/{i}", "wb") as f:
                f.write(frame)
        adb("shell", "mkdir -p /data/local/tmp/touch")
        adb("push", f"{folder}/.", "/data/local/tmp/touch/")
    adb("shell", "\n".join(lines))


def fingers(count, dx=0.0, dy=0.0, **more):
    touch(*[(0.4 + 0.1 * i, 0.5 - dy / 2, 0.4 + 0.1 * i + dx, 0.5 + dy / 2) for i in range(count)], **more)


def swipe(dx, dy, hold=0.0):
    fingers(1, dx, dy, hold=hold)


def double_tap():
    fingers(1, taps=2)


def tap(fx, fy):
    touch((fx, fy, fx, fy))


def readout(name, fx, fy):
    since = len(said)
    print(f"[{time.time() - start:6.1f}] {name}", flush=True)
    tap(fx, fy)
    line = expect(r"^(?!nose ).*(degrees|heading|course|zero|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|teen|twenty|thirty|forty|fifty)", 10, since)  # not the nose angle announcements
    if line is None:
        finish(f"{name}: no readout. Heard since: {said[since:]}")
    return line


def knots():
    since = len(said)
    print(f"[{time.time() - start:6.1f}] speed", flush=True)
    tap(0.9, 0.1)
    line = expect("knots", 10, since) or finish("No speed readout.")
    return number(re.search(r"airspeed: (.*?)(?: point .*)? knots", line, re.I).group(1))


def number(text):
    words = text.lower().split()
    ones = "zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen".split()
    tens = "twenty thirty forty fifty sixty seventy eighty ninety".split()
    total = part = 0
    for w in words:
        if w in ones:
            part += ones.index(w)
        elif w in tens:
            part += 20 + 10 * tens.index(w)
        elif w == "hundred":
            part *= 100
        elif w == "thousand":
            total, part = total + part * 1000, 0
    return total + part


def ammunition():
    """The readout, from the menu of commands."""
    step("commands", lambda: fingers(3), "weapons and targets")
    step("", lambda: swipe(0.25, 0), "flying")
    step("", lambda: swipe(0.25, 0), "readouts")
    step("open", double_tap, "fuel")
    step("", lambda: swipe(0.25, 0), "ammunition")
    since = len(said)
    double_tap()  # the height and nose angle are called out now and then
    return expect(r"^(?!.*feet|nose ).", 10, since) or finish("No ammunition readout.")


def to_item(pattern, tries=16):
    """Swipes right until the menu says the item."""
    for _ in range(tries):
        since = len(said)
        swipe(0.25, 0)
        line = expect(".", 5, since)
        if line and heard(pattern, line):
            return
    finish(f"No menu item like /{pattern}/")


def move(name, position, seconds):
    """Moves the phone from level and back again, and tells how far the jet's heading changed (-179 to 180)."""
    before = number(readout("heading before", 0.1, 0.9))
    swipe(0, 0, hold=1)  # the flight stops while a readout is spoken, until something is pressed
    since = len(moves)
    print(f"[{time.time() - start:6.1f}] {name or 'ordinary bank'}", flush=True)
    gravity(*position)
    time.sleep(seconds)
    gravity(4.9, 0, 8.5)
    time.sleep(3)
    if moves[since:] != ([name] if name else []):
        finish(f"Expected the phone's movement to be {name}, got {moves[since:]}")
    turned = (number(readout("heading after", 0.1, 0.9)) - before + 179) % 360 - 179
    swipe(0, 0, hold=1)
    print("Turned", turned, "degrees")
    return turned


def gravity(x, y, z):
    adb("emu", "sensor", "set", "acceleration", f"{x}:{y}:{z}")


def shake():
    for i in range(10):
        gravity(4.9, 25 if i % 2 else -25, 8.5)
        time.sleep(0.05)
    gravity(4.9, 0, 8.5)


def launch(*extras):
    activity = adb("shell", "cmd", "package", "resolve-activity", "--brief", PACKAGE).strip().splitlines()[-1]
    adb("shell", "am", "start", "-W", "-n", activity, *extras)


def to_main_menu(*extras):
    """Starts the game afresh, after its first start."""
    adb("shell", "am", "force-stop", PACKAGE)
    time.sleep(2)
    since = len(said)
    launch(*extras)
    for _ in range(20):
        if expect("main menu", 4, since):
            time.sleep(1)
            return
        double_tap()  # skips the intro
    finish("Never reached the main menu.")


def choose_mode(pattern):
    to_item("mode selection")
    step("open it", double_tap, ".")
    to_item(pattern)


def into_flight():
    """Starts the chosen game from the main menu, and gets through questions and scenes until the jet can be flown."""
    step("two-finger swipe up to the first item", lambda: fingers(2, dy=-0.4), "start a new game")
    step("start", double_tap, None)
    until_flying()


def until_flying():
    time.sleep(4)
    for _ in range(25):
        since = len(said)
        tap(0.9, 0.1)
        if expect(r"airspeed|\bknots;|throttle .* percent", 4, since):
            return
        double_tap()
        time.sleep(3)
    finish("Never got a speed readout in flight.")


def take_off():
    step("full throttle", lambda: swipe(0, -0.4, hold=6), None)
    time.sleep(12)
    gravity(7.5, 0, 6.3)
    time.sleep(12)
    gravity(4.9, 0, 8.5)
    time.sleep(2)
    since = len(said)
    tap(0.1, 0.1)
    line = expect("feet", 10, since) or finish("No altitude readout.")
    if number(re.split(r" point| feet", line.lower())[0].split(":")[-1]) == 0:
        finish("Didn't take off: " + line)


def command(group, name, pattern, seconds=15):
    """Chooses from the three-finger menu and waits for what it leads to."""
    step("commands", lambda: fingers(3), "commands")
    to_item(group)
    since = len(said)
    double_tap()
    line = expect(name, 3, since)
    if not line:
        to_item(name, 25)
    step(name, double_tap, pattern, seconds)


class Device:
    """A made-up keyboard or gamepad, plugged in with Android's own uinput tool until closed."""

    def __init__(self, name, vendor, product, keys, axes=()):
        self.p = subprocess.Popen(["adb", "shell", "uinput", "-"], stdin=subprocess.PIPE, text=True)
        setup = [{"type": 100, "data": [1, 3] if axes else [1]}, {"type": 101, "data": list(keys)}]
        if axes:
            setup.append({"type": 103, "data": [a[0] for a in axes]})
        self.send({"command": "register", "name": name, "vid": vendor, "pid": product, "bus": "usb", "configuration": setup,
                   "abs_info": [{"code": c, "info": {"value": 0, "minimum": low, "maximum": high, "fuzz": 0, "flat": 0, "resolution": 0}}
                                for c, low, high in axes]})
        time.sleep(3)

    def send(self, message):
        self.p.stdin.write(json.dumps(dict(id=1, **message)) + "\n")
        self.p.stdin.flush()

    def set(self, kind, code, value):  # 1 is a key or button, 3 an axis
        self.send({"command": "inject", "events": [kind, code, value, 0, 0, 0]})

    def press(self, code, seconds=0.3):
        self.set(1, code, 1)
        time.sleep(seconds)
        self.set(1, code, 0)

    def close(self):
        self.p.stdin.close()
        self.p.terminate()
        adb("shell", "pkill -f uinput", check=False)


def heading_change(action):
    before = number(readout("heading before", 0.1, 0.9))
    swipe(0, 0, hold=1)
    action()
    time.sleep(2)
    turned = (number(readout("heading after", 0.1, 0.9)) - before + 179) % 360 - 179
    swipe(0, 0, hold=1)
    print("Turned", turned, "degrees")
    return turned


def pad_and_keyboard():
    since = len(said)
    pad = Device("Xbox Wireless Controller", 0x045e, 0x02ea, [304, 305, 307, 308, 310, 311, 314, 315, 316, 317, 318],
                 [(0, -32768, 32767), (1, -32768, 32767), (2, 0, 1023), (3, -32768, 32767), (4, -32768, 32767), (5, 0, 1023), (16, -1, 1), (17, -1, 1)])
    if not expect("gamepad connected", 10, since):
        finish("The gamepad wasn't noticed.")
    step("a gamepad button takes over", lambda: pad.press(305), "flying with the gamepad")

    def bank(value):
        pad.set(3, 0, value)
        time.sleep(4)
        pad.set(3, 0, 0)
    time.sleep(3)
    if heading_change(lambda: bank(-20000)) >= 0:
        finish("The gamepad's stick to the left didn't turn left.")
    step("unplug it", pad.close, "gamepad disconnected")
    keyboard = Device("Keyboard", 0x046d, 0xc31c, list(range(1, 89)) + [102, 103, 104, 105, 106, 107, 108, 109])
    step("an arrow key takes over", lambda: keyboard.press(106, 1), "flying with the keyboard")
    time.sleep(3)
    if heading_change(lambda: keyboard.press(106, 4)) <= 0:
        finish("The right arrow didn't turn right.")
    step("setting level goes back to tilt", lambda: fingers(3, dy=-0.4), "(?<!nose )level")
    keyboard.close()
    time.sleep(1)


def leave_app():
    step("leave the app", lambda: adb("shell", "input", "keyevent", "KEYCODE_HOME"), None)


def come_back():
    adb("shell", "monkey", "-p", PACKAGE, "-c", "android.intent.category.LAUNCHER", "1")


def go_on():
    """Goes on with a flight that waits for the player after an interruption."""
    time.sleep(1)
    step("double tap goes on", double_tap, None)
    time.sleep(2)
    step("altitude, flying again", lambda: tap(0.1, 0.1), "feet|altitude")
    swipe(0, 0, hold=1)


def headphones_off():
    adb("shell", "am", "broadcast", "-a", "android.media.AUDIO_BECOMING_NOISY", "-p", PACKAGE)


def processor_time():
    """How long the game has kept the processor busy, in hundredths of a second."""
    stat = adb("shell", f"cat /proc/$(pidof {PACKAGE})/stat").rsplit(")", 1)[1].split()
    return int(stat[11]) + int(stat[12])


def strike():
    """A strike mission: its menu, a flight and the objective."""
    to_main_menu()
    to_item("^settings|^options")
    step("settings", double_tap, "touch and tilt")
    step("open", double_tap, "bank sensitivity: normal")
    to_item("level zone: normal")
    step("change it", double_tap, "level zone: wide")
    if "level=2" not in adb("shell", f"cat /data/data/{PACKAGE}/files/data/touch.cfg"):
        finish("The level zone wasn't saved.")
    step("back", lambda: adb("shell", "input", "keyevent", "KEYCODE_BACK"), "touch and tilt")
    step("back", lambda: adb("shell", "input", "keyevent", "KEYCODE_BACK"), "main menu|settings|options")
    time.sleep(1)
    choose_mode("strike missions")
    step("open the list", double_tap, "choose a mission")
    step("the first one", double_tap, "main menu")
    time.sleep(1)
    into_flight()
    take_off()
    command("readouts", "mission objective", ".")
    command("weapons and targets", "dispatch menu", "no allies")
    swipe(0, 0, hold=1)
    step("lock on", lambda: swipe(0.25, 0), ".")


def fly_mission(name, enemies, *briefing):
    """Starts a strike mission from its list, and checks what the briefing and the objective say."""
    to_main_menu()
    choose_mode("strike missions")
    step("open the list", double_tap, "choose a mission")
    choose(name, "main menu")
    time.sleep(1)
    since = len(said)
    into_flight()
    told = next((x for x in said[since:] if "Strike mission:" in x), None) or finish("No briefing.")
    for part in (f"destroy (all {enemies} enemies|the {enemies} must kill target)",) + briefing:
        if not heard(part, told):
            finish(f"The briefing doesn't say /{part}/: {told}")
    if re.search(r"\bpress\b", told, re.I):
        finish("The briefing tells a phone player to press a key: " + told)
    swipe(0, 0, hold=1)
    time.sleep(1)
    command("readouts", "mission objective", " left| on the way")
    swipe(0, 0, hold=1)
    time.sleep(1)


def squad(menu, pattern):
    """Opens the squad or dispatch menu, and leaves its introduction time to end."""
    command("weapons and targets", menu, pattern)
    time.sleep(5)


def clock():
    """The mission's clock in seconds, from its objective: the time flown, or left."""
    since = len(said)
    command("readouts", "mission objective", "(left|flown)\\.")
    line = next(x for x in said[since:] if re.search("(left|flown)\\.", x))
    swipe(0, 0, hold=1)
    found = re.search(r"(?:([a-z ]+) minutes?)?(?: ?([a-z ]+) seconds?)? (?:left|flown)\.(?: |$)(?!.*(?:minute|second))", line.lower().split(". ", 1)[-1])
    if not found or not (found.group(1) or found.group(2)):
        finish("No clock in the objective: " + line)
    return 60 * number(found.group(1) or "") + number(found.group(2) or "")


def fight(seconds):
    """Lets the battle go on, and tells how busy it keeps the processor. The mission's clock must have moved."""
    first = clock()
    since = len(said)
    for _ in range(seconds // 10):
        before, began = processor_time(), time.time()
        time.sleep(10)
        print(f"Processor: {(processor_time() - before) / (time.time() - began):.0f} percent of one core", flush=True)
        if any(re.search("main menu|mission failed|shot down", x, re.I) for x in said[since:]):
            print("The battle ended early", flush=True)
            return
    passed = abs(clock() - first)
    print(f"The mission's clock moved {passed} seconds", flush=True)
    if passed < seconds * 0.7:
        finish(f"The flight stood still: {passed} of {seconds} seconds passed in the mission.")


def missions():
    """The missions for a full squad, orders to the squad, trucks, an enemy carrier, and realistic choppers with ranks and groups."""
    fly_mission("^scramble", 15, "8 allied fighters", "8 on the runway wait", "squad menu, under weapons and targets")
    squad("squad menu", "squad menu. 8 allies")
    step("take off", double_tap, "all 8 .*taking off|taking off")
    take_off()
    squad("dispatch menu", "dispatch menu. double tap to command one")
    step("select the first", lambda: fingers(2), "^selected. (1|one) selected")
    step("the next one", lambda: swipe(0.25, 0), ".")
    step("select it too", lambda: fingers(2), "^selected. (2|two) selected")
    step("command them", double_tap, "orders for 2 allies")
    choose("^form up", "form up on whom")
    step("on the player", double_tap, "2 .*forming up on you")
    fight(60)

    fly_mission("^storm the fortress", 41, "3 allied choppers", "5 allied fighters")
    squad("squad menu", "squad menu. 8 allies")
    choose("^ground sweep", "sweeping for ground targets. there are 21")
    fight(30)

    fly_mission("^battle for the strait", 25, "8 allied fighters", "3 allied battleships")
    squad("squad menu", "squad menu. 8 allies")
    choose("^kill order", "attack which target")
    step("the first one", double_tap, "attacking .*battleship")
    squad("squad menu", "squad menu. 8 allies")
    choose("^repair and rearm", "going to the carrier")

    fly_mission("^clear the skies", 44, "8 allied fighters")
    squad("squad menu", "squad menu. 8 allies")
    choose("^patrol a sector", "which letter")
    choose("^b, 10 to 20 miles east", "which number")
    choose("^2, 10 to 20 miles north", "how far around it")
    step("5 miles", double_tap, "patrolling 5 miles around sector b 2")
    take_off()
    fight(150)

    to_main_menu()
    choose_mode("strike missions")
    step("open the list", double_tap, "choose a mission")
    choose("^enemy skill", "how good should enemy ground targets")
    choose("^hard", "enemy skill: hard in every mission")
    fly_mission("^chopper hunt", 6, "enemy skill is hard", "four attack choppers|4 attack choppers")

    fly_mission("^cut the supply line", 8, "trucks can't shoot back")
    take_off()
    fight(30)
    fly_mission("^sink the carrier", 1, "enemy carrier is 50 miles")
    take_off()
    fight(90)  # its first fighters come after a minute

    to_main_menu()
    choose_mode("strike missions")
    step("open the list", double_tap, "choose a mission")
    choose("^enemy skill", "how good should enemy ground targets")
    choose("^as each mission says", "enemy skill: as each mission says")
    choose("mission editor", "make a new mission")
    step("a new one", double_tap, "text box is open")
    step("name it", lambda: type_text("Ace%schoppers"), "editing ace choppers")
    choose("add hostile forces", "what do you want to add")
    choose("^chopper", "how many")
    choose("^2$", "how do they fly")
    choose("^realistic", "where do they go")
    step("a direction", double_tap, "which way")
    choose("^north-east, course 45", "how far")
    step("20 miles", double_tap, "how spread out")
    step("2 miles", double_tap, "what do they do")
    step("lie in wait", double_tap, "how good are the pilots")
    choose("^ace", "when do they arrive")
    step("from the start", double_tap, "do they have to be destroyed")
    step("as usual", double_tap, "added 2 .*chopper")
    choose("^groups", "there are none yet")
    step("a new one", double_tap, "nothing is in it yet")
    choose("^add objects already", "which objects go in group 1")
    step("the choppers", double_tap, "added to group 1")
    choose("^how it acts", "how does group 1 act")
    choose("^offensive", "what does group 1 go for")
    step("the pilots", double_tap, "group 1 is offensive")
    time.sleep(3)
    back("choose one to change it")
    time.sleep(3)
    back("editing ace choppers")
    choose("^save$", "saved as ace-choppers")
    text = adb("shell", f"cat /data/data/{PACKAGE}/files/data/missions/ace-choppers.tdvm")
    print(text)
    for part in ("chopper: .*count 2.*realistic", r"chopper: .*\bace\b", "chopper: .*group 1", "group 1: offensive"):
        if not re.search(part, text.lower()):
            finish(f"The saved mission doesn't have /{part}/.")
    choose("^save and fly it now", "main menu")
    time.sleep(1)
    into_flight()
    take_off()
    swipe(0, 0, hold=1)
    command("readouts", "mission objective", "2 choppers left")
    swipe(0, 0, hold=1)
    time.sleep(1)
    back("really want to quit")
    choose("^yes", "main menu", 60)
    choose("^combat log", "combat log")


def story():
    """The story: its scenes, the race it opens with, and then, with that behind the player, its first mission."""
    story_flight()
    command("readouts", "race lap", "lap")
    story_flight(b"\x32" * 4)  # the scores of the races and the death matches
    command("readouts", "mission objective", ".")
    swipe(0, 0, hold=1)
    time.sleep(2)
    command("^flying$", "refueler", "refueler")
    to_item("aircraft carrier")
    step("back out", lambda: adb("shell", "input", "keyevent", "KEYCODE_BACK"), None)


def story_flight(progress=None):
    if progress:
        adb("shell", "am", "force-stop", PACKAGE)
        folder = f"/data/data/{PACKAGE}/files/data"
        escaped = "".join(f"\\x{b:02x}" for b in progress)
        # The game must be able to read it: the same owner and security label as its own files.
        adb("shell", f"printf '{escaped}' > {folder}/mission.tdv && chown $(stat -c %u:%g {folder}) {folder}/mission.tdv"
            f" && chcon $(stat -c %C {folder}) {folder}/mission.tdv")
        print(adb("shell", f"ls -lZ {folder}/mission.tdv; xxd {folder}/mission.tdv"))
    to_main_menu()
    choose_mode("mission mode")
    step("choose it", double_tap, "main menu")
    time.sleep(1)
    into_flight()
    take_off()


def type_text(text):
    time.sleep(2)
    if text:
        adb("shell", "input", "text", text)
        time.sleep(1)
    adb("shell", "input", "keyevent", "KEYCODE_ENTER")


def talk(where, join=b""):
    """Talks for a moment, and checks that another player in the same place gets it."""
    spec = importlib.util.spec_from_file_location("voice", Path(__file__).parent.parent / ".github/scripts/server-voice-test.py")
    voice = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(voice)
    listener = voice.Player(4444, "Listener", False)
    if join:
        listener.send(voice.command(voice.CMD_JOIN_FFA, join))
    time.sleep(3)
    print("Microphone on, " + where, flush=True)
    fingers(2, dx=0.25)
    time.sleep(4)
    print("Microphone off", flush=True)
    fingers(2, dx=-0.25)
    time.sleep(3)
    heard = list(listener.tcp_voice.queue)
    listener.sock.close()
    print(f"The other player got {len(heard)} voice packets from {sorted({x[0] for x in heard})}", flush=True)
    if len(heard) < 50:
        finish("The other player didn't get the voice, " + where + ".")


def choose(item, pattern, seconds=15):
    """Finds an item in the open menu, and waits for what choosing it leads to."""
    time.sleep(1)
    to_item(item, 40)
    step("choose it", double_tap, pattern, seconds)


def back(pattern):
    step("back", lambda: adb("shell", "input", "keyevent", "KEYCODE_BACK"), pattern)


def shared_file(name):
    """What another app gets when the player shares a track or mission. Leaves Android's list of apps."""
    for _ in range(20):
        time.sleep(1)
        if re.search("mCurrentFocus=.*(Chooser|Resolver|intentresolver)", adb("shell", "dumpsys window", check=False)):
            break
    else:
        finish("Android's list of apps to share with never opened.")
    text = adb("shell", f"content read --uri 'content://{PACKAGE}.files/{name.replace(' ', '%20')}'")
    print(text)
    adb("shell", "input", "keyevent", "KEYCODE_BACK")
    return text


def open_file(name, text, item):
    """Has the game open a file, chosen in Android's own list."""
    with tempfile.TemporaryDirectory() as folder:
        with open(f"{folder}/{name}", "w") as f:
            f.write(text)
        adb("push", f"{folder}/{name}", f"/sdcard/Download/{name}")
    choose(item, "choose the file")
    for _ in range(20):
        time.sleep(2)
        adb("shell", "uiautomator dump /sdcard/window.xml", check=False)
        screen = adb("shell", "cat /sdcard/window.xml", check=False)
        found = re.search(rf'text="{re.escape(name)}"[^>]*bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"', screen)
        if found:
            x1, y1, x2, y2 = map(int, found.groups())
            adb("shell", "input", "tap", str((x1 + x2) // 2), str((y1 + y2) // 2))
            return
    finish("Android's list of files never showed the file: " + screen)


def explore():
    """Every gesture says what it does, and does nothing else."""
    choose("^tutorial and controls", "tutorial and controls")
    choose("try your controls", "make any gesture")
    step("double tap", double_tap, "^double tap: ")
    step("tap", lambda: tap(0.5, 0.5), "says your target")
    step("corner", lambda: tap(0.1, 0.1), "says your altitude")
    step("two-finger tap", lambda: fingers(2), "fires your weapon")
    step("three-finger tap", lambda: fingers(3), "menu of all other commands")
    step("two-finger hold", lambda: fingers(2, hold=1), "keep firing")
    step("swipe up", lambda: swipe(0, -0.4), "more throttle")
    step("three-finger swipe", lambda: fingers(3, dx=0.25), "landing gear")
    step("right side down", lambda: gravity(4.2, 4.9, 7.3), "^tilted right")
    gravity(4.9, 0, 8.5)
    time.sleep(3)
    step("far edge up", lambda: gravity(8.5, 0, 4.9), "^far edge up")
    gravity(4.9, 0, 8.5)
    time.sleep(3)
    step("onto its edge", lambda: gravity(0.3, 9.8, 0.4), "barrel roll right")
    gravity(4.9, 0, 8.5)
    time.sleep(3)
    back("use it again to leave")
    step("something else first", lambda: swipe(0.25, 0), "next target")
    back("use it again to leave")
    back("try your controls")
    back("tutorial and controls|main menu")


def editors():
    """Makes, shares, opens and flies a race track, and makes, shares and opens a strike mission."""
    to_main_menu()
    explore()
    choose("race track editor", "make a new track")
    choose("make a new track", "my track, track editor")
    choose("add a straight", "2 miles")
    step("two miles", double_tap, "added straight, 2 miles")
    choose("add a left turn", "90 degrees")
    choose("^100 degrees", "added left turn, 100 degrees")
    choose("type several", "text box is open")
    step("type them", lambda: type_text("straight%s3,right%s45"), "added 2 pieces")
    choose("read the whole track", "100 degrees")
    choose("^save", "saved my track")
    choose("share this track", "choose an app")
    track = shared_file("My Track.track")
    if "left 100" not in track:
        finish("The shared track isn't the one that was made.")
    time.sleep(3)
    back("race track editor|my track|make a new track")
    open_file("Sent.track", track, "open a track from a file")
    step("same name", lambda: None, "already have a track called my track")
    time.sleep(1)
    choose("keep both", "added my track 2")
    choose("^my track 2", "track editor")
    choose("test fly alone", "test flight")
    until_flying()
    swipe(0, 0, hold=1)
    back("really want to quit")
    choose("^yes", "back in the track editor", 60)

    to_main_menu()
    choose_mode("strike missions")
    step("open the list", double_tap, "choose a mission")
    choose("^enemy skill", "how good should enemy ground targets")
    choose("^hard", "enemy skill: hard in every mission")
    step("open it again", double_tap, "how good should enemy ground targets")
    choose("^as each mission says", "enemy skill: as each mission says")
    choose("mission editor", "make a new mission")
    step("a new one", double_tap, "text box is open")
    step("name it", lambda: type_text("Phone%stest"), "editing phone test")
    choose("add hostile forces", "what do you want to add")
    choose("sam battery", "how many")
    step("one", double_tap, "where do they go")
    choose("in a sector", "which letter")
    choose("^b, 10 to 20 miles east", "which number")
    choose("^3, 20 to 30 miles north", "when do they arrive")
    step("from the start", double_tap, "do they have to be destroyed")
    step("as usual", double_tap, "added 1 sam .*sector b 3")
    choose("add allied forces", "what do you want to add")
    choose("allied chopper", "how many")
    step("one", double_tap, "where do they start")
    choose("landed on the runway", "added 1 allied chopper, landed on the runway")
    choose("add allied forces", "what do you want to add")
    choose("allied battleship", "how many")
    step("one", double_tap, "where do they go")
    choose("beside the runway", "what do they do")
    choose("patrol a square 2 miles", "added 1 allied battleship.*patrolling 2 miles")
    choose("^enemy skill", "how often enemy ground targets")
    choose("^easy", "enemy skill: easy")
    choose("^save$", "saved as phone-test")
    choose("share this mission", "choose an app")
    mission = shared_file("phone-test.tdvm")
    if "sector b3" not in mission.lower():
        finish("The shared mission isn't the one that was made.")
    if "ally chopper: landed runway" not in mission.lower():
        finish("The shared mission doesn't have the allied chopper.")
    if "ally battleship: course 90, 1 miles, patrol 2" not in mission.lower():
        finish("The shared mission doesn't have the allied battleship.")
    if "enemy skill: easy" not in mission.lower():
        finish("The shared mission doesn't have the enemy skill.")
    time.sleep(3)
    back("mission editor|make a new mission")
    open_file("sent.tdvm", mission, "open a mission from a file")
    step("same name", lambda: None, "already have a mission called phone test")
    time.sleep(1)
    choose("keep both", "added phone test 2")
    open_file("wrong.tdvm", "This is not a mission", "open a mission from a file")
    step("a wrong file", lambda: None, "isn't a strike mission")


def online():
    """Logs on to a server on this computer and talks for a moment."""
    adb("shell", "pm", "grant", PACKAGE, "android.permission.RECORD_AUDIO")
    to_main_menu()
    step("microphone without a server", lambda: fingers(2, dx=0.25), "once you're on a server")
    choose_mode("multiplayer")
    step("choose it", double_tap, "main menu")
    time.sleep(1)
    step("first item", lambda: fingers(2, dy=-0.4), "start a new game")
    step("start", double_tap, "choose a server")
    to_item("connect to a new server")  # never the built-in one, which has real players
    step("address", double_tap, "text box is open")
    step("this computer", lambda: type_text("10.0.2.2"), "call sign. a text box")
    step("call sign", lambda: type_text("Emulator"), "password. a text box")
    step("as a guest", lambda: type_text(""), "hangar|create|join|welcome|game", 40)
    time.sleep(8)
    talk("in the hangar")
    sent = [x for x in adb("shell", f"cat /data/data/{PACKAGE}/files/data/trace.log").splitlines() if "Voice chat" in x]
    print("\n".join(sent))
    if not any(re.search(r"sent [1-9]\d{4,} samples", x) for x in sent):
        finish("The microphone sent nothing.")
    # Emulators on GitHub have no microphone, so the test can only find silence.
    command("phone", "test the microphone", "recorded only silence|that was your microphone", 30)
    time.sleep(2)
    join_free_for_all()
    swipe(0, 0, hold=1)
    talk("in the free-for-all", struct.pack("<i?", 0, True))
    step("no pause online", lambda: fingers(3, dy=0.4), "can't be paused")
    step("headphones come off", headphones_off, "^headphones disconnected$")
    leave_app()
    time.sleep(20)  # Android freezes ordinary apps in the background well before that
    before = processor_time()
    time.sleep(5)
    busy = processor_time() - before
    print("Busy while the player was away:", busy, flush=True)
    if busy < 5:
        finish("The online game stopped while the player was away.")
    step("come back", come_back, "you're back in the game")
    time.sleep(2)
    step("altitude, still flying", lambda: tap(0.1, 0.1), "feet|altitude")
    swipe(0, 0, hold=1)
    command("^game$", "leave this game", "really want to quit")
    to_item("^yes")
    step("leave", double_tap, "connect to the free-for-all", 40)  # the hangar's menu
    time.sleep(2)
    join_free_for_all()
    leave_app()
    rule = "OUTPUT -d 10.0.2.2 -p tcp --dport 4444 -j REJECT --reject-with tcp-reset"
    adb("shell", "iptables -I " + rule)
    time.sleep(15)
    adb("shell", "iptables -D " + rule)
    step("come back after the connection was lost", come_back, "connection to the server was lost while you were away")


def join_free_for_all():
    step("first item", lambda: fingers(2, dy=-0.4), "free-for-all")
    step("join it", double_tap, None)
    until_flying()


def update():
    """Updates the game to a \"newer\" build, really the same one, from a web server on this computer."""
    apk = sys.argv[1]
    with tempfile.TemporaryDirectory() as folder:
        shutil.copy(apk, f"{folder}/new.apk")
        with open(apk, "rb") as f:
            digest = hashlib.file_digest(f, "sha256").hexdigest()
        with open(f"{folder}/latest.txt", "w") as f:
            f.write(f"999999\nnew.apk\n{os.path.getsize(apk)}\n{digest}\n")
        web = subprocess.Popen([sys.executable, "-m", "http.server", "8765", "--directory", folder])
        adb("shell", "appops", "set", PACKAGE, "REQUEST_INSTALL_PACKAGES", "allow")
        adb("shell", "am", "force-stop", PACKAGE)

        def installed():
            return re.search(r"lastUpdateTime=(.*)", adb("shell", "dumpsys", "package", PACKAGE)).group(1)
        before = installed()
        step("start", lambda: launch("--es", "updates", "http://10.0.2.2:8765/"), "test build .* is available", 60)
        time.sleep(1)
        step("update now", double_tap, "downloading")
        step("download", lambda: None, "download finished", 240)
        for _ in range(60):
            time.sleep(3)
            if installed() != before:
                break
            adb("shell", "uiautomator dump /sdcard/window.xml", check=False)
            button = re.search(r'text="(?:Update|Install)"[^>]*bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"', adb("shell", "cat /sdcard/window.xml", check=False), re.I)
            if button:
                x1, y1, x2, y2 = map(int, button.groups())
                print("Android asks to confirm", flush=True)
                adb("shell", "input", "tap", str((x1 + x2) // 2), str((y1 + y2) // 2))
        else:
            finish("The update was never installed.")
        web.terminate()
    print("Updated:", before, "to", installed())


def flight():
    """A first start and the practice range: every flight gesture and movement."""
    step("start", launch, "setting up the game's sounds", 60)
    step("unpacked, welcome", lambda: None, "welcome to the three-d velocity", 240)
    time.sleep(1)
    step("skip the welcome and the music", double_tap, "tutorial that teaches you", 90)
    time.sleep(1)
    step("next choice", lambda: swipe(0.25, 0), "not now")
    step("choose it", double_tap, "main menu", 30)
    time.sleep(1)
    step("cut the help short", lambda: tap(0.5, 0.5), None)
    to_item("mode selection")
    step("open it", double_tap, ".")
    to_item("practice range")
    step("choose it", double_tap, "main menu")
    time.sleep(1)
    into_flight()
    step("full throttle", lambda: swipe(0, -0.4, hold=6), None)
    time.sleep(12)
    step("speed", lambda: tap(0.9, 0.1), "knots")
    since = len(said)
    step("far edge up to take off", lambda: gravity(7.5, 0, 6.3), None)
    time.sleep(15)
    if not expect("^nose up", 1, since):
        finish(f"Raising the nose didn't say its angle. Heard since: {said[since:]}")
    step("altitude", lambda: tap(0.1, 0.1), "feet|altitude")
    swipe(0, 0, hold=1)  # the flight stops while a readout is spoken, until something is pressed
    step("far edge back to level", lambda: gravity(4.9, 0, 8.5), "^nose level", 20)
    time.sleep(2)
    readout("heading before", 0.1, 0.9)
    gravity(4.2, 4.9, 7.3)  # the right side down
    time.sleep(5)
    gravity(4.9, 0, 8.5)
    time.sleep(4)
    heading = readout("heading after banking right", 0.1, 0.9)
    if re.match(r"zero|three hundred|two hundred", heading):
        finish("Tilting right didn't turn the jet right.")
    step("sector", lambda: tap(0.9, 0.9), "sector")
    gravity(8.5, 0, 4.9)  # climb: the radar reaches further from higher up
    time.sleep(2)
    for _ in range(25):
        since = len(said)
        print(f"[{time.time() - start:6.1f}] lock on", flush=True)
        swipe(0.25, 0)
        line = expect(".", 5, since)
        if line and expect(r"^(1|one)\.? (?!thousand|hundred|point)", 1, since):
            break
        time.sleep(4)
    else:
        finish("Never locked on to a practice target.")
    time.sleep(5)
    step("target", lambda: tap(0.5, 0.5), ".")
    gravity(4.9, 0, 8.5)
    time.sleep(4)
    before = ammunition()
    step("two-finger tap fires", lambda: fingers(2), None)
    time.sleep(2)
    step("two-finger hold keeps firing", lambda: fingers(2, hold=2), None)
    time.sleep(2)
    after = ammunition()
    if before == after:
        finish("Firing used no ammunition.")
    step("one-finger hold picks the next weapon", lambda: swipe(0, 0, hold=1), None)  # said by a recording
    time.sleep(3)
    if ammunition() == after:
        finish("Holding one finger didn't change the weapon.")
    step("fire that one", lambda: fingers(2), None)
    time.sleep(4)
    step("three-finger swipe raises the landing gear", lambda: fingers(3, dx=0.25), None)
    time.sleep(20)
    if knots() <= 300:
        finish("The landing gear didn't come up: with it down the jet can't fly faster than 300 knots.")
    gravity(7.5, 0, 6.3)  # some height first: a split-S costs thousands of feet
    time.sleep(20)
    gravity(4.9, 0, 8.5)
    time.sleep(3)
    ordinary = move(None, (4.0, 5.6, 7.0), 4)
    hard = move("hardTurn", (6.0, 6.9, 3.5), 4)
    if not 0 < ordinary < hard:
        finish("The hard turn wasn't tighter than an ordinary bank.")
    if move("hardTurn", (6.0, -6.9, 3.5), 4) >= 0:
        finish("The hard turn to the left didn't turn left.")
    move("rollRight", (0.3, 9.8, 0.4), 3)
    move("rollLeft", (0.3, -9.8, 0.4), 3)
    # Set further than upright: the emulator only follows a jump gradually, and a slow flip is just a climb.
    if abs(move("splitS", (4.9, 0, -8.5), 10)) < 150:
        finish("The split-S didn't turn the jet around.")
    step("altitude after the split-S", lambda: tap(0.1, 0.1), "feet|altitude")
    swipe(0, 0, hold=1)
    step("throttle down", lambda: swipe(0, 0.4, hold=6), None)
    time.sleep(8)
    # The flight stops while a readout is spoken, until something is pressed; the one-finger hold does that here.
    speeds = [knots()]
    if not any("throttle zero percent" in x for x in said[-3:]):
        finish("The throttle didn't go down: " + said[-1])
    step("coast", lambda: swipe(0, 0, hold=5), None)
    speeds.append(knots())
    step("two-finger swipe down and hold brakes", lambda: fingers(2, dy=0.4, hold=5), None)
    speeds.append(knots())
    print("Speeds before coasting, before braking and after braking:", speeds)
    if speeds[1] - speeds[2] < 1.5 * max(4, speeds[0] - speeds[1]):
        finish("Braking didn't slow the jet down.")
    # The throttle is still at zero, where the afterburners only burn while the fingers stay down.
    step("two-finger swipe up and hold: afterburners", lambda: fingers(2, dy=-0.4, hold=6), None)
    speeds.append(knots())
    print("Speed after holding the afterburners:", speeds[3])
    if speeds[3] <= speeds[2]:
        finish("The afterburners didn't stay on while the fingers were down.")
    step("coast again", lambda: swipe(0, 0, hold=5), None)
    speeds.append(knots())
    print("Speed after letting go of them:", speeds[4])
    if speeds[4] >= speeds[3]:
        finish("The afterburners stayed on at zero throttle after letting go.")
    step("full throttle again", lambda: swipe(0, -0.4, hold=6), None)
    time.sleep(2)
    step("two-finger swipe up: afterburners", lambda: fingers(2, dy=-0.4), None)
    time.sleep(3)
    step("three-finger swipe up sets level", lambda: fingers(3, dy=-0.4), "(?<!nose )level")
    time.sleep(2)
    step("a shake sets level", shake, "level set")
    time.sleep(3)  # until the emulator's gravity has settled
    step("level again", lambda: fingers(3, dy=-0.4), "(?<!nose )level")
    time.sleep(2)
    step("three-finger tap opens the commands", lambda: fingers(3), "weapons and targets")
    step("next group", lambda: swipe(0.25, 0), "flying")
    to_item("touch and tilt")
    step("open it", double_tap, "bank sensitivity: normal")
    step("change it", double_tap, "bank sensitivity: high")
    to_item("barrel roll: normal")
    step("change it", double_tap, "barrel roll: starts later")
    step("close them", lambda: fingers(3), None)
    time.sleep(2)
    move(None, (1.7, 9.2, 2.9), 3)  # 70 degrees over, where a roll normally starts
    command("touch and tilt", "back to normal", "all back to normal")
    time.sleep(2)
    pad_and_keyboard()
    leave_app()
    time.sleep(4)
    step("come back", come_back, "^paused")
    since = len(said)
    tap(0.1, 0.1)
    if expect("feet", 3, since):
        finish("The flight went on before the player did.")
    go_on()
    step("headphones come off", headphones_off, "headphones disconnected. paused")
    go_on()
    step("a call", lambda: adb("emu", "gsm", "call", "5551234"), "sound focus LossTransient$", 20)
    time.sleep(3)
    step("the caller gives up", lambda: adb("emu", "gsm", "cancel", "5551234"), "^paused", 20)
    go_on()
    since = len(said)
    print("a notification", adb("shell", "su shell cmd notification post -t Test test Hello"), flush=True)  # not as root, which has no sound
    if not expect("sound focus LossTransientCanDuck", 15, since):
        print(adb("shell", "logcat -d | grep -iE 'notif|ringtone' | tail -40; dumpsys audio | grep -A12 -i 'focus stack'; "
                  "settings get system notification_sound; dumpsys notification | grep -A25 'Notification List'", check=False))
        finish("The game didn't get quieter for a notification.")
    if not expect("sound focus Gain$", 15, since):
        finish("The game stayed quiet after the notification.")
    step("altitude, still flying", lambda: tap(0.1, 0.1), "feet|altitude")
    step("back gesture asks about leaving", lambda: adb("shell", "input", "keyevent", "KEYCODE_BACK"), ".", 15)
    time.sleep(3)
    if not adb("shell", "pidof", PACKAGE, check=False).strip():
        finish("The game is no longer running.")


start = time.time()
os.makedirs(OUT, exist_ok=True)
for attempt in range(20):  # just after starting, the emulator may drop the connection
    adb("root", check=False)
    time.sleep(3)
    if adb("shell", "id", "-u", check=False).strip() == "0":
        break
else:
    raise SystemExit("The emulator never gave root access.")
device, max_x, max_y, max_pressure = find_touch_screen()
print(adb("install", "-r", sys.argv[1]))
adb("shell", "setprop", "log.tag.TDVSPEECH", "DEBUG")
adb("logcat", "-c")
threading.Thread(target=listen, daemon=True).start()
gravity(4.9, 0, 8.5)  # sideways, tilted 30 degrees towards the player

for part in sys.argv[2:] or ["flight"]:
    print(f"======== {part}", flush=True)
    globals()[part]()
finish()
print("The game started, spoke, took swipes and taps, and flew.")
