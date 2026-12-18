#!/usr/bin/env python3
"""Death match scoring test for the TDV server binary.

Checks the rules a host can pick for a death match:

  * the server's suggested rule (--scoring, --time-limit, --kill-target) comes back from cmd_ruleDefaults,
  * kill target: the host sets "first to 2 kills", a second player joins, the game starts and both get the rule;
    the shot-down player comes back with cmd_respawn (even the host can be shot down without ending the game),
    and the second kill ends the game with the winner announced,
  * last jet standing (no rule sent, as older games do): when one pilot is left, the server says who won,
  * four pilots can all join one death match (it used to close at two), and the last one wins,
  * timed: a 1 minute game ends when the time is up and says who won.

Usage: server-scoring-test.py <path-to-TDVServer>
"""
import importlib.util
import os
import queue
import struct
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("acc", os.path.join(HERE, "server-accounts-test.py"))
acc = importlib.util.module_from_spec(spec)
spec.loader.exec_module(acc)
mp = acc.mp
s = mp.dotnet_string

CMD_START_GAME = 2
CMD_REQUEST_CREATE = 4
CMD_CREATE_GAME = 5
CMD_JOIN_GAME = 6
CMD_SERVER_MESSAGE = 8
CMD_REQUEST_GAME_LIST = 12
CMD_DELETE_FROM_GAME = 13
CMD_GAME_ENDED = 16
CMD_UPDATE_POINTS = 17
CMD_REQUEST_START_GAME = 19
CMD_SET_GAME_RULES = 60
CMD_GAME_RULES = 61
CMD_RESPAWN = 62
CMD_RULE_DEFAULTS = 63
SCORING_MODES = 1 << 20
ONE_ON_ONE = 9


def wait_for(player, test, timeout=10):
    """Waits for a frame from the server that passes test(frame); returns it, or None."""
    deadline = time.time() + timeout
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if test(f):
            return f
    return None


def is_cmd(cmd):
    return lambda f: len(f) >= 2 and f[0] == 1 and f[1] == cmd


def says(text):
    data = text.encode("utf-8")
    return lambda f: len(f) >= 2 and f[0] == 1 and f[1] == CMD_SERVER_MESSAGE and data in f


def create_game(host, rule=None, minutes=0, target=0):
    host.drain()
    host.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", ONE_ON_ONE) + bytes([1])))
    assert wait_for(host, is_cmd(CMD_REQUEST_CREATE)), "the host wasn't put in the game"
    if rule is not None:
        host.send(mp.command(CMD_SET_GAME_RULES, bytes([rule]) + struct.pack("<ii", minutes, target)))


def join_only_game(player):
    player.drain()
    player.send(mp.command(CMD_REQUEST_GAME_LIST))
    body = acc.response_body(player)
    count = struct.unpack("<h", body[:2])[0]
    assert count == 1, "expected one open game, got %d" % count
    game_id, pos = mp.read_dotnet_string(body, 2)
    description, pos = mp.read_dotnet_string(body, pos)
    player.send(mp.command(CMD_JOIN_GAME, bytes([2]) + s(game_id) + struct.pack("<i", 0)))
    assert acc.response_body(player)[0] == 1, "couldn't join the game"
    assert wait_for(player, is_cmd(CMD_REQUEST_CREATE)), "the joiner wasn't put in the game"
    return description


def start(host):
    host.drain()
    host.send(mp.command(CMD_REQUEST_START_GAME))
    assert acc.response_body(host)[0] == 1, "the game didn't start"


def shot_down(loser, winner):
    """What a game sends when its pilot is shot down: who did it, then leave the game."""
    loser.send(mp.command(CMD_UPDATE_POINTS, s(winner.tag)))
    time.sleep(0.3)
    loser.send(mp.command(CMD_DELETE_FROM_GAME))
    time.sleep(0.5)


def respawn(player):
    player.drain()
    player.send(mp.command(CMD_RESPAWN))
    ok = acc.response_body(player)[0] == 1
    return ok


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-scoring-")
    proc, output = acc.start_server(binary, port, data_dir, ["--scoring", "kill-target", "--time-limit", "7", "--kill-target", "4"])
    try:
        alice = mp.Player(port, "Alice")
        bob = mp.Player(port, "Bob")
        assert alice.flags & SCORING_MODES, "the server doesn't say it has scoring modes"

        print("The server's suggested rule")
        alice.drain()
        alice.send(mp.command(CMD_RULE_DEFAULTS))
        body = acc.response_body(alice)
        rule, minutes, target = body[0], *struct.unpack("<ii", body[1:9])
        assert (rule, minutes, target) == (2, 7, 4), "defaults were %r" % ((rule, minutes, target),)

        print("Kill target: first to 2 kills")
        create_game(alice, rule=2, minutes=7, target=2)
        time.sleep(0.5)
        description = join_only_game(bob)
        assert "first to 2 kills" in description, "the game list says: " + description
        start(alice)
        assert wait_for(bob, is_cmd(CMD_GAME_RULES)), "Bob wasn't told the rule"
        print("The host is shot down and comes back")
        shot_down(alice, bob)
        assert wait_for(bob, says("Bob has 1 kill of 2")), "Bob's kill wasn't announced"
        assert respawn(alice), "the host couldn't come back"
        assert wait_for(alice, is_cmd(CMD_START_GAME)), "the host wasn't started again"
        print("Bob is shot down twice; the second time he can't come back because Alice won")
        shot_down(bob, alice)
        assert respawn(bob), "Bob couldn't come back"
        bob.drain()
        alice.drain()
        shot_down(bob, alice)
        assert wait_for(alice, says("Alice wins with 2 kills")), "Alice's win wasn't announced"
        assert wait_for(alice, is_cmd(CMD_GAME_ENDED)), "the game didn't end"
        assert not respawn(bob), "Bob came back into a finished game"

        print("Last jet standing (no rule sent, like an older game)")
        time.sleep(1)
        create_game(bob)
        time.sleep(0.5)
        join_only_game(alice)
        start(bob)
        bob.drain()
        shot_down(alice, bob)
        assert wait_for(bob, says("Bob is the last jet standing and wins")), "the winner wasn't announced"
        assert not respawn(alice), "a pilot came back in a last jet standing game"

        print("Death match with four pilots: everyone sees and joins it, and the last jet standing wins")
        time.sleep(1)
        carol = mp.Player(port, "Carol")
        dave = mp.Player(port, "Dave")
        create_game(alice)
        time.sleep(0.5)
        for p in (bob, carol, dave):
            join_only_game(p)
            time.sleep(0.3)
        start(alice)
        shot_down(bob, alice)
        shot_down(carol, dave)
        alice.drain()
        shot_down(dave, alice)
        assert wait_for(alice, says("Alice is the last jet standing and wins")), "the four-pilot winner wasn't announced"
        assert wait_for(alice, is_cmd(CMD_GAME_ENDED)), "the four-pilot game didn't end"

        print("Timed: 1 minute")
        time.sleep(1)
        create_game(alice, rule=1, minutes=1, target=5)
        time.sleep(0.5)
        join_only_game(bob)
        start(alice)
        shot_down(bob, alice)
        assert respawn(bob), "Bob couldn't come back"
        alice.drain()
        assert wait_for(alice, says("Time's up! Alice wins with 1 kill"), timeout=75), "the timed game didn't end with a winner"
        print("PASS: death match scoring")
    finally:
        acc.stop(proc, output)


if __name__ == "__main__":
    main()
