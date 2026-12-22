#!/usr/bin/env python3
"""Online racing test for the TDV server binary.

An admin adds a short track from the game, hosts a race on it and starts it with two other players. The server
sends everyone the track, follows each racer from their flight updates, and decides the finishing order itself:
the faster honest racer wins, and a player whose game "teleports" down the track gets no further than a jet could
fly, so doesn't finish first. When the last human finishes or leaves, everyone hears the results and goes back to
the lobby. Non-admins can't add tracks, and the server window lists, adds and removes tracks.

Usage: server-race-test.py <path-to-TDVServer>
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

s = mp.dotnet_string
CMD_CREATE_GAME, CMD_JOIN_GAME, CMD_SERVER_MESSAGE, CMD_REQUEST_GAME_LIST = 5, 6, 8, 12
CMD_GAME_ENDED, CMD_REQUEST_START, CMD_DISCONNECT_ME = 16, 19, 10
CMD_RACE_TRACKS, CMD_RACE_TRACK, CMD_RACE_FINISHED, CMD_ADD_RACE_TRACK, CMD_REMOVE_RACE_TRACK = 51, 52, 54, 55, 56
RACE = 12
RACING_FLAG = 131072
DAMAGE, DIRECTION, X, Y, Z, SPEED, RUNWAY = 1, 2, 3, 4, 5, 6, 8

SPRINT = "name Test Sprint\nlaps 2\ndifficulty easy\nstraight 1\nright 90\nstraight 1\n"


def update(tag, x, y, heading, on_runway=False):
    fields = [bytes([DAMAGE]) + struct.pack("<i", 100), bytes([DIRECTION]) + struct.pack("<i", heading),
              bytes([X]) + struct.pack("<f", x), bytes([Y]) + struct.pack("<f", y), bytes([Z]) + struct.pack("<f", 5000),
              bytes([SPEED]) + struct.pack("<f", 900), bytes([RUNWAY, 1 if on_runway else 0])]
    body = s(tag) + struct.pack("<H", len(fields)) + b"".join(fields) + struct.pack("<h", 0)
    return mp.frame(struct.pack("<bI", 2, 1 + 4 + len(body)) + body)


def ask(player, cmd, args=b""):
    player.drain()
    player.send(mp.command(cmd, args))
    return acc.response_body(player)


def track_list(player):
    body = ask(player, CMD_RACE_TRACKS)
    count = struct.unpack("<h", body[:2])[0]
    pos, names = 2, []
    for _ in range(count):
        name, pos = mp.read_dotnet_string(body, pos)
        _, pos = mp.read_dotnet_string(body, pos)
        names.append(name)
    return names


def track_command(player, cmd, text):
    body = ask(player, cmd, s(text))
    message, _ = mp.read_dotnet_string(body, 1)
    print("  -> %s %r" % (body[0] == 1, message))
    return body[0] == 1, message


class Watcher:
    """Collects what one player hears: commands by number, and server messages as text."""

    def __init__(self, player):
        self.player = player
        self.frames = []

    def pump(self, seconds=0.0):
        deadline = time.time() + seconds
        while True:
            try:
                self.frames.append(self.player.frames.get(timeout=0.05))
            except queue.Empty:
                if time.time() >= deadline:
                    return

    def commands(self, cmd):
        return [f for f in self.frames if len(f) >= 2 and f[0] == 1 and f[1] == cmd]

    def messages(self):
        return [mp.read_dotnet_string(f, 2)[0] for f in self.commands(CMD_SERVER_MESSAGE)]

    def finishes(self):
        out = []
        for f in self.commands(CMD_RACE_FINISHED):
            rid, pos = mp.read_dotnet_string(f, 2)
            name, pos = mp.read_dotnet_string(f, pos)
            place = f[pos]
            ms = struct.unpack("<i", f[pos + 1:pos + 5])[0]
            out.append((name, place, ms))
        return out


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-race-")
    # Admins must be registered when the server starts: register Boss, then start it again.
    proc, output = acc.start_server(binary, port, data_dir)
    mp.Player(port, "Boss", "bosspw12").sock.close()
    time.sleep(0.5)
    acc.stop(proc, output)
    proc, output = acc.start_server(binary, port, data_dir)
    try:
        boss = mp.Player(port, "Boss", "bosspw12")
        bob = mp.Player(port, "Bob", "bobpw123")
        mallory = mp.Player(port, "Mallory", "mallorypw1")
        assert boss.flags & RACING_FLAG, "the login doesn't say the server runs races"

        print("The server has the built-in tracks")
        names = track_list(bob)
        assert "Training Circuit" in names and "Grand Tour" in names, names

        print("Only admins add tracks; a broken track is refused with the reason")
        ok, message = track_command(bob, CMD_ADD_RACE_TRACK, SPRINT)
        assert not ok and "admin" in message
        ok, message = track_command(boss, CMD_ADD_RACE_TRACK, "name Bad\nleft 45\n")
        assert not ok and "start with a straight" in message
        ok, _ = track_command(boss, CMD_ADD_RACE_TRACK, SPRINT)
        assert ok and "Test Sprint" in track_list(bob)
        assert os.path.exists(os.path.join(data_dir, "tracks", "Test Sprint.track")), "the added track wasn't saved"
        ok, message = track_command(boss, CMD_REMOVE_RACE_TRACK, "Training Circuit")
        assert not ok and "built in" in message

        print("Boss hosts a one lap race on Test Sprint; Bob and Mallory join")
        boss.drain()
        boss.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", RACE) + bytes([1]) + s("Test Sprint") + bytes([1])))
        host = Watcher(boss)
        host.pump(1.5)
        tracks = host.commands(CMD_RACE_TRACK)
        assert tracks, "the host wasn't sent the track"
        text, _ = mp.read_dotnet_string(tracks[0], 2)
        assert "name Test Sprint" in text and "laps 1" in text, text
        body = ask(bob, CMD_REQUEST_GAME_LIST)
        count = struct.unpack("<h", body[:2])[0]
        assert count == 1, "the race isn't in the game list"
        game_id, pos = mp.read_dotnet_string(body, 2)
        description, pos = mp.read_dotnet_string(body, pos)
        game_type = struct.unpack("<i", body[pos:pos + 4])[0]
        print("  " + description)
        assert game_type == RACE and "Race on Test Sprint" in description, (game_type, description)
        racers = [Watcher(bob), Watcher(mallory)]
        for p in (bob, mallory):
            p.drain()
            p.send(mp.command(CMD_JOIN_GAME, bytes([2]) + s(game_id) + struct.pack("<i", 0)))
        time.sleep(1.5)
        for w in racers:
            w.pump(0.2)
            assert w.commands(CMD_RACE_TRACK), w.player.name + " wasn't sent the track"

        print("Boss starts the race")
        body = ask(boss, CMD_REQUEST_START)
        assert body[0] == 1, "the host couldn't start the race"
        start = time.time()

        # Bob flies honestly at about 1,500 mph, Boss at about 1,000 mph. Mallory's game claims to jump
        # a mile at a time, every half second: three times what a jet can do.
        def place(t, mph):
            miles = mph * t / 3600.0
            if miles <= 1.02:
                return 0.0, miles, 0
            return min(miles - 1.02, 1.1), 1.02, 90

        cheat_moves = [(0.0, 1.0, 0), (0.0, 1.0, 90), (1.0, 1.0, 90), (2.0, 1.0, 90), (3.0, 1.0, 90)]
        while time.time() - start < 12:
            t = time.time() - start
            for p, mph in ((bob, 1500), (boss, 1000)):
                x, y, heading = place(t, mph)
                p.send(update(p.tag, x, y, heading))
            step = int(t / 0.5)
            if step < len(cheat_moves):
                x, y, heading = cheat_moves[step]
                mallory.send(update(mallory.tag, x, y, heading))
            host.pump(0.1)
            if len(host.finishes()) >= 2:
                break
        finishes = host.finishes()
        print("  finishes: %s" % finishes)
        assert [f[0] for f in finishes][:2] == ["Bob", "Boss"], "the server's finishing order is wrong: %s" % finishes
        assert finishes[0][1] == 1 and finishes[1][1] == 2
        assert 2000 <= finishes[0][2] <= 8000, "Bob's time isn't the server's own: %d ms" % finishes[0][2]
        assert "Mallory" not in [f[0] for f in finishes], "the teleporting cheater finished"

        print("Mallory leaves; the race is over and everyone hears the results")
        mallory.send(mp.command(CMD_DISCONNECT_ME))
        host.pump(3)
        results = [m for m in host.messages() if m.startswith("Race results")]
        assert results, "no results: %s" % host.messages()
        print("  " + results[0])
        assert "First, Bob" in results[0] and "Second, Boss" in results[0] and "Mallory in the F-16 did not finish" in results[0]
        assert host.commands(CMD_GAME_ENDED), "the race didn't end"
        mallory_heard = Watcher(mallory)
        mallory_heard.pump(0.5)
        assert any(m.startswith("Race results") for m in mallory_heard.messages()), "a racer who left didn't hear the results"

        print("Back in the lobby, Bob's stats count the win")
        title, stats = acc.lines(bob, 44, s(""))
        assert any("1" in line and "won" in line.lower() for line in stats), stats

        for p in (boss, bob, mallory):
            p.sock.close()
        time.sleep(0.5)
        acc.stop(proc, output)
        print("Race test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
        time.sleep(0.2)
        print("".join(output))
        raise


if __name__ == "__main__":
    main()
