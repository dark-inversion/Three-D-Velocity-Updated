#!/usr/bin/env python3
"""Co-op strike test for the TDV server binary.

The server lists its strike missions (the game's built-in ones plus those admins add). An admin adds a small mission,
hosts a co-op strike on it, and two pilots join. Everyone is sent the mission before their jet is made. When a game
says it destroyed an enemy, the first report counts and the other pilots' games are told, with who did it; a repeat
or a made-up enemy number is ignored. The host can leave without ending it. Once every enemy is destroyed everyone,
including a pilot who left, hears "Mission complete" with who destroyed what, and the win is in their stats.
A timed mission runs out of time on the server's own clock, a sunk carrier fails a defend mission, and a
strike with no pilots left fails. A pilot who is shot down stays to watch: they stop counting as a pilot, the others'
games drop their jet, and they hear the result; a spectator joining a strike under way is started at once and can ask how
it stands. Bots can't join, non-admins can't add missions, and the server window lists, adds
and removes missions. Any host can fly a mission of their own: the server checks it, sends it to everyone who
joins, and keeps it for that game only.
In a mission with respawns, a shot-down pilot is told how long to wait, is refused before that, and then comes back:
the others' games get their jet again. The strike waits while everyone is down and somebody can still come back, and
fails once nobody can. A game that doesn't know respawns is sent the mission without the setting. A mission can set its
own wait: games that know only respawns are sent it without that, but the server still uses it. The host can choose the
enemy skill for one game; games that don't know it are sent the mission without it.
Realistic choppers are classic for games that don't know them.
Missions with bombers, trucks or an enemy carrier are only for games that know them. The game that flies the allies says how an escort
mission's convoy did, and a pilot's hit on an enemy carrier is passed on to the others.
A mission's goal area is won by the pilots who have to be there, and its game over area loses it.
In a mission with allies, one pilot's game flies the allies and the enemy aircraft: the server believes only that one about
them, passes the squad leader's orders and news on, credits the kills, refuses games that don't know allies, and picks who
takes over when the host leaves or stops answering.
Pilots can join a strike under way if their game knows how: they are told the clock, what's destroyed and which allies are
lost, and started at once. The host can close a strike to new pilots; those who were in it at the start can still come back. With nobody
flying, it waits a while for a pilot whose connection dropped. One who lost their connection comes back the same way; one who was shot down needs a respawn.
Missions with must kill and don't kill targets are only for games that know them: once the must kill ones are gone it's won, and a
don't kill one destroyed by someone it applies to loses it.

Usage: server-coop-strike-test.py <path-to-TDVServer>
"""
import importlib.util
import os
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
spec = importlib.util.spec_from_file_location("console", os.path.join(HERE, "server-console-test.py"))
console = importlib.util.module_from_spec(spec)
spec.loader.exec_module(console)
spec = importlib.util.spec_from_file_location("race", os.path.join(HERE, "server-race-test.py"))
race = importlib.util.module_from_spec(spec)
spec.loader.exec_module(race)

s = mp.dotnet_string
Watcher = race.Watcher
CMD_CREATE_GAME, CMD_JOIN_GAME, CMD_SERVER_MESSAGE, CMD_REQUEST_GAME_LIST = 5, 6, 8, 12
CMD_GAME_ENDED, CMD_REQUEST_START, CMD_DISCONNECT_ME, CMD_CREATE_BOT = 16, 19, 10, 21
CMD_STRIKE_MISSIONS, CMD_STRIKE_MISSION, CMD_STRIKE_DESTROYED = 64, 65, 66
CMD_STRIKE_CARRIER_REACHED, CMD_ADD_STRIKE_MISSION, CMD_REMOVE_STRIKE_MISSION = 67, 68, 69
COOP_STRIKE = 13
COOP_FLAG = 1 << 21
CMD_START_GAME, CMD_FORCE_DISCONNECT, CMD_STRIKE_WATCH, CMD_STRIKE_PROGRESS = 2, 11, 70, 71
WATCH_FLAG = 1 << 25
CMD_DISTRIBUTE_TAG, CMD_STRIKE_RESPAWN = 1, 73
CMD_STRIKE_SQUAD, CMD_STRIKE_STANDING, CMD_STRIKE_AREA = 77, 78, 79
SQUAD_KILL, SQUAD_NEWS, SQUAD_ORDER, SQUAD_STATE, SQUAD_SECOND, SQUAD_FLYER, SQUAD_LEADER, SQUAD_PING = range(1, 9)
RESPAWN_FLAG = 1 << 30
HOLD = 5  # seconds, instead of 2 minutes; see StrikeReferee.HoldSeconds
RESPAWN_WAIT = 4  # seconds, instead of 3 minutes; see StrikeReferee.RespawnWaitSeconds

TEST_STRIKE = """name: Test Strike
difficulty: 1
goal: destroy
time limit: 0
success: Well flown.
sam: course 0, 5 miles, count 2, spread 1
tank: course 90, 6 miles, count 1, after 1
"""
QUICK_CLOCK = """name: Quick Clock
goal: destroy
time limit: 0.05
sam: course 0, 5 miles, count 3, spread 1
"""
BOBS_OWN = """name: Bobs Own
goal: destroy
time limit: 0
battleship: course 45, 8 miles, count 1
sam: course 0, 5 miles, count 1
"""
HOST_MISSIONS_FLAG = 1 << 28
COMEBACK = """name: Comeback
goal: destroy
time limit: 0
respawns: 1
sam: course 0, 5 miles, count 2
"""

NEW_JETS = """name: New Jets
goal: destroy
friendly fire: yes
fighter: course 0, 50 miles, count 2, jet su27
ally: course 0, 3 miles, count 2, jet f15
"""


SQUAD = """name: Squad
goal: destroy
time limit: 0
sam: course 0, 40 miles, count 2, spread 1
fighter: course 0, 50 miles, count 3, spread 1
ally: course 0, 3 miles, count 2
"""

ROTORS = COMEBACK.replace("Comeback", "Rotors").replace("respawns: 1\n", "") + "chopper: course 0, 30 miles, count 2, realistic\n"
ACES = COMEBACK.replace("Comeback", "Aces").replace("respawns: 1\n", "group 1: defensive\n") + "fighter: course 0, 30 miles, count 2, ace, group 1\n"
HARD_WORK = COMEBACK.replace("Comeback", "Hard Work").replace("respawns: 1\n", "enemy skill: easy\n")

HUNDRED = "name: Hundred\ngoal: destroy\ntime limit: 0\n" + "sam: course 0, 40 miles, count 10, spread 1\n" * 10

MARKED = """name: Marked
goal: destroy
time limit: 0
sam: course 0, 40 miles
radar: course 10, 40 miles, must kill
tower: course 20, 40 miles, count 2, don't kill
"""

AREAS = """name: Areas
goal: destroy
goal area: sector c4, everyone
game over area: sector a9, pilots
sam: course 0, 40 miles
"""

CONVOY = """name: Convoy
goal: escort
time limit: 0
enemy carrier: course 90, 60 miles, launches 2, every 1, planes 4, must kill
fighter: course 0, 50 miles
ally truck: course 0, 20 miles, count 2, spread 0.5, to sector a5
"""

QUICK_RETURN = COMEBACK.replace("Comeback", "Quick Return").replace("respawns: 1\n", "respawns: 1\nrespawn time: 12 seconds\n")

HOLD_THE_LINE = """name: Hold the Line
goal: defend
time limit: 10
carrier: course 0, 3 miles
tank: course 0, 20 miles, count 2, attacks
"""


def mission_list(player):
    body = race.ask(player, CMD_STRIKE_MISSIONS)
    count = struct.unpack("<h", body[:2])[0]
    pos, names = 2, []
    for _ in range(count):
        name, pos = mp.read_dotnet_string(body, pos)
        _, pos = mp.read_dotnet_string(body, pos)
        names.append(name)
    return names


def create(host, mission):
    host.drain()
    host.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s(mission)))
    w = Watcher(host)
    w.pump(1.5)
    return w


def join(player, spectator=False):
    body = race.ask(player, CMD_REQUEST_GAME_LIST)
    count = struct.unpack("<h", body[:2])[0]
    assert count >= 1, "the co-op strike isn't in the game list"
    game_id, pos = mp.read_dotnet_string(body, 2)
    description, pos = mp.read_dotnet_string(body, pos)
    game_type = struct.unpack("<i", body[pos:pos + 4])[0]
    player.drain()
    player.send(mp.command(CMD_JOIN_GAME, bytes([2]) + s(game_id) + struct.pack("<i", 1 if spectator else 0)))
    return description, game_type


def destroyed(watcher):
    out = []
    for f in watcher.commands(CMD_STRIKE_DESTROYED):
        index = struct.unpack("<h", f[2:4])[0]
        name, _ = mp.read_dotnet_string(f, 4)
        out.append((index, name))
    return out


def report(player, index):
    player.send(mp.command(CMD_STRIKE_DESTROYED, struct.pack("<h", index)))


def wait_for(watchers, test, seconds):
    deadline = time.time() + seconds
    while time.time() < deadline:
        for w in watchers:
            w.pump(0.1)
        if test():
            return True
    return False


def respawn_answers(watcher):
    return [struct.unpack("<Bii", f[2:11]) for f in watcher.commands(CMD_STRIKE_RESPAWN)]


def won(player):
    _, stats = acc.lines(player, 44, s(""))
    return int(next(line for line in stats if "matches won" in line).split()[0])


def respawns(bob, carol):
    print("Comeback: Carol's game knows respawns, Bob's doesn't")
    carol.send(mp.command(CMD_STRIKE_RESPAWN))
    time.sleep(0.5)
    carol.drain()
    carol.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Comeback") + s(COMEBACK)))
    c = Watcher(carol)
    c.pump(1.5)
    join(bob)
    b = Watcher(bob)
    b.pump(1.5)
    text, _ = mp.read_dotnet_string(c.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "respawns: 1" in text, text
    text, _ = mp.read_dotnet_string(b.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "name: Comeback" in text and "respawns" not in text, text
    assert race.ask(carol, CMD_REQUEST_START)[0] == 1

    print("Both are shot down: the strike waits for Carol, who is refused until the wait is over")
    b, c = Watcher(bob), Watcher(carol)
    bob.send(mp.command(CMD_STRIKE_WATCH))
    time.sleep(0.3)
    carol.send(mp.command(CMD_STRIKE_WATCH))
    assert wait_for([b, c], lambda: respawn_answers(c), 3), "Carol wasn't told when she can come back"
    status, seconds, left = respawn_answers(c)[0]
    assert status == 0 and 0 < seconds <= RESPAWN_WAIT and left == 1, (status, seconds, left)
    assert not respawn_answers(b), "a game that doesn't know respawns was sent one"
    carol.send(mp.command(CMD_STRIKE_RESPAWN))
    assert wait_for([b, c], lambda: len(respawn_answers(c)) == 2, 2) and respawn_answers(c)[1][0] == 0, respawn_answers(c)
    assert wait_for([b, c], lambda: any("goes on until someone respawns" in m for m in b.messages()), 2), b.messages()
    b.pump(RESPAWN_WAIT)
    assert not b.commands(CMD_GAME_ENDED), "the strike ended while Carol could still come back"

    print("Carol comes back: Bob's game gets her jet again")
    carol.send(mp.command(CMD_STRIKE_RESPAWN))
    assert wait_for([b, c], lambda: len(respawn_answers(c)) == 3, 3), respawn_answers(c)
    assert respawn_answers(c)[2][0] == 1 and respawn_answers(c)[2][2] == 0, respawn_answers(c)
    assert wait_for([b, c], lambda: any(mp.read_dotnet_string(f, 2)[0] == carol.tag for f in b.commands(CMD_DISTRIBUTE_TAG)), 3), \
        "Bob's game wasn't given Carol's new jet"
    carol.send(mp.frame(bytes([2]) + struct.pack("<I", 0)))  # nonsense from her doesn't end it either
    report(carol, 0)
    assert wait_for([b], lambda: destroyed(b) == [(0, "Carol")], 3), "her kill after coming back didn't count"

    print("Carol goes down again with no respawns left: the strike fails")
    carol.send(mp.command(CMD_STRIKE_WATCH))
    assert wait_for([b, c], lambda: any("no pilots are left" in m for m in c.messages()), 5), c.messages()
    assert respawn_answers(c)[-1][0] == 0 and respawn_answers(c)[-1][2] == 0, respawn_answers(c)
    assert wait_for([b, c], lambda: b.commands(CMD_GAME_ENDED) and c.commands(CMD_GAME_ENDED), 3)
    time.sleep(1.0)

    wins = won(carol)
    print("The last enemies fall while both are down and Carol could still come back: they win, and hear it")
    carol.drain()
    carol.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Comeback") + s(COMEBACK)))
    time.sleep(1.5)
    join(bob)
    time.sleep(1.0)
    assert race.ask(carol, CMD_REQUEST_START)[0] == 1
    b, c = Watcher(bob), Watcher(carol)
    carol.send(mp.command(CMD_STRIKE_WATCH))
    bob.send(mp.command(CMD_STRIKE_WATCH))
    report(carol, 0)  # missiles they fired before going down
    b.pump(0.5)
    assert not b.commands(CMD_GAME_ENDED), "the strike ended with an enemy left"
    report(bob, 1)
    assert wait_for([b, c], lambda: all(any(m.startswith("Mission complete") for m in w.messages())
                    and w.commands(CMD_GAME_ENDED) for w in (b, c)), 3), (b.messages(), c.messages())
    time.sleep(1.0)
    assert won(carol) == wins + 1, "the win isn't in Carol's stats"

    print("Quick Return: the mission's own respawn time. Carol's game knows only respawns, Bob's knows the time too")
    bob.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1])))
    time.sleep(0.5)
    carol.drain()
    carol.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Quick Return") + s(QUICK_RETURN)))
    c = Watcher(carol)
    c.pump(1.5)
    join(bob)
    b = Watcher(bob)
    b.pump(1.5)
    text, _ = mp.read_dotnet_string(c.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "respawns: 1" in text and "respawn time" not in text, text
    text, _ = mp.read_dotnet_string(b.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "respawns: 1" in text and "respawn time: 12 seconds" in text, text
    assert race.ask(carol, CMD_REQUEST_START)[0] == 1
    b, c = Watcher(bob), Watcher(carol)
    down = time.time()
    carol.send(mp.command(CMD_STRIKE_WATCH))
    assert wait_for([b, c], lambda: respawn_answers(c), 3) and RESPAWN_WAIT < respawn_answers(c)[0][1] <= 12, respawn_answers(c)
    wait_for([b, c], lambda: False, down + RESPAWN_WAIT + 2 - time.time())
    carol.send(mp.command(CMD_STRIKE_RESPAWN))
    assert wait_for([b, c], lambda: len(respawn_answers(c)) == 2, 2) and respawn_answers(c)[1][0] == 0, respawn_answers(c)
    wait_for([b, c], lambda: False, down + 12.5 - time.time())
    carol.send(mp.command(CMD_STRIKE_RESPAWN))
    assert wait_for([b, c], lambda: len(respawn_answers(c)) == 3, 3) and respawn_answers(c)[2][0] == 1, respawn_answers(c)
    report(bob, 0)
    report(bob, 1)
    assert wait_for([b, c], lambda: b.commands(CMD_GAME_ENDED) and c.commands(CMD_GAME_ENDED), 5), "the strike didn't end"
    time.sleep(1.0)

    print("New Jets: Bob's game knows enemy jets, Carol's doesn't. Neither knows allies, so nobody gets those")
    bob.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1])))
    time.sleep(0.5)
    bob.drain()
    bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("New Jets") + s(NEW_JETS)))
    b = Watcher(bob)
    b.pump(1.5)
    join(carol)
    c = Watcher(carol)
    c.pump(1.5)
    text, _ = mp.read_dotnet_string(b.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "count 2, jet su27" in text and "ally" not in text and "friendly" not in text, text
    text, _ = mp.read_dotnet_string(c.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "fighter: course 0, 50 miles, count 2" in text and "jet" not in text.split("fighter:")[1] and "ally" not in text, text
    assert race.ask(bob, CMD_REQUEST_START)[0] == 1
    b, c = Watcher(bob), Watcher(carol)
    report(bob, 0)
    report(carol, 1)
    assert wait_for([b, c], lambda: b.commands(CMD_GAME_ENDED) and c.commands(CMD_GAME_ENDED), 5), "the strike didn't end"
    time.sleep(1.0)
    enemy_skill(bob, carol)
    realistic_choppers(bob, carol)
    ranks_and_groups(bob, carol)
    big_missions(bob, carol)
    allied_squad(bob, carol)
    marked_targets(bob, carol)
    mission_areas(bob, carol)
    new_units(bob, carol)
    return partway(bob, carol)


def standing(watcher):
    """Milliseconds since the start, whether the carrier is sunk, the destroyed enemies and the lost allies."""
    body = watcher.commands(CMD_STRIKE_STANDING)[0][2:]
    ms, sunk, count = struct.unpack("<i?h", body[:7])
    gone = list(struct.unpack("<%dh" % count, body[7:7 + 2 * count]))
    return ms, sunk, gone, list(body[8 + 2 * count:8 + 2 * count + body[7 + 2 * count]])


def partway(bob, carol):
    """Returns Bob and Carol, who log on again in between."""
    print("Joining partway: Bob is flying the squad mission; Carol's game can't join one under way yet")
    bob.drain()
    mission = SQUAD.replace("time limit: 0", "respawns: 1")
    bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Squad") + s(mission)))
    b = Watcher(bob)
    b.pump(1.0)
    assert race.ask(bob, CMD_REQUEST_START)[0] == 1
    b = Watcher(bob)
    kill(bob, 1, "")
    kill(bob, 2, "+1")
    send_squad(bob, SQUAD_NEWS, bytes([2, 9]) + s(""))  # an ally is lost
    send_squad(bob, SQUAD_STATE, s("how they are"))
    time.sleep(0.5)
    description, _ = join(carol)
    assert "2 of 5 enemies destroyed: you can watch" in description, description
    c = Watcher(carol)
    assert wait_for([c], lambda: any("Update your game" in m for m in c.messages()), 3), c.messages()

    knows = mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0, 1, 1]))

    def join_flying(player):
        player.send(knows)
        time.sleep(0.3)
        text, _ = join(player)
        assert "you can join it, or watch" in text, text
        w = Watcher(player)
        assert wait_for([w, b], lambda: w.commands(CMD_START_GAME), 3), "she wasn't started"
        return w

    print("With an up to date game she joins, is told how it stands, and is started. Bob's game gets her jet")
    c = join_flying(carol)
    ms, sunk, gone, lost = standing(c)
    assert 0 < ms < 20000 and not sunk and gone == [1, 2] and lost == [2], (ms, sunk, gone, lost)
    assert strings(squad(c, SQUAD_STATE)[0], 1) == ["how they are"] and leaders(c)[1] == "Bob"
    assert "ally:" in mp.read_dotnet_string(c.commands(CMD_STRIKE_MISSION)[0], 2)[0]
    assert wait_for([b], lambda: any(mp.read_dotnet_string(f, 2)[0] == carol.tag for f in b.commands(CMD_DISTRIBUTE_TAG)), 3)
    kill(carol, 0, "x")
    assert wait_for([b], lambda: squad_kills(b) == [(0, carol.tag, "Carol")], 3), squad_kills(b)

    print("Her connection drops. She logs on again and is back, at no cost")
    port = carol.sock.getpeername()[1]
    carol.sock.close()
    assert wait_for([b], lambda: any("Carol" in m and "disconnected" in m for m in b.messages()), 5), b.messages()
    carol = mp.Player(port, "Carol", "carolpw12")
    c = join_flying(carol)
    assert standing(c)[2] == [0, 1, 2], standing(c)

    print("Shot down, she leaves to get round the wait: refused until it's over, and then it uses her respawn")
    carol.send(mp.command(CMD_STRIKE_WATCH))
    assert wait_for([c, b], lambda: respawn_answers(c), 3) and respawn_answers(c)[0][2] == 1, respawn_answers(c)
    carol.send(mp.command(CMD_DISCONNECT_ME))
    time.sleep(0.5)
    text, _ = join(carol)
    assert "you can watch" in text, text
    c = Watcher(carol)
    assert wait_for([c], lambda: any("You can fly in it again in" in m for m in c.messages()), 2), c.messages()
    time.sleep(RESPAWN_WAIT)
    c = join_flying(carol)
    carol.send(mp.command(CMD_STRIKE_WATCH))
    assert wait_for([c, b], lambda: respawn_answers(c), 3) and respawn_answers(c)[0][2] == 0, respawn_answers(c)
    carol.send(mp.command(CMD_DISCONNECT_ME))
    time.sleep(0.5)
    join(carol)
    c = Watcher(carol)
    assert wait_for([c], lambda: any("no respawns left" in m for m in c.messages()), 2), c.messages()

    print("Bob finishes the mission: Carol gets one win, though she joined four times")
    wins = won(carol)
    kill(bob, 3, "")
    kill(bob, 4, "")
    assert wait_for([b], lambda: b.commands(CMD_GAME_ENDED), 5), "the strike didn't end"
    time.sleep(1.0)
    assert won(carol) == wins + 1, "her win was counted %d times" % (won(carol) - wins)
    return closed_to_new_pilots(bob, carol)


def closed_to_new_pilots(bob, carol):
    """Returns Bob and Carol, who log on again in between."""
    knows = mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0, 1, 1]))
    port = carol.sock.getpeername()[1]
    dave = mp.Player(port, "Dave", "davepw123")
    dave.send(knows)

    def host(mission, is_open):
        bob.drain()
        bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Squad") + s(mission)
                            + bytes([0, is_open])))
        Watcher(bob).pump(1.0)

    def leave(player):
        player.send(mp.command(CMD_DISCONNECT_ME))
        time.sleep(0.5)

    print("Bob closes his mission to new pilots. Before it starts, Carol and Dave can join; Dave leaves again")
    host(SQUAD, 0)
    text, _ = join(dave)
    assert "Closed to new pilots once it starts" in text, text
    time.sleep(0.5)
    leave(dave)
    join(carol)
    time.sleep(0.5)
    assert race.ask(bob, CMD_REQUEST_START)[0] == 1
    b = Watcher(bob)
    text, _ = join(dave)
    assert "closed to new pilots: you can watch" in text, text
    d = Watcher(dave)
    assert wait_for([d], lambda: any("closed that mission to new pilots" in m for m in d.messages()), 3), d.messages()
    assert not d.commands(CMD_START_GAME)
    join(dave, spectator=True)
    d = Watcher(dave)
    assert wait_for([d], lambda: d.commands(CMD_START_GAME), 3), "he can't watch it"
    leave(dave)

    print("Carol was in it at the start, so she can come back after her connection drops")
    carol.sock.close()
    assert wait_for([b], lambda: any("Carol" in m and "disconnected" in m for m in b.messages()), 5), b.messages()
    carol = mp.Player(port, "Carol", "carolpw12")
    carol.send(knows)
    time.sleep(0.3)
    text, _ = join(carol)
    assert "you can join it, or watch" in text, text
    c = Watcher(carol)
    assert wait_for([c], lambda: c.commands(CMD_START_GAME), 3), "she wasn't let back in"
    leave(carol)
    leave(bob)

    print("Left open, Dave can join")
    time.sleep(1.0)
    host(SQUAD, 1)
    assert race.ask(bob, CMD_REQUEST_START)[0] == 1
    text, _ = join(dave)
    assert "you can join it, or watch" in text, text
    d = Watcher(dave)
    assert wait_for([d], lambda: d.commands(CMD_START_GAME), 3), "he wasn't let in"
    leave(dave)
    leave(bob)
    dave.sock.close()
    time.sleep(1.0)
    return nobody_flying(bob, carol)


def nobody_flying(bob, carol):
    """Returns Bob and Carol; Bob logs on again in between."""
    knows = mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0, 1, 1]))
    port = bob.sock.getpeername()[1]

    def host():
        bob.drain()
        bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Squad") + s(SQUAD)
                            + bytes([0, 1])))
        Watcher(bob).pump(1.0)
        assert race.ask(bob, CMD_REQUEST_START)[0] == 1

    def games():
        return struct.unpack("<h", race.ask(carol, CMD_REQUEST_GAME_LIST)[:2])[0]

    bob.send(knows)
    print("Bob flies alone and his game crashes: the mission waits, and he comes back to it, leading the squad again")
    host()
    kill(bob, 1, "")
    time.sleep(0.5)
    bob.sock.close()
    time.sleep(1.5)
    assert games() == 1, "the mission ended"
    bob = mp.Player(port, "Bob", "bobpw123")
    bob.send(knows)
    time.sleep(0.3)
    text, _ = join(bob)
    assert "with nobody flying right now: you can join it" in text, text
    b = Watcher(bob)
    assert wait_for([b], lambda: b.commands(CMD_START_GAME), 3), "he wasn't let back in"
    assert standing(b)[2] == [1] and leaders(b)[1] == "Bob", standing(b)
    time.sleep(HOLD + 1)
    assert games() == 1, "it ended although he's back"

    print("It crashes again and he stays away: the mission is lost, but not before the wait is over")
    bob.sock.close()
    time.sleep(HOLD - 2)
    assert games() == 1, "it didn't wait"
    time.sleep(3.5)
    assert games() == 0, "it's still going"

    print("When he leaves on purpose, it ends at once")
    bob = mp.Player(port, "Bob", "bobpw123")
    bob.send(knows)
    host()
    bob.send(mp.command(CMD_DISCONNECT_ME))
    time.sleep(1.0)
    assert games() == 0, "it's still going"
    return bob, carol


def enemy_skill(bob, carol):
    print("Enemy skill: Bob's game knows it, Carol's doesn't. Bob asks for hard enemies in a mission of the server's")
    bob.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1])))
    time.sleep(0.5)
    for mission, own, choice, expected in (("Test Strike", "", 3, "hard"), ("Test Strike", "", 0, None), ("Test Strike", "", 9, None),
                                           ("Hard Work", HARD_WORK, None, "easy")):
        bob.drain()
        bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s(mission) + s(own)
                            + (b"" if choice is None else bytes([choice]))))
        b = Watcher(bob)
        b.pump(1.5)
        description, _ = join(carol)
        c = Watcher(carol)
        c.pump(1.5)
        text, _ = mp.read_dotnet_string(b.commands(CMD_STRIKE_MISSION)[0], 2)
        if expected:
            assert "enemy skill: " + expected in text and "enemy skill " + expected in description, (text, description)
        else:  # the server's own mission wasn't changed by the last game, and a level it doesn't know is ignored
            assert "enemy skill" not in text and "enemy skill" not in description, (text, description)
        text, _ = mp.read_dotnet_string(c.commands(CMD_STRIKE_MISSION)[0], 2)
        assert "name: " + mission in text and "enemy skill" not in text, text
        carol.send(mp.command(CMD_DISCONNECT_ME))
        bob.send(mp.command(CMD_DISCONNECT_ME))
        time.sleep(1.0)


def realistic_choppers(bob, carol):
    print("Realistic choppers: Bob's game knows them, Carol's doesn't, so hers are classic")
    bob.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1])))
    time.sleep(0.5)
    bob.drain()
    bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Rotors") + s(ROTORS)))
    b = Watcher(bob)
    b.pump(1.5)
    join(carol)
    c = Watcher(carol)
    c.pump(1.5)
    text, _ = mp.read_dotnet_string(b.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "count 2, realistic" in text, text
    text, _ = mp.read_dotnet_string(c.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "chopper: course 0, 30 miles, count 2" in text and "realistic" not in text.split("chopper:")[1], text
    carol.send(mp.command(CMD_DISCONNECT_ME))
    bob.send(mp.command(CMD_DISCONNECT_ME))
    time.sleep(1.0)


def ranks_and_groups(bob, carol):
    print("Pilot ranks and groups: Bob's game knows them, Carol's doesn't, so hers has neither")
    bob.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1])))
    time.sleep(0.5)
    bob.drain()
    bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Aces") + s(ACES)))
    b = Watcher(bob)
    b.pump(1.5)
    join(carol)
    c = Watcher(carol)
    c.pump(1.5)
    text, _ = mp.read_dotnet_string(b.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "group 1: defensive" in text and "count 2, group 1, ace" in text, text
    text, _ = mp.read_dotnet_string(c.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "fighter: course 0, 30 miles, count 2" in text and "group" not in text and ", ace" not in text, text
    carol.send(mp.command(CMD_DISCONNECT_ME))
    bob.send(mp.command(CMD_DISCONNECT_ME))
    time.sleep(1.0)


def big_missions(bob, carol):
    print("100 objects: only games that know such missions can host or join one")

    def host():
        bob.drain()
        bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Hundred") + s(HUNDRED)))
        w = Watcher(bob)
        w.pump(1.5)
        return w

    b = host()
    assert any("more than 60 objects" in m for m in b.messages()) and not b.commands(CMD_STRIKE_MISSION), b.messages()
    bob.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0, 1])))
    time.sleep(0.5)
    b = host()
    text, _ = mp.read_dotnet_string(b.commands(CMD_STRIKE_MISSION)[0], 2)
    assert text.count("count 10") == 10, text
    for spectator in (False, True):
        join(carol, spectator)
        c = Watcher(carol)
        c.pump(1.5)
        assert any("more than 60 objects" in m for m in c.messages()) and not c.commands(CMD_STRIKE_MISSION), c.messages()
    carol.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 0, 0, 1])))
    time.sleep(0.5)
    join(carol)
    c = Watcher(carol)
    c.pump(1.5)
    text, _ = mp.read_dotnet_string(c.commands(CMD_STRIKE_MISSION)[0], 2)
    assert text.count("count 10") == 10, text
    assert race.ask(bob, CMD_REQUEST_START)[0] == 1
    b, c = Watcher(bob), Watcher(carol)
    for i in range(100):
        report((bob, carol)[i % 2], i)
        if i == 98:
            assert wait_for([b, c], lambda: len(destroyed(c)) + len(destroyed(b)) >= 99, 5)
            assert not b.commands(CMD_GAME_ENDED), "it ended with one enemy left"
    assert wait_for([b, c], lambda: b.commands(CMD_GAME_ENDED) and c.commands(CMD_GAME_ENDED), 5), "the strike didn't end"
    time.sleep(1.0)


def marked_targets(bob, carol):
    print("Must kill and don't kill: only games that know them can host or join such a mission")
    knows = mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0, 1, 1, 1]))

    def host(mission):
        bob.drain()
        bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Marked") + s(mission)))
        w = Watcher(bob)
        w.pump(1.0)
        return w

    def start(mission):
        host(mission)
        join(carol)
        c = Watcher(carol)
        assert wait_for([c], lambda: c.commands(CMD_STRIKE_MISSION), 3), "Carol wasn't sent the mission"
        assert race.ask(bob, CMD_REQUEST_START)[0] == 1
        return Watcher(bob), Watcher(carol)

    def ended(watchers, words):
        assert wait_for(watchers, lambda: all(w.commands(CMD_GAME_ENDED) and any(words in m for m in w.messages()) for w in watchers), 5), \
            [w.messages() for w in watchers]
        time.sleep(1.0)

    b = host(MARKED)
    assert any("must kill or don't kill" in m for m in b.messages()) and not b.commands(CMD_STRIKE_MISSION), b.messages()
    bob.send(knows)
    time.sleep(0.3)
    b = host(MARKED)
    text, _ = mp.read_dotnet_string(b.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "must kill" in text and "don't kill" in text, text
    join(carol)
    c = Watcher(carol)
    c.pump(1.0)
    assert any("must kill or don't kill" in m for m in c.messages()) and not c.commands(CMD_STRIKE_MISSION), c.messages()
    bob.send(mp.command(CMD_DISCONNECT_ME))
    time.sleep(1.0)
    carol.send(knows)

    def destroy(player, index, nobody=0):  # these missions say who did it
        player.send(mp.command(CMD_STRIKE_DESTROYED, struct.pack("<hB", index, nobody)))

    print("The don't kill tower crashes down by itself, which doesn't count; then the must kill radar wins it")
    b, c = start(MARKED)
    destroy(bob, 2, nobody=1)
    assert wait_for([c], lambda: destroyed(c) == [(2, "")], 3), destroyed(c)
    assert not wait_for([b, c], lambda: b.commands(CMD_GAME_ENDED), 1), "it ended"
    destroy(carol, 1)
    ended([b, c], "Mission complete")
    assert any("2 of 4 enemies, including 1 of 1 must kill target" in m for m in b.messages()), b.messages()

    print("Carol destroys the don't kill tower: the mission is lost, and both hear why")
    b, c = start(MARKED)
    destroy(carol, 2)
    ended([b, c], "Mission failed: Carol destroyed a guard tower marked don't kill.")

    print("With allies: one destroying it is all right when it only applies to pilots, and a pilot destroying it isn't")
    with_allies = MARKED.replace("goal: destroy\n", "goal: destroy\ndon't kill applies to: pilots\n") + "ally tank: course 0, 3 miles\n"
    b, c = start(with_allies)
    kill(carol, 2, "+101")
    assert wait_for([b], lambda: squad_kills(b) == [(2, "+101", "+101")], 3), squad_kills(b)
    assert not wait_for([b, c], lambda: b.commands(CMD_GAME_ENDED), 1), "it ended"
    kill(bob, 3, bob.tag)
    ended([b, c], "Mission failed: Bob destroyed a guard tower marked don't kill.")
    carol.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0, 1, 0, 0])))  # an older game again, for the next part
    time.sleep(0.3)


def mission_areas(bob, carol):
    print("Goal area and game over area: only games that know them can host or join such a mission")
    knows = mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0, 1, 1, 1, 1]))

    def host():
        bob.drain()
        bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Areas") + s(AREAS)))
        w = Watcher(bob)
        w.pump(1.0)
        return w

    def start():
        host()
        join(carol)
        c = Watcher(carol)
        assert wait_for([c], lambda: c.commands(CMD_STRIKE_MISSION), 3), "Carol wasn't sent the mission"
        assert race.ask(bob, CMD_REQUEST_START)[0] == 1
        return Watcher(bob), Watcher(carol)

    def goal(player, inside):
        player.send(mp.command(CMD_STRIKE_AREA, bytes([0, inside])))

    def ended(watchers, words):
        assert wait_for(watchers, lambda: all(w.commands(CMD_GAME_ENDED) and any(words in m for m in w.messages()) for w in watchers), 5), \
            [w.messages() for w in watchers]
        time.sleep(1.0)

    b = host()
    assert any("goal area or a game over area" in m for m in b.messages()) and not b.commands(CMD_STRIKE_MISSION), b.messages()
    bob.send(knows)
    time.sleep(0.3)
    b = host()
    text, _ = mp.read_dotnet_string(b.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "goal area: sector c4, everyone" in text and "game over area: sector a9, pilots" in text, text
    join(carol)
    c = Watcher(carol)
    c.pump(1.0)
    assert any("goal area or a game over area" in m for m in c.messages()) and not c.commands(CMD_STRIKE_MISSION), c.messages()
    bob.send(mp.command(CMD_DISCONNECT_ME))
    time.sleep(1.0)
    carol.send(knows)

    print("The target is destroyed, then both have to be in the goal area at once")
    b, c = start()
    report(bob, 0)
    goal(bob, 1)
    assert wait_for([b, c], lambda: any("Bob is in the goal area. 1 of 2 pilots are there." in m for m in c.messages()), 3), c.messages()
    goal(bob, 0)
    goal(carol, 1)
    assert not wait_for([b, c], lambda: b.commands(CMD_GAME_ENDED), 1), "it ended"
    goal(bob, 1)
    ended([b, c], "Mission complete")

    print("Carol waits there and is shot down: Bob alone is everyone still flying")
    b, c = start()
    report(bob, 0)
    goal(carol, 1)
    carol.send(mp.command(CMD_STRIKE_WATCH))
    assert not wait_for([b, c], lambda: b.commands(CMD_GAME_ENDED), 1), "it ended"
    goal(bob, 1)
    ended([b, c], "Mission complete")

    print("An enemy or an ally in the game over area doesn't matter in this mission, a pilot does")
    b, c = start()
    bob.send(mp.command(CMD_STRIKE_AREA, struct.pack("<BBh", 1, 2, 0)))
    bob.send(mp.command(CMD_STRIKE_AREA, struct.pack("<BBh", 1, 1, -1)))
    assert not wait_for([b, c], lambda: b.commands(CMD_GAME_ENDED), 1), "it ended"
    carol.send(mp.command(CMD_STRIKE_AREA, struct.pack("<BBh", 1, 0, -1)))
    ended([b, c], "Mission failed: Carol entered the game over area.")
    carol.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0, 1, 0, 0, 0])))  # an older game again, for the next part
    time.sleep(0.3)


def new_units(bob, carol):
    print("Bombers, trucks and enemy carriers: only games that know them can host or join such a mission")
    knows = mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0, 1, 1, 1, 1, 1]))

    def host():
        bob.drain()
        bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Convoy") + s(CONVOY)))
        w = Watcher(bob)
        w.pump(1.0)
        return w

    def start():
        host()
        join(carol)
        c = Watcher(carol)
        assert wait_for([c], lambda: c.commands(CMD_STRIKE_MISSION), 3), "Carol wasn't sent the mission"
        assert race.ask(bob, CMD_REQUEST_START)[0] == 1
        return Watcher(bob), Watcher(carol)

    def convoy(player, there):
        player.send(mp.command(CMD_STRIKE_AREA, bytes([2, there])))

    def ended(watchers, words):
        assert wait_for(watchers, lambda: all(w.commands(CMD_GAME_ENDED) and any(words in m for m in w.messages()) for w in watchers), 5), \
            [w.messages() for w in watchers]
        time.sleep(1.0)

    for player in (bob, carol):
        player.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0, 1, 1, 1, 1])))
    time.sleep(0.3)
    b = host()
    assert any("bombers, trucks or an enemy carrier" in m for m in b.messages()) and not b.commands(CMD_STRIKE_MISSION), b.messages()
    bob.send(knows)
    time.sleep(0.3)
    b = host()
    text, _ = mp.read_dotnet_string(b.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "goal: escort" in text and "ally truck:" in text and "enemy carrier:" in text, text
    join(carol)
    c = Watcher(carol)
    c.pump(1.0)
    assert any("bombers, trucks or an enemy carrier" in m for m in c.messages()) and not c.commands(CMD_STRIKE_MISSION), c.messages()
    bob.send(mp.command(CMD_DISCONNECT_ME))
    time.sleep(1.0)
    carol.send(knows)

    print("A hit on the enemy carrier is passed on; only Bob's game says how the convoy did, and it and the carrier win it")
    b, c = start()
    carol.send(mp.command(CMD_STRIKE_AREA, struct.pack("<Bhh", 3, 0, 250)))
    carol.send(mp.command(CMD_STRIKE_AREA, struct.pack("<Bhh", 3, 1, 250)))  # a fighter isn't a carrier
    carol.send(mp.command(CMD_STRIKE_AREA, struct.pack("<Bhh", 3, 0, -5)))
    convoy(carol, 0)  # her game doesn't fly the allies
    assert not wait_for([b, c], lambda: b.commands(CMD_GAME_ENDED), 1), "it ended"
    assert [f[2:] for f in b.commands(CMD_STRIKE_AREA)] == [struct.pack("<Bhh", 3, 0, 250)], b.commands(CMD_STRIKE_AREA)
    assert not c.commands(CMD_STRIKE_AREA), "Carol's game heard its own hit"
    convoy(bob, 1)
    assert not wait_for([b, c], lambda: b.commands(CMD_GAME_ENDED), 1), "it ended"
    send_squad(carol, SQUAD_KILL, struct.pack("<h", 0) + s(""))
    send_squad(carol, SQUAD_KILL, struct.pack("<h", 0) + s(carol.tag))
    ended([b, c], "Mission complete")

    print("Every truck is lost")
    b, c = start()
    convoy(bob, 0)
    ended([b, c], "Mission failed: the convoy was destroyed.")
    carol.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0, 1, 0, 0, 0, 0])))  # an older game again, for the next part
    time.sleep(0.3)


def squad(watcher, what):
    return [f[3:] for f in watcher.commands(CMD_STRIKE_SQUAD) if f[2] == what]


def strings(body, count, pos=0):
    out = []
    for _ in range(count):
        text, pos = mp.read_dotnet_string(body, pos)
        out.append(text)
    return out


def leaders(watcher):
    """Whose game flies the aircraft (tag), then the leader's and the second's names, as last told."""
    flyer, leader = squad(watcher, SQUAD_FLYER), squad(watcher, SQUAD_LEADER)
    assert flyer and leader, "nobody was told who flies the allies and who leads"
    tags = strings(leader[-1], 4)
    return strings(flyer[-1], 1)[0], tags[1], tags[3], tags[0]


def squad_kills(watcher):
    return [(struct.unpack("<h", f[:2])[0],) + tuple(strings(f, 2, 2)) for f in squad(watcher, SQUAD_KILL)]


def send_squad(player, what, body):
    player.send(mp.command(CMD_STRIKE_SQUAD, bytes([what]) + body))


def kill(player, enemy, by):
    send_squad(player, SQUAD_KILL, struct.pack("<h", enemy) + s(by))


def answer_pings(*watchers):
    """Answers every ping these games haven't answered yet, as real games do."""
    for w in watchers:
        done = getattr(w, "answered", 0)
        pings = squad(w, SQUAD_PING)
        for body in pings[done:]:
            send_squad(w.player, SQUAD_PING, body[:4])
        w.answered = len(pings)


def host_squad(bob, carol, phone=False):
    bob.drain()
    bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Squad") + s(SQUAD)))
    b = Watcher(bob)
    b.pump(1.5)
    join(carol)
    c = Watcher(carol)
    c.pump(1.5)
    return b, c


def allied_squad(bob, carol):
    print("Allies: Bob's game knows them, Carol's doesn't, so she's told to update")
    bob.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0])))
    time.sleep(0.5)
    b, c = host_squad(bob, carol)
    text, _ = mp.read_dotnet_string(b.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "ally: course 0, 3 miles, count 2" in text, text
    assert any("Update your game" in m for m in c.messages()) and not c.commands(CMD_STRIKE_MISSION), c.messages()

    print("With an up to date game she joins, and is told whose game flies the squad and who leads")
    carol.send(mp.command(CMD_STRIKE_RESPAWN, bytes([1, 1, 1, 1, 1, 1, 0])))
    time.sleep(0.5)
    join(carol)
    c = Watcher(carol)
    c.pump(1.5)
    b.pump(0.3)
    text, _ = mp.read_dotnet_string(c.commands(CMD_STRIKE_MISSION)[0], 2)
    assert "ally: course 0, 3 miles, count 2" in text, text
    bob_tag, leader, second, leader_tag = leaders(c)
    assert leader == "Bob" and second == "" and bob_tag == leader_tag, (leader, second)
    kill(bob, 2, "")
    assert race.ask(bob, CMD_REQUEST_START)[0] == 1
    b, c = Watcher(bob), Watcher(carol)
    carol_tag = None

    print("Orders come from the leader only, and news of the squad from the flyer's game only")
    send_squad(carol, SQUAD_ORDER, s("1;1,2;0;-1;0;0;0"))
    send_squad(carol, SQUAD_STATE, s("made up"))
    send_squad(carol, SQUAD_NEWS, bytes([1, 9]) + s(""))
    wait_for([b, c], lambda: False, 1)
    assert not any(squad(w, k) for w in (b, c) for k in (SQUAD_ORDER, SQUAD_STATE, SQUAD_NEWS))
    send_squad(bob, SQUAD_ORDER, s("1;1,2;0;-1;0;0;0"))
    send_squad(bob, SQUAD_STATE, s("states"))
    send_squad(bob, SQUAD_NEWS, bytes([2, 4]) + s(""))
    assert wait_for([b, c], lambda: squad(c, SQUAD_NEWS) and squad(b, SQUAD_ORDER), 3)
    assert strings(squad(c, SQUAD_ORDER)[0], 1) == ["1;1,2;0;-1;0;0;0"] == strings(squad(b, SQUAD_ORDER)[0], 1)
    assert strings(squad(c, SQUAD_STATE)[0], 1) == ["states"] and squad(c, SQUAD_NEWS)[0][:2] == bytes([2, 4])
    assert not squad(b, SQUAD_NEWS), "Bob's game heard its own news"

    print("Kills: the flyer's game says what happens to aircraft, each game what it hits on the ground")
    kill(carol, 3, "")       # an aircraft, which Carol's game doesn't fly
    kill(carol, 99, "")
    wait_for([b, c], lambda: False, 1)
    assert not squad_kills(b) and not squad_kills(c), "a kill before the start, by the wrong game or of nothing counted"
    kill(bob, 2, "+1")       # an ally
    kill(bob, 2, bob_tag)    # already gone
    kill(carol, 0, "x")      # a SAM site Carol hit; whatever her game says, it's hers
    assert wait_for([b, c], lambda: squad_kills(b) and squad_kills(c), 3)
    assert squad_kills(c) == [(2, "+1", "+1")], squad_kills(c)
    index, carol_tag, name = squad_kills(b)[0]
    assert len(squad_kills(b)) == 1 and index == 0 and name == "Carol", squad_kills(b)
    kill(bob, 3, carol_tag)  # Carol shot it down, as Bob's game saw
    assert wait_for([b, c], lambda: len(squad_kills(c)) == 2, 3) and squad_kills(c)[1] == (3, carol_tag, "Carol"), squad_kills(c)

    print("Bob makes Carol second in command, then his game stops answering: hers flies the squad, he still leads")
    send_squad(carol, SQUAD_SECOND, s(carol_tag))
    send_squad(bob, SQUAD_SECOND, s(carol_tag))
    assert wait_for([b, c], lambda: squad(c, SQUAD_LEADER), 3) and leaders(c)[1:3] == ("Bob", "Carol"), leaders(c)

    def handed_over():
        answer_pings(c)
        return leaders(c)[0] == carol_tag
    assert wait_for([b, c], handed_over, 15), "the squad wasn't handed over"
    assert leaders(c)[1] == "Bob" and any("too slow" in m for m in b.messages()), (leaders(c), b.messages())
    kill(bob, 4, "")         # Bob's game doesn't fly it any more
    wait_for([b, c], lambda: False, 1)
    assert len(squad_kills(c)) == 2, squad_kills(c)

    print("Bob leaves; Carol leads, and finishes the mission")
    bob.send(mp.command(CMD_DISCONNECT_ME))
    assert wait_for([b, c], lambda: leaders(c)[1] == "Carol", 5), leaders(c)
    send_squad(carol, SQUAD_ORDER, s("4;1;0;-1;0;0;0"))
    assert wait_for([c], lambda: len(squad(c, SQUAD_ORDER)) == 2, 3)
    kill(carol, 4, "")
    kill(carol, 1, "")
    assert wait_for([b, c], lambda: c.commands(CMD_GAME_ENDED), 5), "the strike didn't end"
    assert any("Mission complete" in m for m in c.messages()), c.messages()
    time.sleep(1.0)


def main():
    os.environ["TDV_STRIKE_RESPAWN_WAIT"] = str(RESPAWN_WAIT)
    os.environ["TDV_STRIKE_HOLD"] = str(HOLD)
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-coop-")
    proc, output = acc.start_server(binary, port, data_dir)
    mp.Player(port, "Boss", "bosspw12").sock.close()
    time.sleep(0.5)
    acc.stop(proc, output)
    proc, output = acc.start_server(binary, port, data_dir)
    try:
        boss = mp.Player(port, "Boss", "bosspw12")
        bob = mp.Player(port, "Bob", "bobpw123")
        carol = mp.Player(port, "Carol", "carolpw12")
        assert boss.flags & COOP_FLAG, "the login doesn't say the server runs co-op strikes"

        print("The server has the built-in missions")
        names = mission_list(bob)
        assert "Coastal SAM sweep" in names and "Defend the carrier" in names, names

        print("Only admins add missions; a broken one is refused with the reason")
        ok, message = race.track_command(bob, CMD_ADD_STRIKE_MISSION, TEST_STRIKE)
        assert not ok and "admin" in message
        ok, message = race.track_command(boss, CMD_ADD_STRIKE_MISSION, "name: Empty\ngoal: destroy\n")
        assert not ok and "can't be used" in message, message
        for text in (TEST_STRIKE, QUICK_CLOCK, HOLD_THE_LINE):
            ok, _ = race.track_command(boss, CMD_ADD_STRIKE_MISSION, text)
            assert ok
        names = mission_list(bob)
        assert "Test Strike" in names and "Quick Clock" in names and "Hold the Line" in names, names
        assert os.path.exists(os.path.join(data_dir, "missions", "test-strike.tdvm")), "the added mission wasn't saved"
        ok, message = race.track_command(boss, CMD_REMOVE_STRIKE_MISSION, "Coastal SAM sweep")
        assert not ok and "built in" in message

        print("Boss hosts a co-op strike on Test Strike; Bob and Carol join")
        host = create(boss, "Test Strike")
        sent = host.commands(CMD_STRIKE_MISSION)
        assert sent, "the host wasn't sent the mission"
        text, _ = mp.read_dotnet_string(sent[0], 2)
        assert "name: Test Strike" in text and "tank:" in text, text
        description, game_type = join(bob)
        print("  " + description)
        assert game_type == COOP_STRIKE and "Co-op strike, Test Strike" in description, (game_type, description)
        join(carol)
        time.sleep(1.5)
        b, c = Watcher(bob), Watcher(carol)
        for w in (b, c):
            w.pump(0.3)
            assert w.commands(CMD_STRIKE_MISSION), w.player.name + " wasn't sent the mission"

        print("Bots can't fly strike missions")
        bob.send(mp.command(CMD_CREATE_BOT))
        assert wait_for([b], lambda: any("Bots can't" in m for m in b.messages()), 3), b.messages()

        print("A report before the start doesn't count")
        report(bob, 0)
        c.pump(0.5)
        assert not destroyed(c), destroyed(c)

        print("Boss starts the strike")
        body = race.ask(boss, CMD_REQUEST_START)
        assert body[0] == 1, "the host couldn't start the strike"

        print("Bob destroys enemy 0: the others are told; a repeat and a made-up number are ignored")
        report(bob, 0)
        assert wait_for([host, c], lambda: destroyed(host) and destroyed(c), 3), "nobody was told"
        assert destroyed(host) == [(0, "Bob")] and destroyed(c) == [(0, "Bob")], (destroyed(host), destroyed(c))
        report(carol, 0)
        report(carol, 99)
        report(carol, -1)
        b.pump(0.8)
        host.pump(0.2)
        assert not destroyed(b), "Bob heard about a repeat: %s" % destroyed(b)
        assert len(destroyed(host)) == 1, destroyed(host)

        print("The host leaves; the strike carries on")
        boss.send(mp.command(CMD_DISCONNECT_ME))
        b.pump(1.0)
        assert not b.commands(CMD_GAME_ENDED), "the strike ended when the host left"

        print("Carol and Bob destroy the rest (including the wave): mission complete for everyone")
        report(carol, 1)
        report(bob, 2)
        assert wait_for([b, c, host], lambda: b.commands(CMD_GAME_ENDED) and c.commands(CMD_GAME_ENDED), 5), "the strike didn't end"
        results = [m for m in c.messages() if m.startswith("Mission complete")]
        assert results, c.messages()
        print("  " + results[0])
        assert "Well flown." in results[0] and "3 of 3" in results[0] and "Bob 2" in results[0] and "Carol 1" in results[0], results[0]
        assert wait_for([host], lambda: any(m.startswith("Mission complete") for m in host.messages()), 3), \
            "the host who left didn't hear the result"

        print("Late packets from the ended strike don't knock anyone off the server")
        # A flight update and a strike kill that were on their way as the game ended reach the lobby instead. The
        # update's bytes include a 1 (the command marker), which the lobby used to read as a command and fail on.
        carol.send(mp.frame(bytes([0]) + struct.pack("<I", 40) + s(carol.tag) + bytes([1, 5, 9, 9, 1, 44]) + bytes(20)))
        report(carol, 2)
        carol.send(mp.command(CMD_STRIKE_WATCH))
        time.sleep(1.0)
        title, stats = acc.lines(carol, 44, s(""))
        assert stats and not carol.closed, "Carol was disconnected by late packets"

        print("Back in the lobby, Bob's stats count the win")
        time.sleep(0.5)
        title, stats = acc.lines(bob, 44, s(""))
        assert any("1" in line and "won" in line.lower() for line in stats), stats

        print("Quick Clock: the server's clock runs out")
        host = create(bob, "Quick Clock")
        body = race.ask(bob, CMD_REQUEST_START)
        assert body[0] == 1, "a pilot alone couldn't start a co-op strike"
        report(bob, 1)
        assert wait_for([host], lambda: any(m.startswith("Mission failed: time ran out") for m in host.messages()), 10), host.messages()
        print("  " + [m for m in host.messages() if m.startswith("Mission failed")][0])
        assert wait_for([host], lambda: host.commands(CMD_GAME_ENDED), 3)

        print("Hold the Line: a sunk carrier fails it")
        host = create(carol, "Hold the Line")
        race.ask(carol, CMD_REQUEST_START)
        carol.send(mp.command(CMD_STRIKE_CARRIER_REACHED))
        assert wait_for([host], lambda: any("the carrier was sunk" in m for m in host.messages()), 5), host.messages()

        print("A strike with no pilots left fails, and the pilot who left hears it")
        time.sleep(0.5)
        host = create(bob, "Test Strike")
        race.ask(bob, CMD_REQUEST_START)
        bob.send(mp.command(CMD_DISCONNECT_ME))
        assert wait_for([host], lambda: any("no pilots are left" in m for m in host.messages()), 5), host.messages()

        print("Carol is shot down and watches: the others' games drop her jet, the strike goes on")
        assert boss.flags & WATCH_FLAG, "the login doesn't say shot-down pilots can watch"
        time.sleep(0.5)
        host = create(bob, "Test Strike")
        join(carol)
        time.sleep(1.0)
        c = Watcher(carol)
        body = race.ask(bob, CMD_REQUEST_START)
        assert body[0] == 1
        carol.send(mp.command(CMD_STRIKE_WATCH))
        report(bob, 0)
        assert wait_for([host], lambda: any(mp.read_dotnet_string(f, 2)[0] == carol.tag for f in host.commands(CMD_FORCE_DISCONNECT)), 3), \
            "Bob's game wasn't told Carol's jet is gone"
        c.pump(0.5)
        assert not c.commands(CMD_GAME_ENDED), "the strike ended when Carol went down"
        assert destroyed(c) == [(0, "Bob")], "Carol, watching, didn't hear Bob's kill: %s" % destroyed(c)

        print("Boss joins as a spectator while it's under way: started at once, and told the clock and what's gone")
        join(boss, spectator=True)
        sp = Watcher(boss)
        assert wait_for([sp], lambda: sp.commands(CMD_STRIKE_MISSION) and sp.commands(CMD_START_GAME), 3), \
            "the late spectator wasn't sent the mission and the start"
        boss.send(mp.command(CMD_STRIKE_PROGRESS))
        assert wait_for([sp], lambda: sp.commands(CMD_STRIKE_PROGRESS), 3), "no answer to the progress request"
        f = sp.commands(CMD_STRIKE_PROGRESS)[0]
        elapsed, count = struct.unpack("<ih", f[2:8])
        gone = list(struct.unpack("<%dh" % count, f[8:8 + 2 * count]))
        print("  %d ms in, gone: %s" % (elapsed, gone))
        assert elapsed > 0 and gone == [0], (elapsed, gone)

        print("Bob finishes it: Carol (watching) and Boss (spectating) hear the result")
        report(bob, 1)
        report(bob, 2)
        assert wait_for([host, c, sp], lambda: any(m.startswith("Mission complete") for m in c.messages())
                        and any(m.startswith("Mission complete") for m in sp.messages()), 5), (c.messages(), sp.messages())
        assert wait_for([c], lambda: c.commands(CMD_GAME_ENDED), 3)

        print("Both pilots shot down and watching: no pilots are left, and both hear it")
        time.sleep(0.5)
        host = create(bob, "Test Strike")
        join(carol)
        time.sleep(1.0)
        c = Watcher(carol)
        race.ask(bob, CMD_REQUEST_START)
        carol.send(mp.command(CMD_STRIKE_WATCH))
        c.pump(0.5)
        assert not any("no pilots" in m for m in c.messages()), "it ended with Bob still flying"
        bob.send(mp.command(CMD_STRIKE_WATCH))
        assert wait_for([host, c], lambda: any("no pilots are left" in m for m in host.messages())
                        and any("no pilots are left" in m for m in c.messages()), 5), (host.messages(), c.messages())

        print("Bob (not an admin) hosts his own mission; Carol is sent it; the server doesn't keep it")
        time.sleep(1.5)
        assert bob.flags & HOST_MISSIONS_FLAG, "the server doesn't say hosts can send their own missions"
        bob.drain()
        bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("broken") + s("name: Broken\nsam: nonsense")))
        h = Watcher(bob)
        assert wait_for([h], lambda: any("wasn't created" in m and "can't be used" in m for m in h.messages())
                        and h.commands(CMD_GAME_ENDED), 3), "Bob wasn't told why his game wasn't created and sent back to the hangar"
        bob.drain()
        bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", COOP_STRIKE) + bytes([1]) + s("Bobs Own") + s(BOBS_OWN)))
        h = Watcher(bob)
        h.pump(1.5)
        sent = h.commands(CMD_STRIKE_MISSION)
        assert sent and "name: Bobs Own" in mp.read_dotnet_string(sent[0], 2)[0], "the host wasn't sent his own mission"
        description, _ = join(carol)
        assert "Bobs Own (the host's own mission)" in description, description
        c = Watcher(carol)
        assert wait_for([c], lambda: c.commands(CMD_STRIKE_MISSION), 3), "Carol wasn't sent Bob's mission"
        text, _ = mp.read_dotnet_string(c.commands(CMD_STRIKE_MISSION)[0], 2)
        assert "name: Bobs Own" in text and "battleship:" in text, text
        assert "Bobs Own" not in mission_list(boss), "the host's mission was added to the server's list"
        assert not os.path.exists(os.path.join(data_dir, "missions", "bobs-own.tdvm")), "the host's mission was saved"
        assert race.ask(bob, CMD_REQUEST_START)[0] == 1
        report(bob, 0)
        assert wait_for([c], lambda: any(i == 0 for i, _ in destroyed(c)), 3), "Carol didn't hear Bob's kill in his mission"
        bob.send(mp.command(CMD_STRIKE_WATCH))
        carol.send(mp.command(CMD_STRIKE_WATCH))
        assert wait_for([h], lambda: any("no pilots are left" in m for m in h.messages()), 5), h.messages()

        time.sleep(1.5)
        assert boss.flags & RESPAWN_FLAG, "the login doesn't say co-op strikes can have respawns"
        bob, carol = respawns(bob, carol)

        print("A death match under way: listed for watching, a pilot can't join, a spectator starts at once")
        time.sleep(1.5)  # everyone back in the lobby from the last strike
        bob.drain()
        bob.send(mp.command(CMD_CREATE_GAME, bytes([1]) + struct.pack("<i", 9) + bytes([1])))
        host = Watcher(bob)
        host.pump(1.0)
        join(carol)
        time.sleep(1.0)
        c = Watcher(carol)
        assert race.ask(bob, CMD_REQUEST_START)[0] == 1
        description, _ = join(boss)  # as a pilot: refused, with the reason
        assert "Under way" in description, description
        sp = Watcher(boss)
        assert wait_for([sp], lambda: any("under way" in m for m in sp.messages()), 3), sp.messages()
        join(boss, spectator=True)
        sp = Watcher(boss)
        assert wait_for([sp], lambda: sp.commands(CMD_START_GAME), 3), "the late spectator wasn't started"

        print("Carol is shot down: Bob is the last jet standing even with Boss watching")
        carol.send(mp.command(13))  # cmd_deleteFromGame, as a shot-down game sends
        assert wait_for([host, sp], lambda: any("last jet standing" in m for m in host.messages())
                        and sp.commands(CMD_GAME_ENDED), 5), (host.messages(), sp.messages())

        for p in (boss, bob, carol):
            p.sock.close()
        time.sleep(0.5)
        acc.stop(proc, output)

        print("The server window lists, adds and removes missions")
        path = os.path.join(tempfile.mkdtemp(prefix="tdv-coop-file-"), "window.tdvm")
        with open(path, "w") as f:
            f.write(TEST_STRIKE.replace("Test Strike", "Window Strike"))
        window = console.Server(binary, mp.free_port(), tempfile.mkdtemp(prefix="tdv-coop-window-"))
        window.type("addmission " + path, "Added Window Strike")
        window.type("missions", "Window Strike")
        window.type("removemission Window Strike", "Removed Window Strike")
        window.type("removemission Coastal SAM sweep", "built in")
        window.exit()
        print("Co-op strike test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
        time.sleep(0.2)
        print("".join(output))
        raise


if __name__ == "__main__":
    main()
