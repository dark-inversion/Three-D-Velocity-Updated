#!/usr/bin/env python3
"""Anti-cheat test for the TDV server binary.

In watch mode (the default) impossible flight data is logged but still passed on. In enforce mode it is dropped,
false kill credit is refused, and a player who keeps it up is kicked. Honest flying and real kills are untouched.

Usage: server-anticheat-test.py <path-to-TDVServer>
"""
import importlib.util
import os
import queue
import struct
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("mp", os.path.join(HERE, "server-multiplayer-test.py"))
mp = importlib.util.module_from_spec(spec)
spec.loader.exec_module(mp)
spec = importlib.util.spec_from_file_location("acc", os.path.join(HERE, "server-accounts-test.py"))
acc = importlib.util.module_from_spec(spec)
spec.loader.exec_module(acc)

CMD_JOIN_FFA = 9
CMD_UPDATE_POINTS = 17
CMD_NEWVAL = 20
s = mp.dotnet_string

DAMAGE, DIRECTION, X, Y, Z, SPEED, RUNWAY = 1, 2, 3, 4, 5, 6, 8
REGISTER_LOCK, FIRE_WEAPON = 15, 16
MISSILE = 1


def update(tag, damage=100, x=None, y=None, z=None, speed=None, lock=None, fire=()):
    """A flight update in the game's layout: fields, then actions (lock, fire)."""
    fields = [bytes([DAMAGE]) + struct.pack("<i", damage), bytes([DIRECTION]) + struct.pack("<i", 90)]
    for code, value in ((X, x), (Y, y), (Z, z), (SPEED, speed)):
        if value is not None:
            fields.append(bytes([code]) + struct.pack("<f", value))
    actions = []
    if lock:
        actions.append(bytes([REGISTER_LOCK]) + s(lock))
    for i, weapon in enumerate(fire):
        actions.append(bytes([FIRE_WEAPON, weapon]) + s("w%d" % i))
    body = s(tag) + struct.pack("<H", len(fields)) + b"".join(fields) + struct.pack("<h", len(actions)) + b"".join(actions)
    return mp.frame(struct.pack("<bI", 2, 1 + 4 + len(body)) + body)


def updates_seen(player, seconds=1.5):
    seen = []
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if f[0] == 2:
            seen.append(f)
    return seen


def got_points(player, seconds=3):
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) >= 2 and f[0] == 1 and f[1] == CMD_NEWVAL:
            return True
    return False


def logged(output, text):
    time.sleep(0.3)
    return any(text in line for line in output)


def into_game(port, names):
    players = [mp.Player(port, n, n.lower() + "pw1") for n in names]
    for p in players:
        p.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0)))
    time.sleep(1.5)
    return players


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-anticheat-")
    proc, output = acc.start_server(binary, port, data_dir)
    try:
        assert logged(output, "Anti-cheat: watch"), "the startup log doesn't say the anti-cheat is watching"
        alice, mallory = into_game(port, ["Alice", "Mallory"])

        print("Honest flying raises nothing")
        for i in range(5):
            mallory.send(update(mallory.tag, x=10 + i * 0.05, y=10, z=10000, speed=600))
            time.sleep(0.2)
        alice.send(update(alice.tag, x=12, y=12, z=9000, speed=500, lock=mallory.tag, fire=[MISSILE]))
        time.sleep(0.5)
        assert not logged(output, "Anti-cheat (watch)"), "honest flying was reported"
        alice.drain()
        mallory.send(mp.command(CMD_UPDATE_POINTS, s(alice.tag)))
        assert got_points(alice), "a real kill (Alice fired at Mallory) wasn't credited"
        assert not logged(output, "hadn't fired"), "a real kill was reported"

        print("Watch mode logs impossible data but still passes it on")
        alice.drain()
        mallory.send(update(mallory.tag, x=10.3, y=10, z=10000, speed=9000))
        assert updates_seen(alice), "watch mode dropped an update"
        assert logged(output, "Mallory reported a speed of 9000"), "impossible speed wasn't logged"
        mallory.send(update(mallory.tag, x=400, y=400, z=10000, speed=600))
        assert logged(output, "Mallory jumped"), "a jump across the map wasn't logged"
        mallory.send(update(alice.tag, x=1, y=1, z=1000, speed=500))
        assert logged(output, "isn't theirs"), "an update for someone else's plane wasn't logged"
        mallory.send(update(mallory.tag, damage=50, x=400.05, y=400, z=10000, speed=600))
        mallory.send(update(mallory.tag, damage=100, x=400.1, y=400, z=10000, speed=600))
        assert logged(output, "damage points go up"), "healing in mid-flight wasn't logged"
        mallory.send(update(mallory.tag, x=400.15, y=400, z=10000, speed=600, lock=alice.tag, fire=[MISSILE] * 9))
        assert logged(output, "more than a plane carries"), "too many missiles wasn't logged"
        bob = mp.Player(port, "Bob", "bobpw12")
        bob.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0)))
        time.sleep(1.5)
        mallory.drain()
        bob.send(mp.command(CMD_UPDATE_POINTS, s(mallory.tag)))
        assert logged(output, "hadn't fired"), "kill credit for someone who never fired at them wasn't logged"
        for p in (alice, mallory, bob):
            p.sock.close()
        time.sleep(0.5)
        acc.stop(proc, output)

        print("Enforce mode drops impossible data, refuses false credit and kicks repeat offenders")
        proc, output = acc.start_server(binary, port, data_dir, ["--anti-cheat", "enforce"])
        alice, mallory = into_game(port, ["Alice", "Mallory"])
        mallory.send(update(mallory.tag, x=10, y=10, z=10000, speed=600))
        time.sleep(0.5)
        alice.drain()
        mallory.send(update(mallory.tag, x=10.01, y=10, z=10000, speed=9000))
        assert not updates_seen(alice), "an impossible speed was passed on"
        mallory.send(update(mallory.tag, x=10.02, y=10, z=10000, speed=600))
        assert updates_seen(alice), "an honest update after it was dropped"
        alice.drain()
        mallory.send(mp.command(CMD_UPDATE_POINTS, s(alice.tag)))
        assert not got_points(alice, 2), "kill credit was given to someone who never fired"
        for i in range(12):
            mallory.send(update(mallory.tag, x=10.02, y=10, z=10000, speed=9000 + i))
            time.sleep(0.05)
        assert acc.wait_closed(mallory, 10), "a player who kept sending impossible data wasn't kicked"
        alice.sock.close()
        time.sleep(0.5)
        acc.stop(proc, output)
        print("Anti-cheat test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
        time.sleep(0.2)
        print("".join(output))
        raise


if __name__ == "__main__":
    main()
