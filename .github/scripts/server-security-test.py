#!/usr/bin/env python3
"""Security limits test for the TDV server binary.

Checks that one misbehaving client can't freeze or flood the server or other players:
- half a packet doesn't hold up the lobby for everyone else,
- a flight update with a made-up size isn't passed on (it used to make the server set aside gigabytes),
- players can't send fake server messages, chat is limited in length and rate, games have a bot limit,
- too many connections from one address are turned away,
- new accounts per address are limited, and wrong passwords are limited.

Usage: server-security-test.py <path-to-TDVServer>
"""
import importlib.util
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
spec = importlib.util.spec_from_file_location("acc", os.path.join(HERE, "server-accounts-test.py"))
acc = importlib.util.module_from_spec(spec)
spec.loader.exec_module(acc)

CMD_CHAT = 7
CMD_SERVER_MESSAGE = 8
CMD_JOIN_FFA = 9
CMD_WHOIS = 15
CMD_CREATE_BOT = 21

s = mp.dotnet_string


def texts(player, cmd, seconds):
    """Collects the strings of every cmd frame of this type the player gets in the next few seconds."""
    out = []
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) > 2 and f[0] == 1 and f[1] == cmd:
            pos = 2
            if cmd == CMD_CHAT:
                pos = 3  # message type byte
            try:
                out.append(mp.read_dotnet_string(f, pos)[0])
            except Exception:
                out.append(repr(f[:40]))
    return out


def frames_of(player, cmd, seconds):
    out = []
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) >= 2 and f[0] == 1 and f[1] == cmd:
            out.append(f)
    return out


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-security-")
    proc, output = acc.start_server(binary, port, data_dir, ["--max-per-address", "5", "--new-accounts-per-hour", "2"])
    try:
        alice = mp.Player(port, "Alice")
        mallory = mp.Player(port, "Mallory")
        time.sleep(0.5)

        print("Half a packet from one player doesn't hold up the lobby")
        mallory.send(struct.pack("<I", 100) + b"\x00" * 10)
        time.sleep(0.2)
        alice.drain()
        started = time.time()
        alice.send(mp.command(CMD_WHOIS))
        assert alice.wait_for_response(3) is not None, "the lobby stopped answering"
        took = time.time() - started
        print("  answered in %.2f s" % took)
        assert took < 1.5, "the lobby waited %.1f s for someone else's half packet" % took
        mallory.send(b"\x00" * 90)  # Finish the packet (harmless zero commands) so Mallory stays on.
        time.sleep(0.5)

        print("Players can't send fake server messages from the hangar")
        alice.drain()
        mallory.send(mp.command(CMD_SERVER_MESSAGE, s("The server is restarting. Type your password to stay on.")))
        heard = texts(alice, CMD_SERVER_MESSAGE, 1.5)
        assert not any("restarting" in h for h in heard), heard

        print("Chat is cut to length and limited in rate")
        alice.drain()
        mallory.send(mp.command(CMD_CHAT, b"\x00" + s("x" * 5000)))
        for i in range(20):
            mallory.send(mp.command(CMD_CHAT, b"\x00" + s("spam %d" % i)))
        heard = texts(alice, CMD_CHAT, 2)
        print("  Alice heard %d messages" % len(heard))
        assert heard and all(len(h) < 700 for h in heard), [len(h) for h in heard]
        assert len(heard) <= 8, "chat wasn't rate limited: %d messages" % len(heard)
        time.sleep(10)  # Let the chat window pass.

        print("In a game: a made-up update size isn't passed on")
        for p in (alice, mallory):
            p.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0)))
        time.sleep(1.5)
        alice.drain()
        body = s(mallory.tag) + struct.pack("<H", 0) + struct.pack("<h", 0)
        mallory.send(mp.frame(struct.pack("<bI", 2, 0x7FFFFFF0) + body))
        time.sleep(0.5)
        mallory.send(mp.position_update(mallory.tag, 1))
        deadline = time.time() + 3
        sizes = []
        while time.time() < deadline:
            try:
                f = alice.frames.get(timeout=0.2)
            except queue.Empty:
                continue
            if f[0] == 2:
                sizes.append(len(f))
        print("  Alice got updates of sizes %s" % sizes)
        assert sizes and max(sizes) < 1000, "a huge or no update reached Alice: %s" % sizes
        assert proc.poll() is None, "the server stopped"

        print("In a game: only flight events naming someone in the game are passed on")
        alice.drain()
        mallory.send(mp.command(CMD_SERVER_MESSAGE, s("Announcement from Admin: the server is closing")))
        mallory.send(mp.command(CMD_SERVER_MESSAGE, s("Mallory was poned by Alice")))
        heard = texts(alice, CMD_SERVER_MESSAGE, 1.5)
        print("  Alice heard %s" % heard)
        assert "Mallory was poned by Alice" in heard, heard
        assert not any("Announcement" in h for h in heard), heard

        print("Games have a bot limit")
        mallory.drain()
        for _ in range(20):
            mallory.send(mp.command(CMD_CREATE_BOT))
        made = frames_of(mallory, CMD_CREATE_BOT, 3)
        print("  %d bots made" % len(made))
        assert len(made) == 16, len(made)

        print("Too many connections from one address are turned away")
        idle = [socket.create_connection(("127.0.0.1", port), timeout=5) for _ in range(3)]
        time.sleep(0.5)
        extra = socket.create_connection(("127.0.0.1", port), timeout=5)
        extra.sendall(mp.frame(mp.login_payload("Extra")))
        try:
            data = extra.recv(4096)
        except OSError:  # Reset rather than closed, depending on the system.
            data = b""
        assert data == b"", "a sixth connection from one address was let in: %r" % data[:80]
        extra.close()
        for sock in idle:
            sock.close()
        time.sleep(0.5)
        alice.sock.close()
        mallory.sock.close()
        time.sleep(1)

        print("New accounts per address are limited")
        mp.Player(port, "Reg1", "password1").sock.close()
        mp.Player(port, "Reg2", "password2").sock.close()
        flags, message = acc.try_login(port, "Reg3", "password3")
        assert flags & acc.REFUSED and "Too many new call signs" in message, (flags, message)

        print("Wrong passwords are limited")
        for i in range(5):
            flags, message = acc.try_login(port, "Reg1", "wrong%d" % i)
            assert flags & acc.REFUSED and "Wrong password" in message, (flags, message)
        flags, message = acc.try_login(port, "Reg1", "password1")
        assert flags & acc.REFUSED and "Too many wrong passwords" in message, (flags, message)

        acc.stop(proc, output)
        print("Security test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
        time.sleep(0.2)
        print("".join(output))
        raise


if __name__ == "__main__":
    main()
