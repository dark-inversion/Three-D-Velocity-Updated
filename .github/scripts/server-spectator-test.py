#!/usr/bin/env python3
"""Spectator cockpit test for the TDV server binary.

A spectator hears the cockpit of the pilot they watch. The server says it can do that at log on (flag 1 << 31), a game
says it understands with cmd_cockpit "hello" from the lobby, and then:
  * a pilot is told when somebody starts watching them, and when nobody is left,
  * the pilot's cockpit goes only to the spectators watching that pilot,
  * nobody can send another pilot's cockpit, a spectator can't send one, and a pilot can't watch,
  * a bot's cockpit comes from the game that flies it,
  * too long a cockpit is dropped without upsetting anything,
  * a pilot with an older game is never sent the command,
  * a spectator who leaves counts as no longer watching, and a late cockpit reaching the lobby does no harm.

Usage: server-spectator-test.py <path-to-TDVServer>
"""
import importlib.util
import os
import struct
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("race", os.path.join(HERE, "server-race-test.py"))
race = importlib.util.module_from_spec(spec)
spec.loader.exec_module(race)
acc, mp, Watcher = race.acc, race.mp, race.Watcher
s = mp.dotnet_string

CMD_JOIN_FFA, CMD_DISCONNECT_ME, CMD_WHOIS, CMD_CREATE_BOT, CMD_COCKPIT = 9, 10, 15, 21, 74
HELLO, WATCH, DATA = 0, 1, 2


def cockpit(what, *parts):
    return mp.command(CMD_COCKPIT, bytes([what]) + b"".join(parts))


def data(tag, payload):
    return cockpit(DATA, s(tag), struct.pack("<H", len(payload)), payload)


def told(watcher):
    """(tag, watched) for each time the server told a pilot whether they are watched."""
    out = []
    for f in watcher.commands(CMD_COCKPIT):
        if f[2] == WATCH:
            tag, pos = mp.read_dotnet_string(f, 3)
            out.append((tag, f[pos] == 1))
    return out


def heard(watcher):
    """(tag, bytes) for each cockpit a spectator was sent."""
    out = []
    for f in watcher.commands(CMD_COCKPIT):
        if f[2] == DATA:
            tag, pos = mp.read_dotnet_string(f, 3)
            n = struct.unpack("<H", f[pos:pos + 2])[0]
            assert len(f) == pos + 2 + n, "the length doesn't match"
            out.append((tag, f[pos + 2:]))
    return out


def join(player, spectator=False):
    player.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 1 if spectator else 0) + bytes([1])))
    time.sleep(0.5)


def listen(*players):
    for p in players:
        p.drain()
    watchers = [Watcher(p) for p in players]
    return watchers


def pump(watchers, seconds=0.7):
    for w in watchers:
        w.pump(seconds / len(watchers))


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    proc, output = acc.start_server(binary, port, tempfile.mkdtemp(prefix="tdv-spectator-"))
    try:
        alice, bob, sam, tess, old = (mp.Player(port, n) for n in ("Alice", "Bob", "Sam", "Tess", "Olduser"))
        assert alice.flags & (1 << 31), "the server doesn't say it passes cockpits on"
        for p in (alice, bob, sam, tess):
            p.send(cockpit(HELLO))
        join(alice)
        join(bob)
        join(old)
        join(sam, spectator=True)
        join(tess, spectator=True)

        print("Sam watches Alice: Alice is told, and only Sam hears her cockpit")
        ws = listen(alice, bob, sam, tess, old)
        a, b, sa, te, o = ws
        sam.send(cockpit(WATCH, s(alice.tag)))
        pump(ws)
        assert told(a) == [(alice.tag, True)], told(a)
        assert told(b) == [], told(b)
        alice.send(data(alice.tag, b"\x00cockpit"))
        pump(ws)
        assert heard(sa) == [(alice.tag, b"\x00cockpit")], heard(sa)
        for w in (a, b, te, o):
            assert heard(w) == [], "someone not watching Alice heard her cockpit"

        print("Nobody can speak for another pilot, a spectator sends nothing, and a pilot can't watch")
        ws = a, b, sa, te, o = listen(alice, bob, sam, tess, old)
        bob.send(data(alice.tag, b"\x00fake"))
        tess.send(data(alice.tag, b"\x00fake"))
        bob.send(cockpit(WATCH, s(alice.tag)))
        pump(ws)
        alice.send(data(alice.tag, b"\x00real"))
        pump(ws)
        assert heard(sa) == [(alice.tag, b"\x00real")], heard(sa)
        assert heard(b) == [], "a pilot was sent another pilot's cockpit"

        print("Sam moves to Bob while Tess stays with Alice; then nobody is left with Alice")
        tess.send(cockpit(WATCH, s(alice.tag)))
        time.sleep(0.3)
        ws = a, b, sa, te, o = listen(alice, bob, sam, tess, old)
        sam.send(cockpit(WATCH, s(bob.tag)))
        pump(ws)
        assert told(a) == [(alice.tag, True)], told(a)
        assert told(b) == [(bob.tag, True)], told(b)
        ws = a, b, sa, te, o = listen(alice, bob, sam, tess, old)
        tess.send(cockpit(WATCH, s("")))
        pump(ws)
        assert told(a) == [(alice.tag, False)], told(a)

        print("An older game that is watched is never sent the command")
        tess.send(cockpit(WATCH, s(old.tag)))
        pump(ws)
        assert o.commands(CMD_COCKPIT) == [], "an older game was sent cmd_cockpit"

        print("A bot's cockpit comes from the game that flies it")
        ws = a, b, sa, te, o = listen(alice, bob, sam, tess, old)
        alice.send(mp.command(CMD_CREATE_BOT))
        pump(ws)
        bot, _ = mp.read_dotnet_string(a.commands(CMD_CREATE_BOT)[0], 2)
        tess.send(cockpit(WATCH, s(bot)))
        pump(ws)
        assert (bot, True) in told(a), told(a)
        bob.send(data(bot, b"\x00not his"))
        alice.send(data(bot, b"\x00bot"))
        pump(ws)
        assert heard(te) == [(bot, b"\x00bot")], heard(te)

        print("Too long a cockpit is dropped, and the pilot flies on")
        ws = a, b, sa, te, o = listen(alice, bob, sam, tess, old)
        bob.send(data(bob.tag, b"\x00" * 1025))
        bob.send(data(bob.tag, b"\x00ok"))
        pump(ws)
        assert heard(sa) == [(bob.tag, b"\x00ok")], [len(d) for _, d in heard(sa)]

        print("Sam leaves: Bob is no longer watched, and a late cockpit in the lobby does no harm")
        ws = a, b, sa, te, o = listen(alice, bob, sam, tess, old)
        sam.send(mp.command(CMD_DISCONNECT_ME))
        pump(ws)
        assert told(b) == [(bob.tag, False)], told(b)
        sam.send(data(sam.tag, b"\x00late") + cockpit(WATCH, s(bob.tag)))
        time.sleep(0.5)
        race.ask(sam, CMD_WHOIS)
        assert not sam.closed, "Sam was disconnected"
        print("PASS: spectators hear the cockpit they watch")
    finally:
        acc.stop(proc, output)


if __name__ == "__main__":
    main()
