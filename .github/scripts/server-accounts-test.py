#!/usr/bin/env python3
"""Accounts, stats, leaderboards and admin tools test for the TDV server binary.

Registers players with passwords, checks wrong and missing passwords are refused, records a kill in the
free-for-all, reads stats and leaderboards (in the lobby and in a game), and has an admin kick, ban and unban.
Then restarts the server to check stats and accounts were saved, resets a password from the command line (a
one-time code) and changes it from the game. Last, changes call signs, which keeps the account and its rights, and
checks that games are told which account a player is on, for mutes.

Usage: server-accounts-test.py <path-to-TDVServer>
"""
import importlib.util
import json
import re
import os
import queue
import socket
import struct
import subprocess
import sys
import tempfile
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("mp", os.path.join(HERE, "server-multiplayer-test.py"))
mp = importlib.util.module_from_spec(spec)
spec.loader.exec_module(mp)

CMD_CHAT = 7
CMD_JOIN_FFA = 9
CMD_UPDATE_POINTS = 17
CMD_NEWVAL = 20
CMD_GET_LEADERBOARDS = 42
CMD_GET_LEADERBOARD = 43
CMD_GET_PLAYER_STATS = 44
CMD_ADMIN = 45
CMD_CHANGE_PASSWORD = 46
CMD_CHANGE_CALL_SIGN = 75
CMD_PLAYER_IDS = 76

GUEST, ACCOUNT_NOTE, ADMIN, STATS = 1024, 2048, 4096, 8192
REFUSED = 512

ADMIN_LIST_PLAYERS, ADMIN_KICK, ADMIN_BAN, ADMIN_LIST_BANS, ADMIN_UNBAN, ADMIN_ANNOUNCE = 0, 1, 2, 3, 4, 5

s = mp.dotnet_string


def response_body(player, timeout=10):
    f = player.wait_for_response(timeout)
    assert f is not None, "%s got no response" % player.name
    # [1, cmd_resp, int length, payload]
    return f[6:]


def read_strings(buf, pos, count):
    out = []
    for _ in range(count):
        text, pos = mp.read_dotnet_string(buf, pos)
        out.append(text)
    return out, pos


def lines(player, cmd, args=b""):
    player.drain()
    player.send(mp.command(cmd, args))
    body = response_body(player)
    title, pos = mp.read_dotnet_string(body, 0)
    count = struct.unpack("<h", body[pos:pos + 2])[0]
    result, _ = read_strings(body, pos + 2, count)
    print("  %s: %s" % (title, result))
    return title, result


def admin(player, action, args=b""):
    player.drain()
    player.send(mp.command(CMD_ADMIN, bytes([action]) + args))
    body = response_body(player)
    ok = body[0] == 1
    message, pos = mp.read_dotnet_string(body, 1)
    count = struct.unpack("<h", body[pos:pos + 2])[0]
    pos += 2
    pairs = []
    for _ in range(count):
        key, pos = mp.read_dotnet_string(body, pos)
        value, pos = mp.read_dotnet_string(body, pos)
        pairs.append((key, value))
    print("  admin %d -> ok=%s %r %s" % (action, ok, message, pairs))
    return ok, message, pairs


def try_login(port, name, password):
    """Logs in and returns (flags, message) without keeping the connection, for refused logins."""
    with socket.create_connection(("127.0.0.1", port), timeout=10) as sock:
        sock.sendall(mp.frame(mp.login_payload(name, password)))
        size = struct.unpack("<I", recv_exact(sock, 4))[0]
        body = recv_exact(sock, size)
    flags = struct.unpack("<i", body[:4])[0]
    pos = 4
    if flags & 16:
        _, pos = mp.read_dotnet_string(body, pos)
    message, _ = mp.read_dotnet_string(body, pos)
    return flags, message


def recv_exact(sock, n):
    data = b""
    while len(data) < n:
        chunk = sock.recv(n - len(data))
        if not chunk:
            raise RuntimeError("server closed the connection")
        data += chunk
    return data


def start_server(binary, port, data_dir, extra=()):
    proc = subprocess.Popen(
        [binary, "--ports", str(port), "--bind", "127.0.0.1", "--log", "info,error", "--admins", "Boss"] + mp.EXTRA_ARGS + list(extra),
        env={**os.environ, "TDV_DATA_DIR": data_dir},
        stdin=mp.STDIN, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
    output = []
    threading.Thread(target=lambda: output.extend(proc.stdout), daemon=True).start()
    deadline = time.time() + 30
    while True:
        if proc.poll() is not None:
            raise RuntimeError("server exited early with code %d:\n%s" % (proc.returncode, "".join(output)))
        try:
            socket.create_connection(("127.0.0.1", port), timeout=2).close()
            break
        except OSError:
            if time.time() > deadline:
                raise RuntimeError("server did not start listening on port %d" % port)
            time.sleep(0.25)
    return proc, output


def stop(proc, output):
    mp.stop_server(proc)
    proc.wait(timeout=30)
    time.sleep(0.2)
    print("".join(output))
    assert proc.returncode == 0, "server exited with code %d" % proc.returncode


def wait_closed(player, timeout=10):
    deadline = time.time() + timeout
    while time.time() < deadline and not player.closed:
        time.sleep(0.1)
    return player.closed


def change_password(player, current, new):
    player.drain()
    player.send(mp.command(CMD_CHANGE_PASSWORD, s(current) + s(new)))
    body = response_body(player)
    message, _ = mp.read_dotnet_string(body, 1)
    return body[0] == 1, message


def change_call_sign(player, wanted):
    player.drain()
    player.send(mp.command(CMD_CHANGE_CALL_SIGN, s(wanted)))
    body = response_body(player)
    (message, now), _ = read_strings(body, 1, 2)
    print("  call sign %r -> changed=%s %r, now %r" % (wanted, body[0] == 1, message, now))
    return body[0] == 1, message, now


def login_details(port, name, password):
    """Logs in, disconnects, and returns (flags, account note, features after the server name, call sign)."""
    with socket.create_connection(("127.0.0.1", port), timeout=10) as sock:
        sock.sendall(mp.frame(mp.login_payload(name, password)))
        body = recv_exact(sock, struct.unpack("<I", recv_exact(sock, 4))[0])
    flags = struct.unpack("<i", body[:4])[0]
    assert flags & 16, "login refused for %s: %r" % (name, body)
    _, pos = mp.read_dotnet_string(body, 4)
    _, pos = mp.read_dotnet_string(body, pos)
    note = ""
    if flags & ACCOUNT_NOTE:
        note, pos = mp.read_dotnet_string(body, pos)
    if flags & 256:
        pos += 8  # Voice token.
    _, pos = mp.read_dotnet_string(body, pos)
    features = struct.unpack("<i", body[pos:pos + 4])[0]
    call_sign, pos = mp.read_dotnet_string(body, pos + 4)
    assert pos == len(body), body
    return flags, note, features, call_sign


def heard(player, text, timeout=5):
    deadline = time.time() + timeout
    while time.time() < deadline:
        try:
            if text.encode() in player.frames.get(timeout=0.5):
                return True
        except queue.Empty:
            pass
    return False


def leave(player):
    """Disconnects now: closing the socket alone waits for the thread that reads it."""
    player.sock.shutdown(socket.SHUT_RDWR)
    player.sock.close()


def player_ids(player, wait=5):
    """The next cmd_playerIds the server sends the player: a list of (account id, call sign)."""
    deadline = time.time() + wait
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.5)
        except queue.Empty:
            continue
        if f[:2] == bytes([1, CMD_PLAYER_IDS]):
            (count,), pos = struct.unpack("<h", f[2:4]), 4
            pairs = []
            for _ in range(count):
                account, pos = mp.read_dotnet_string(f, pos)
                name, pos = mp.read_dotnet_string(f, pos)
                pairs.append((account, name))
            assert pos == len(f), f
            return pairs
    raise AssertionError("%s got no player ids" % player.name)


def ask_player_ids(player, ids=(), names=()):
    player.drain()
    player.send(mp.command(CMD_PLAYER_IDS, struct.pack("<h", len(ids)) + b"".join(map(s, ids))
                           + struct.pack("<h", len(names)) + b"".join(map(s, names))))
    return player_ids(player)


def mute_test(binary):
    """Games are told which account each player is on, whatever their call sign, so mutes can follow it."""
    print("Account ids for mutes")
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-mutes-")
    proc, output = start_server(binary, port, data_dir)
    try:
        for name in ("Alice", "Bob"):
            leave(mp.Player(port, name, "password"))
        time.sleep(0.5)
        stop(proc, output)
        path = os.path.join(data_dir, "players.json")
        saved = json.load(open(path))
        for p in saved:
            assert p.pop("Id"), saved  # As saved by an older server.
        json.dump(saved, open(path, "w"))
        proc, output = start_server(binary, port, data_dir)

        _, _, features, _ = login_details(port, "Alice", "password")
        assert features & 2, features
        time.sleep(0.5)
        alice = mp.Player(port, "Alice", "password")
        old_game = mp.Player(port, "Old", "password")  # Never asks, so is never told.
        pairs = ask_player_ids(alice, ["unknown"], ["bob", "Nobody"])
        bob_id = pairs[0][0]
        assert pairs[0][1] == "bob" and sorted(n for _, n in pairs[1:]) == ["Alice", "Old"], pairs
        assert len({i for i, _ in pairs}) == 3, pairs

        print("Told of log ons and changes, in the hangar and in a game")
        bob = mp.Player(port, "Bob", "password")
        assert player_ids(alice) == [(bob_id, "Bob")]
        alice.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0)))
        time.sleep(1.5)
        ok, message, _ = change_call_sign(bob, "Rob")
        assert ok, message
        assert player_ids(alice) == [(bob_id, "Rob")]
        gus = mp.Player(port, "Gus")
        assert player_ids(alice) == [("", "Gus")]
        while not old_game.frames.empty():
            assert old_game.frames.get()[:2] != bytes([1, CMD_PLAYER_IDS]), "a game that never asked was told"
        for player in (alice, bob, gus, old_game):
            leave(player)
        time.sleep(0.5)
        stop(proc, output)

        print("After a restart the ids are the same, and the old call sign still finds the account")
        proc, output = start_server(binary, port, data_dir)
        gus = mp.Player(port, "Gus")
        pairs = ask_player_ids(gus, [bob_id], ["Bob"])
        assert pairs == [(bob_id, ""), (bob_id, "Bob")], pairs
        leave(gus)
        time.sleep(0.5)
        stop(proc, output)
        print("Account id test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
        time.sleep(0.2)
        print("".join(output))
        raise


def call_sign_test(binary):
    """Changing a call sign keeps the account, stats and admin rights, and the old call sign stays the player's."""
    print("Changing call signs")
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-callsigns-")
    proc, output = start_server(binary, port, data_dir)
    try:
        for name in ("Boss", "Alice", "Bob"):
            leave(mp.Player(port, name, "password"))
        time.sleep(0.5)
        stop(proc, output)
        path = os.path.join(data_dir, "players.json")
        saved = json.load(open(path))
        for p in saved:
            if p["Name"] == "Alice":
                p["Kills"] = 7
        json.dump(saved, open(path, "w"))
        proc, output = start_server(binary, port, data_dir, ["--admins", "Boss,Owner"])

        flags, _, features, call_sign = login_details(port, "ALICE", "password")
        assert features & 1 and call_sign == "Alice", (features, call_sign)
        time.sleep(0.5)
        alice = mp.Player(port, "Alice", "password")
        bob = mp.Player(port, "Bob", "password")
        boss = mp.Player(port, "Boss", "password")
        gus = mp.Player(port, "Gus")

        print("Refused changes")
        for player, wanted, why in ((alice, "bob", "is on this server"), (alice, "gus", "is on this server"),
                                    (alice, "  ", "enter a call sign"), (alice, "x" * 25, "at most"),
                                    (alice, "Alice", "already"), (alice, "Owner", "can't be used"),
                                    (gus, "Gustav", "Guests")):
            ok, message, now = change_call_sign(player, wanted)
            assert not ok and why in message and now == player.name, (wanted, message, now)
        leave(bob)
        time.sleep(0.5)
        ok, message, _ = change_call_sign(alice, "BOB")
        assert not ok and "taken" in message, message
        alice.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0)))
        time.sleep(1.5)
        ok, message, _ = change_call_sign(alice, "Ace")
        assert not ok and "hangar" in message, message
        leave(alice)
        time.sleep(0.5)

        print("A change")
        alice = mp.Player(port, "Alice", "password")
        time.sleep(0.5)
        gus.drain()
        ok, message, now = change_call_sign(alice, " Ace ")
        assert ok and now == "Ace", (message, now)
        assert heard(gus, "Alice is now called Ace."), "the hangar wasn't told"
        _, mine = lines(alice, CMD_GET_PLAYER_STATS, s(""))
        assert mine[0] == "Ace" and mine[1].startswith("7 kills"), mine
        assert any(tag == alice.tag and desc.startswith("Ace,") for tag, desc in admin(boss, ADMIN_LIST_PLAYERS)[2])
        flags, message = try_login(port, "Alice", "")
        assert flags & REFUSED and "Alice is registered" in message and "Ace" not in message, message
        flags, message = try_login(port, "Alice", "wrongpassword")
        assert flags & REFUSED and "Ace" not in message, message
        ok, message, _ = change_call_sign(gus, "Alice")
        assert not ok, message

        print("Banning the new call sign bans the old one too")
        ok, message, _ = admin(boss, ADMIN_BAN, s(alice.tag) + struct.pack("<i", 60) + s(""))
        assert ok, message
        assert wait_closed(alice)
        flags, message = try_login(port, "Alice", "password")
        assert flags & REFUSED and "banned" in message, message
        ok, _, bans = admin(boss, ADMIN_LIST_BANS)
        ok, message, _ = admin(boss, ADMIN_UNBAN, s(bans[0][0]))
        assert ok, message

        print("An admin from --admins changes theirs")
        ok, message, now = change_call_sign(boss, "Chief")
        assert ok and now == "Chief", message
        ok, message, _ = admin(boss, ADMIN_LIST_PLAYERS)
        assert ok, "Boss lost admin rights by changing their call sign"
        leave(boss)
        leave(gus)
        time.sleep(0.5)
        stop(proc, output)

        print("After a restart")
        proc, output = start_server(binary, port, data_dir, ["--admins", "Boss,Owner"])
        flags, note, _, call_sign = login_details(port, "Alice", "password")
        assert call_sign == "Ace" and "from Alice to Ace" in note, (note, call_sign)
        flags, _, _, call_sign = login_details(port, "boss", "password")
        assert flags & ADMIN and call_sign == "Chief", (flags, call_sign)
        flags, message = try_login(port, "Boss", "somebodyelse")
        assert flags & REFUSED, "someone else could take an admin's old call sign"
        time.sleep(0.5)

        print("Back to an old call sign, then the limit on changes")
        alice = mp.Player(port, "Ace", "password")
        for wanted in ("alice", "Alice", "Ace"):
            ok, message, now = change_call_sign(alice, wanted)
            assert ok and now == wanted, (message, now)
        ok, message, now = change_call_sign(alice, "Other")
        assert not ok and "last hour" in message, message
        leave(alice)
        time.sleep(0.5)
        stop(proc, output)
        saved = {p["Name"]: p for p in json.load(open(path))}
        assert sorted(saved) == ["Ace", "Bob", "Chief"], saved
        assert saved["Ace"]["FormerNames"] == ["Alice"] and saved["Ace"]["Kills"] == 7, saved["Ace"]
        assert "FormerNames" not in saved["Bob"], saved["Bob"]
        print("Call sign test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
        time.sleep(0.2)
        print("".join(output))
        raise


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-accounts-")
    proc, output = start_server(binary, port, data_dir)
    try:
        print("Registering Alice and Boss, logging on Gus as a guest")
        alice = mp.Player(port, "Alice", "alicepw")
        assert alice.flags & ACCOUNT_NOTE and not alice.flags & GUEST and alice.flags & STATS, alice.flags
        assert not alice.flags & ADMIN, "Alice should not be an admin"
        boss = mp.Player(port, "Boss", "bosspw")
        # A name in --admins that wasn't registered when the server started doesn't become an admin by registering,
        # or anyone could grab it. It counts from the next start.
        assert not boss.flags & ADMIN, "Boss registered after the server started, so must not be an admin yet (flags=%d)" % boss.flags
        assert any("isn't registered" in line for line in output), "no startup note about the unregistered admin"
        boss.sock.close()
        alice.sock.close()
        time.sleep(0.5)
        stop(proc, output)
        print("Restarting: Boss was registered at start-up, so is an admin now")
        proc, output = start_server(binary, port, data_dir)
        alice = mp.Player(port, "Alice", "alicepw")
        boss = mp.Player(port, "Boss", "bosspw")
        assert boss.flags & ADMIN, "Boss is in --admins and was registered at start-up, so should be an admin (flags=%d)" % boss.flags
        gus = mp.Player(port, "Gus")
        assert gus.flags & GUEST, gus.flags

        print("Checking refused logins")
        flags, message = try_login(port, "alice", "wrong")
        assert flags & REFUSED and "Wrong password" in message, (flags, message)
        flags, message = try_login(port, "ALICE", "")
        assert flags & REFUSED and "registered" in message, (flags, message)
        flags, message = try_login(port, "Gus", "")
        assert flags & REFUSED and "already on" in message, (flags, message)
        flags, message = try_login(port, "Shorty", "abc")
        assert flags & REFUSED and "at least" in message, (flags, message)

        print("Leaderboard titles")
        alice.drain()
        alice.send(mp.command(CMD_GET_LEADERBOARDS))
        body = response_body(alice)
        count = struct.unpack("<h", body[:2])[0]
        titles, _ = read_strings(body, 2, count)
        print("  %s" % titles)
        assert count == 5 and titles[0] == "Valor points", titles

        print("Alice shoots down Gus in the free-for-all")
        for p in (alice, gus):
            p.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0)))
        time.sleep(1.5)
        alice.drain()
        gus.send(mp.command(CMD_UPDATE_POINTS, s(alice.tag)))
        deadline = time.time() + 10
        got_points = False
        while time.time() < deadline and not got_points:
            try:
                f = alice.frames.get(timeout=0.5)
            except Exception:
                continue
            got_points = len(f) >= 2 and f[0] == 1 and f[1] == CMD_NEWVAL
        assert got_points, "Alice was not told she earned points"

        print("Stats and leaderboards from inside a game")
        _, kills = lines(alice, CMD_GET_LEADERBOARD, bytes([1]))
        assert kills[0].startswith("1st: Alice, 1 kill"), kills
        _, mine = lines(alice, CMD_GET_PLAYER_STATS, s(""))
        assert "1 kill and 0 deaths" in mine[1], mine
        _, guest = lines(gus, CMD_GET_PLAYER_STATS, s(""))
        assert "guest" in guest[0] and "0 kills and 1 death" in guest[1], guest
        _, valor = lines(gus, CMD_GET_LEADERBOARD, bytes([0]))
        assert any("guest" in line for line in valor), valor

        print("Admin commands")
        ok, message, _ = admin(alice, ADMIN_LIST_PLAYERS)
        assert not ok and "Only admins" in message
        ok, _, players = admin(boss, ADMIN_LIST_PLAYERS)
        assert ok and len(players) == 3, players
        assert any(tag == gus.tag and "guest" in desc and "free-for-all" in desc for tag, desc in players), players
        ok, message, _ = admin(boss, ADMIN_ANNOUNCE, s("Hello pilots"))
        assert ok, message

        print("Kicking Gus (in a game)")
        gus.drain()
        ok, message, _ = admin(boss, ADMIN_KICK, s(gus.tag) + s("testing kicks"))
        assert ok, message
        assert wait_closed(gus), "Gus was not disconnected"
        heard = []
        while not gus.frames.empty():
            f = gus.frames.get_nowait()
            if len(f) > 3 and f[1] == CMD_CHAT:
                heard.append(mp.read_dotnet_string(f, 3)[0])
        assert any("kicked" in h and "testing kicks" in h for h in heard), heard

        print("Banning Alice for an hour")
        ok, message, _ = admin(boss, ADMIN_BAN, s(alice.tag) + struct.pack("<i", 60) + s("too good"))
        assert ok, message
        assert wait_closed(alice), "Alice was not disconnected"
        flags, message = try_login(port, "Alice", "alicepw")
        assert flags & REFUSED and "banned" in message and "too good" in message, (flags, message)
        ok, _, bans = admin(boss, ADMIN_LIST_BANS)
        assert ok and len(bans) == 1 and "Alice" in bans[0][1], bans
        ok, message, _ = admin(boss, ADMIN_UNBAN, s(bans[0][0]))
        assert ok, message
        alice = mp.Player(port, "Alice", "alicepw")

        print("Logging on to an account that's already on replaces the old session")
        alice2 = mp.Player(port, "Alice", "alicepw")
        assert wait_closed(alice), "the old session for Alice was not closed"
        alice2.sock.close()
        boss.sock.close()
        time.sleep(1)
        stop(proc, output)

        saved = json.load(open(os.path.join(data_dir, "players.json")))
        print("Saved players: %s" % [(p["Name"], p["Kills"], p["Valor"]) for p in saved])
        saved_alice = next(p for p in saved if p["Name"] == "Alice")
        assert saved_alice["Kills"] == 1 and saved_alice["Valor"] == 10, saved_alice
        assert "alicepw" not in open(os.path.join(data_dir, "players.json")).read(), "password saved in plain text"
        assert not any(p["Name"] == "Gus" for p in saved), "guests must not be saved"

        print("Resetting Alice's password from the command line")
        reset = subprocess.run([binary, "--reset-password", "alice"], env={**os.environ, "TDV_DATA_DIR": data_dir},
                               stdin=subprocess.DEVNULL, capture_output=True, text=True, timeout=30)
        print(reset.stdout)
        assert reset.returncode == 0, reset.stdout + reset.stderr
        match = re.search(r"one-time code is (\d{8})", reset.stdout)
        assert match, "no one-time code printed: " + reset.stdout
        code = match.group(1)

        print("Restarting: stats survive, nobody else can claim Alice, and she logs on with the code")
        proc, output = start_server(binary, port, data_dir)
        flags, message = try_login(port, "Alice", "someoneelse")
        assert flags & REFUSED, "a reset account could be claimed with any password"
        alice = mp.Player(port, "Alice", code)
        assert alice.flags & ACCOUNT_NOTE, alice.flags
        _, mine = lines(alice, CMD_GET_PLAYER_STATS, s(""))
        assert "1 kill and 0 deaths" in mine[1], mine

        print("Alice changes her password")
        changed, message = change_password(alice, "notthecode", "newpassword")
        assert not changed and "current password" in message, message
        changed, message = change_password(alice, code, "short")
        assert not changed and "at least" in message, message
        changed, message = change_password(alice, code, "newpassword")
        assert changed, message
        alice.sock.close()
        flags, message = try_login(port, "Alice", "alicepw")
        assert flags & REFUSED, "the old password still works after a reset"
        flags, message = try_login(port, "Alice", code)
        assert flags & REFUSED, "the one-time code still works after choosing a password"
        alice = mp.Player(port, "Alice", "newpassword")
        alice.sock.close()
        stop(proc, output)
        print("Accounts test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
        time.sleep(0.2)
        print("".join(output))
        raise


if __name__ == "__main__":
    main()
    call_sign_test(os.path.abspath(sys.argv[1]))
    mute_test(os.path.abspath(sys.argv[1]))
