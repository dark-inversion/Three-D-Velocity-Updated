#!/usr/bin/env python3
"""Team death and host test for the TDV server binary.

  * a third team can join a team death without ending it, and one team going down doesn't end it either,
  * the host shot down doesn't end a team death or a death match, and the server says and records who won,
  * pilots shot down earlier hear the result, and everyone can use the hangar again afterwards,
  * a team death with a pilot who quits still ends without a winner,
  * only the host can start a game,
  * joining just as the host backs out never leaves the joiner stuck.

Usage: server-teamdeath-test.py <path-to-TDVServer>
"""
import importlib.util
import json
import os
import random
import struct
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("scoring", os.path.join(HERE, "server-scoring-test.py"))
sc = importlib.util.module_from_spec(spec)
spec.loader.exec_module(sc)
acc, mp, s = sc.acc, sc.mp, sc.s

CMD_DISCONNECT_ME = 10
CMD_WHOIS = 15
TEAM_DEATH = 10
TEAM_DEATH_RESULTS = 1 << 29
BLUE, GREEN, RED = 0, 1, 2


def create_team_game(host, color):
    host.drain()
    host.send(mp.command(sc.CMD_CREATE_GAME, bytes([2]) + struct.pack("<ii", TEAM_DEATH, color) + b"\1"))
    assert sc.wait_for(host, sc.is_cmd(sc.CMD_REQUEST_CREATE)), "the host wasn't put in the game"
    time.sleep(0.3)


def join_team(player, color):
    player.drain()
    player.send(mp.command(sc.CMD_REQUEST_GAME_LIST))
    body = acc.response_body(player)
    assert struct.unpack("<h", body[:2])[0] == 1, "expected one open game"
    game_id, _ = mp.read_dotnet_string(body, 2)
    player.send(mp.command(sc.CMD_JOIN_GAME, bytes([3]) + s(game_id) + struct.pack("<ii", color, 0)))
    assert acc.response_body(player)[0] == 1, "couldn't join the team death"
    assert sc.wait_for(player, sc.is_cmd(sc.CMD_REQUEST_CREATE)), "the joiner wasn't put in the game"
    time.sleep(0.3)


def in_hangar(player):
    """True if the lobby answers this player (only the lobby answers a game list request)."""
    player.drain()
    player.send(mp.command(sc.CMD_REQUEST_GAME_LIST))
    return player.wait_for_response(4) is not None


def ended(player, timeout=3):
    return sc.wait_for(player, sc.is_cmd(sc.CMD_GAME_ENDED), timeout) is not None


def wins(data_dir, name):
    with open(os.path.join(data_dir, "players.json"), encoding="utf-8") as f:
        text = f.read()

    def find(o):
        if isinstance(o, dict):
            low = {k.lower(): v for k, v in o.items()}
            if "matcheswon" in low and name in low.values():
                return low["matcheswon"], low["matcheslost"]
            o = list(o.values())
        if isinstance(o, list):
            for v in o:
                r = find(v)
                if r is not None:
                    return r
        return None
    return find(json.loads(text))


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-teamdeath-")
    proc, output = acc.start_server(binary, port, data_dir, [])
    try:
        ann, bea, cat, dov = players = [mp.Player(port, n, n.lower() + "pw1234") for n in ("Ann", "Bea", "Cat", "Dov")]
        assert ann.flags & TEAM_DEATH_RESULTS, "the server doesn't say it ends team deaths"

        print("Three teams, the host shot down first")
        create_team_game(ann, BLUE)
        join_team(bea, GREEN)
        ann.drain()
        join_team(cat, RED)
        join_team(dov, RED)
        assert not ended(ann, 1), "the game ended when a third team joined"
        print("Only the host can start it")
        bea.drain()
        bea.send(mp.command(sc.CMD_REQUEST_START_GAME))
        assert acc.response_body(bea)[0] == 0, "a player who isn't the host started the game"
        sc.start(ann)
        for p in (bea, cat, dov):
            p.drain()
        sc.shot_down(ann, bea)
        assert not ended(bea, 1), "the game ended when the host was shot down"
        assert in_hangar(ann), "the host didn't get back to the hangar"
        sc.shot_down(cat, bea)
        assert not ended(bea, 1), "the game ended with two teams left"
        ann.drain()
        cat.drain()
        bea.drain()
        sc.shot_down(bea, dov)
        won = sc.says("The red team has won this team death match")
        assert sc.wait_for(dov, won), "the winner wasn't told"
        assert ended(dov), "the game didn't end for the winner"
        assert sc.wait_for(ann, won) and sc.wait_for(cat, won), "pilots shot down earlier weren't told who won"
        time.sleep(0.5)
        assert all(in_hangar(p) for p in players), "someone was left stuck"

        print("Two teams: decided by the kill report, even if the winner's game leaves first")
        create_team_game(ann, BLUE)
        join_team(bea, GREEN)
        sc.start(ann)
        bea.send(mp.command(sc.CMD_UPDATE_POINTS, s(ann.tag)))
        time.sleep(0.3)
        ann.send(mp.command(sc.CMD_DELETE_FROM_GAME))
        assert sc.wait_for(bea, sc.says("The blue team has won"), 10), "the wrong team or nobody won"
        time.sleep(0.5)
        assert in_hangar(ann) and in_hangar(bea), "someone was left stuck"

        print("A pilot who quits ends a team death with no winner")
        create_team_game(ann, BLUE)
        join_team(bea, GREEN)
        sc.start(ann)
        ann.drain()
        bea.send(mp.command(CMD_DISCONNECT_ME))
        assert sc.wait_for(ann, sc.says("The game has ended")), "the game didn't end"
        time.sleep(0.5)

        print("Death match: the host shot down first, the others fight on")
        sc.create_game(ann)
        time.sleep(0.3)
        sc.join_only_game(bea)
        sc.join_only_game(cat)
        bea.drain()
        bea.send(mp.command(sc.CMD_REQUEST_START_GAME))
        assert acc.response_body(bea)[0] == 0, "a player who isn't the host started the death match"
        sc.start(ann)
        bea.drain()
        sc.shot_down(ann, bea)
        assert not ended(bea, 1), "the death match ended when the host was shot down"
        sc.shot_down(cat, bea)
        assert sc.wait_for(bea, sc.says("Bea is the last jet standing and wins")), "the winner wasn't announced"
        time.sleep(0.5)
        assert all(in_hangar(p) for p in players), "someone was left stuck"

        print("Joining as the host backs out")
        rng = random.Random(1)
        late = 0
        for _ in range(60):
            sc.create_game(ann)
            time.sleep(0.05)
            bea.drain()
            bea.send(mp.command(sc.CMD_REQUEST_GAME_LIST))
            body = acc.response_body(bea)
            if struct.unpack("<h", body[:2])[0] == 0:
                ann.send(mp.command(sc.CMD_DELETE_FROM_GAME))
                time.sleep(0.1)
                continue
            game_id, _ = mp.read_dotnet_string(body, 2)
            ann.send(mp.command(sc.CMD_DELETE_FROM_GAME))
            time.sleep(rng.random() * 0.025)
            bea.send(mp.command(sc.CMD_JOIN_GAME, bytes([2]) + s(game_id) + struct.pack("<i", 0)))
            if acc.response_body(bea)[0] == 1:
                late += 1
                assert ended(bea), "joined a game that was ending and was never told it ended"
                time.sleep(0.1)
            assert in_hangar(bea), "the joiner was left stuck"
            time.sleep(0.05)
        print("  %d joins were accepted as the host left" % late)

        deadline = time.time() + 40
        while time.time() < deadline and wins(data_dir, "Dov") != (1, 0):
            time.sleep(1)
        print("Saved wins and losses: Dov %s, Cat %s" % (wins(data_dir, "Dov"), wins(data_dir, "Cat")))
        assert wins(data_dir, "Dov") == (1, 0), "the winner's team win wasn't saved"
        assert wins(data_dir, "Cat")[0] == 1, "a winning pilot who was shot down didn't get the win"
        print("PASS: team death and hosts")
    finally:
        acc.stop(proc, output)


if __name__ == "__main__":
    main()
