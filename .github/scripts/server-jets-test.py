#!/usr/bin/env python3
"""Jet types, unlocks and host jet rule test for the TDV server binary.

Games that know jet types send cmd_jetType (49) with the jet they'll fly. When players meet in a game, the server
tells each game that knows jet types which jet the others fly; games that never sent cmd_jetType (older games)
get nothing new. Unknown jet ids count as the original jet. The anti-cheat allows each jet's own missile load.
The X-29 needs 25 kills in the server's own stats (guests never get it); a locked pick flies the original jet.
A host can choose "same jet for everyone" (cmd_jets), which puts every player in the host's jet.
Missile guidance (cmd_missileGuidance, 72): the host's classic-flight choice goes to newer games joining the game.

Usage: server-jets-test.py <path-to-TDVServer>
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
spec = importlib.util.spec_from_file_location("ac", os.path.join(HERE, "server-anticheat-test.py"))
ac = importlib.util.module_from_spec(spec)
spec.loader.exec_module(ac)

CMD_JOIN_FFA = 9
CMD_JET_TYPE = 49
CMD_JETS = 50
CMD_CREATE_GAME, CMD_JOIN_GAME, CMD_GAME_LIST = 5, 6, 12
JETS_SET_RULE, JETS_UNLOCKED = 0, 1
ONE_ON_ONE = 9
JET_TYPES_FLAG = 65536
JET_UNLOCKS_FLAG = 4194304
ORIGINAL, F15, A10, GRIPEN, X29 = 0, 1, 3, 5, 6
CMD_MISSILE_GUIDANCE = 72
CMD_LIST_PLAYERS, CMD_SERVER_MESSAGE = 47, 8
MISSILE_GUIDANCE_FLAG = 1 << 26
s = mp.dotnet_string


def jets_heard(player, seconds=1.5):
    """Every cmd_jetType the player got: {tag: jet id}."""
    heard = {}
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) >= 2 and f[0] == 1 and f[1] == CMD_JET_TYPE:
            tag, pos = mp.read_dotnet_string(f, 2)
            heard[tag] = f[pos]
    return heard


def guidance_heard(player, seconds=1.5):
    """Every cmd_missileGuidance the player got, as a list of bools."""
    heard = []
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) >= 3 and f[0] == 1 and f[1] == CMD_MISSILE_GUIDANCE:
            heard.append(f[2] != 0)
    return heard


def heard_text(player, text, seconds=3):
    """True once the player gets a server message with this text."""
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) >= 2 and f[0] == 1 and f[1] == CMD_SERVER_MESSAGE and text in mp.read_dotnet_string(f, 2)[0]:
            return True
    return False


def pick(player, jet):
    player.send(mp.command(CMD_JET_TYPE, bytes([jet])))


def join(player):
    player.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0)))


def unlocked(player):
    player.drain()
    player.send(mp.command(CMD_JETS, bytes([JETS_UNLOCKED])))
    body = acc.response_body(player)
    return list(body[1:1 + body[0]])


def set_kills(data_dir, name, kills):
    import json
    path = os.path.join(data_dir, "players.json")
    players = json.load(open(path, encoding="utf-8"))
    for p in players:
        if p["Name"] == name:
            p["Kills"] = kills
    json.dump(players, open(path, "w", encoding="utf-8"))


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-jets-")
    proc, output = acc.start_server(binary, port, data_dir)
    try:
        alice = mp.Player(port, "Alice", "alicepw1")
        assert alice.flags & JET_TYPES_FLAG, "the server doesn't say it passes on jet types"
        pick(alice, A10)
        join(alice)
        time.sleep(1)
        alice.drain()

        print("A newer game hears which jet the others fly, both ways")
        carol = mp.Player(port, "Carol", "carolpw1")
        pick(carol, F15)
        join(carol)
        carol_heard = jets_heard(carol)
        assert carol_heard.get(alice.tag) == A10, "Carol wasn't told Alice flies the A-10: %r" % carol_heard
        alice_heard = jets_heard(alice)
        assert alice_heard.get(carol.tag) == F15, "Alice wasn't told Carol flies the F-15: %r" % alice_heard

        print("An older game gets nothing new, and counts as the original jet to the others")
        bob = mp.Player(port, "Bob", "bobpw123")
        join(bob)
        assert not jets_heard(bob), "an older game was sent cmd_jetType"
        assert jets_heard(alice, 1).get(bob.tag) == ORIGINAL, "Bob (older game) didn't count as the original jet"

        print("An unknown jet id counts as the original jet")
        dave = mp.Player(port, "Dave", "davepw12")
        pick(dave, 200)
        join(dave)
        assert jets_heard(alice).get(dave.tag) == ORIGINAL, "an unknown jet id was passed on"

        print("The anti-cheat allows each jet's own missile load")
        carol.send(ac.update(carol.tag, x=10, y=10, z=10000, speed=600, lock=alice.tag, fire=[ac.MISSILE] * 10))
        assert not ac.logged(output, "Carol fired weapon"), "the F-15's 10 missiles were reported"
        alice.send(ac.update(alice.tag, x=12, y=12, z=9000, speed=400, lock=carol.tag, fire=[ac.MISSILE] * 16))
        assert not ac.logged(output, "Alice fired weapon"), "the A-10's 16 missiles were reported"
        alice.send(ac.update(alice.tag, x=12, y=12, z=9000, speed=400, lock=carol.tag, fire=[ac.MISSILE]))
        assert ac.logged(output, "Alice fired weapon 1 17 times"), "a 17th missile from an A-10 wasn't reported"

        print("The X-29 is locked for a new account and a guest, and picking it anyway flies the original jet")
        assert alice.flags & JET_UNLOCKS_FLAG, "the server doesn't say it checks jet unlocks"
        erin = mp.Player(port, "Erin", "erinpw12")
        assert unlocked(erin) == [0, 1, 2, 3, 4, 5], unlocked(erin)
        guest = mp.Player(port, "Guesty", "")
        assert X29 not in unlocked(guest), "a guest has the X-29"
        pick(erin, X29)
        join(erin)
        assert jets_heard(erin).get(erin.tag) == ORIGINAL, "Erin's game wasn't told she flies the original jet"
        assert jets_heard(alice, 1).get(erin.tag) == ORIGINAL, "a locked X-29 was passed on"

        for p in (alice, bob, carol, dave, erin, guest):
            p.sock.close()
        time.sleep(0.5)
        acc.stop(proc, output)

        print("25 kills in the server's stats unlock the X-29 there")
        set_kills(data_dir, "Erin", 25)
        proc, output = acc.start_server(binary, port, data_dir)
        erin = mp.Player(port, "Erin", "erinpw12")
        assert X29 in unlocked(erin), "25 kills didn't unlock the X-29"
        alice = mp.Player(port, "Alice", "alicepw1")
        pick(alice, A10)
        join(alice)
        time.sleep(1)
        alice.drain()
        pick(erin, X29)
        join(erin)
        assert jets_heard(erin).get(erin.tag) == X29, "Erin's game wasn't told she flies the X-29"
        assert jets_heard(alice, 1).get(erin.tag) == X29, "Alice wasn't told Erin flies the X-29"

        print("Same jet for everyone: a host's rule puts every player in the host's jet")
        frank = mp.Player(port, "Frank", "frankpw1")
        pick(frank, F15)
        frank.send(mp.command(CMD_JETS, bytes([JETS_SET_RULE, 1])))
        frank.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", ONE_ON_ONE) + bytes([1])))
        assert jets_heard(frank).get(frank.tag) == F15, "the host wasn't told he flies his own jet"
        gina = mp.Player(port, "Gina", "ginapw12")
        pick(gina, GRIPEN)
        gina.drain()
        gina.send(mp.command(CMD_GAME_LIST))
        body = acc.response_body(gina)
        count = struct.unpack("<h", body[:2])[0]
        assert count == 1, "game list: %r" % body
        game_id, pos = mp.read_dotnet_string(body, 2)
        desc, pos = mp.read_dotnet_string(body, pos)
        assert "Everyone flies the F-15 Eagle" in desc, desc
        assert "Frank in the" not in desc, "the jet everyone flies was said again with the name: " + desc
        gina.send(mp.command(CMD_JOIN_GAME, bytes([2]) + s(game_id) + struct.pack("<i", 0)))
        heard = jets_heard(gina, 2)
        assert heard.get(gina.tag) == F15, "Gina wasn't put in the host's F-15: %r" % heard
        assert heard.get(frank.tag) == F15, "Gina wasn't told the host flies the F-15: %r" % heard
        assert heard_text(frank, "Gina has joined this game in the F-15."), "the join message has no jet"

        print("Any jet (the rule is used once): the next game lets players fly their own")
        frank2 = mp.Player(port, "Hank", "hankpw12")
        pick(frank2, A10)
        frank2.send(mp.command(CMD_JETS, bytes([JETS_SET_RULE, 0])))
        frank2.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", ONE_ON_ONE) + bytes([1])))
        assert jets_heard(frank2).get(frank2.tag) == A10, "with any jet, the host didn't fly his own"

        print("Names come with their jets: the game list and the player list")
        ivy = mp.Player(port, "Ivy", "ivypw123")
        pick(ivy, GRIPEN)
        time.sleep(0.5)
        ivy.drain()
        ivy.send(mp.command(CMD_LIST_PLAYERS))
        body = acc.response_body(ivy)
        where, pos = {}, 2
        for _ in range(struct.unpack("<h", body[:2])[0]):
            _, pos = mp.read_dotnet_string(body, pos)
            name, pos = mp.read_dotnet_string(body, pos)
            where[name], pos = mp.read_dotnet_string(body, pos + 1)
        assert where["Ivy"] == "in the hangar, Gripen selected", where
        assert where["Hank"] == "in a death match, flying the A-10", where
        assert where["Frank"] == "in a death match, flying the F-15", where
        ivy.send(mp.command(CMD_GAME_LIST))
        body = acc.response_body(ivy)
        pos, hanks = 2, None
        for _ in range(struct.unpack("<h", body[:2])[0]):
            game_id, pos = mp.read_dotnet_string(body, pos)
            desc, pos = mp.read_dotnet_string(body, pos)
            if "Hank in the A-10" in desc:
                hanks = game_id
            pos += 4  # the game's type
        assert hanks, "Hank's jet isn't in the game list"

        print("Missile guidance: the host's choice goes to newer games in the game, older games get nothing new")
        assert frank.flags & MISSILE_GUIDANCE_FLAG, "the server doesn't say it knows missile guidance"
        ivy.drain()
        ivy.send(mp.command(CMD_MISSILE_GUIDANCE, bytes([1])))
        ivy.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", ONE_ON_ONE) + bytes([0])))
        assert guidance_heard(ivy) == [True], "the host wasn't told the game has heat-seeking missiles"
        jack = mp.Player(port, "Jack", "jackpw12")
        jack.send(mp.command(CMD_MISSILE_GUIDANCE, bytes([0])))  # his own choice doesn't matter in Ivy's game
        jack.drain()
        jack.send(mp.command(CMD_GAME_LIST))
        body = acc.response_body(jack)
        count = struct.unpack("<h", body[:2])[0]
        found = None
        pos = 2
        for _ in range(count):
            gid, pos = mp.read_dotnet_string(body, pos)
            desc, pos = mp.read_dotnet_string(body, pos)
            pos += 4  # the game's type
            if "Ivy" in desc:
                found = (gid, desc)
        assert found and "heat-seeking missiles" in found[1], "game list: %r" % body
        jack.send(mp.command(CMD_JOIN_GAME, bytes([2]) + s(found[0]) + struct.pack("<i", 0)))
        assert guidance_heard(jack, 2) == [True], "a joining newer game wasn't told the host's missile guidance"
        kim = mp.Player(port, "Kimguest", "")  # a guest on an older game: never sends cmd_missileGuidance
        kim.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", ONE_ON_ONE) + bytes([0])))
        assert guidance_heard(kim) == [], "an older game was sent cmd_missileGuidance"

        for p in (alice, erin, frank, gina, frank2, ivy, jack, kim):
            p.sock.close()
        time.sleep(0.5)
        acc.stop(proc, output)
        print("Jet types test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
        time.sleep(0.2)
        print("".join(output))
        raise


if __name__ == "__main__":
    main()
