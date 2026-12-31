#!/usr/bin/env python3
"""Server window (console) admin commands test for the TDV server binary.

Types commands into the server's standard input as an admin at the server window would: players, makeadmin and
removeadmin (and that admin status survives a restart), resetpassword, kick (including a call sign with a space),
ban, bans, unban, announce, motd (shown, set, saved over a restart and cleared), an unknown command, and exit.

Usage: server-console-test.py <path-to-TDVServer>
"""
import importlib.util
import json
import os
import re
import subprocess
import sys
import tempfile
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))


def load(name, file):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, file))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


mp = load("mp", "server-multiplayer-test.py")
acc = load("acc", "server-accounts-test.py")


class Server:
    def __init__(self, binary, port, data_dir):
        env = {k: v for k, v in os.environ.items() if not k.startswith("TDV_")}
        env["TDV_DATA_DIR"] = data_dir
        self.proc = subprocess.Popen(
            [binary, "--ports", str(port), "--bind", "127.0.0.1", "--log", "info,error", "--interactive", "true"],
            env=env, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        self.output = []
        self.lock = threading.Lock()
        threading.Thread(target=self._read, daemon=True).start()
        deadline = time.time() + 30
        while True:
            if self.proc.poll() is not None:
                raise RuntimeError("server exited early:\n" + self.text())
            try:
                mp.socket.create_connection(("127.0.0.1", port), timeout=2).close()
                break
            except OSError:
                if time.time() > deadline:
                    raise RuntimeError("server did not start")
                time.sleep(0.25)

    def _read(self):
        for line in self.proc.stdout:
            with self.lock:
                self.output.append(line)

    def text(self):
        with self.lock:
            return "".join(self.output)

    def type(self, command, expect, timeout=10):
        """Types a command and waits for text containing expect to appear after it."""
        start = len(self.text())
        print("> " + command)
        self.proc.stdin.write(command + "\n")
        self.proc.stdin.flush()
        deadline = time.time() + timeout
        while time.time() < deadline:
            after = self.text()[start:]
            if expect in after:
                print("  " + after.strip().replace("\n", "\n  "))
                return after
            time.sleep(0.05)
        raise AssertionError("after %r expected %r, got:\n%s" % (command, expect, self.text()[start:]))

    def exit(self):
        self.proc.stdin.write("exit\n")
        self.proc.stdin.flush()
        self.proc.wait(timeout=30)
        assert self.proc.returncode == 0, "server exited with code %d" % self.proc.returncode


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-console-")
    print("A settings file cut short (only the message of the day, no timeout) still loads")
    cut_dir = tempfile.mkdtemp(prefix="tdv-settings-")
    settings = os.path.join(cut_dir, "settings")
    with open(settings, "wb") as f:
        f.write(mp.dotnet_string("Welcome pilots"))
    server = Server(binary, port, cut_dir)
    server.type("motd", "The message of the day is: Welcome pilots")
    assert "Could not read settings" not in server.text(), server.text()
    assert "was incomplete" in server.text(), server.text()
    server.exit()
    assert os.path.getsize(settings) == len(mp.dotnet_string("Welcome pilots")) + 4, "settings weren't saved again in full"
    print("An empty settings file still lets the server start")
    open(settings, "wb").close()
    os.remove(settings + ".bak")
    server = Server(binary, port, cut_dir)
    server.type("motd", "There is no message of the day")
    assert "Could not read settings" not in server.text(), server.text()
    server.type("motd Hello again", "")
    server.exit()
    server = Server(binary, port, cut_dir)
    server.type("motd", "The message of the day is: Hello again")
    server.exit()

    server = Server(binary, port, data_dir)
    try:
        server.type("help", "makeadmin")
        alice = mp.Player(port, "Alice", "alicepw")
        assert not alice.flags & acc.ADMIN, alice.flags
        bob = mp.Player(port, "Bob", "bobpw1")
        topgun = mp.Player(port, "Top Gun", "topgunpw")
        server.type("players", "Top Gun")

        print("Making Alice an admin; it is saved and lasts after a restart")
        server.type("makeadmin alice", "Alice is now an admin")
        server.type("makeadmin Alice", "already an admin")
        server.type("makeadmin Nobody", "no registered player called Nobody")
        server.type("admins", "Admins: Alice.")
        saved = {p["Name"]: p for p in json.load(open(os.path.join(data_dir, "players.json")))}
        assert saved["Alice"]["Admin"] is True, saved["Alice"]

        print("Setting the message of the day")
        server.type("motd", "There is no message of the day")
        server.type("motd Welcome to the test server", "The message of the day is set")
        server.type("motd", "The message of the day is: Welcome to the test server")
        flags, message = acc.try_login(port, "Carol", "carolpw")
        assert not flags & acc.REFUSED and message == "Welcome to the test server", (flags, message)
        alice.sock.close()
        server.exit()
        server = Server(binary, port, data_dir)
        alice = mp.Player(port, "Alice", "alicepw")
        assert alice.flags & acc.ADMIN, "Alice should be an admin after the restart (flags=%d)" % alice.flags
        server.type("motd", "The message of the day is: Welcome to the test server")
        server.type("MOTD clear", "The message of the day is removed")
        server.type("motd", "There is no message of the day")
        server.type("message", "There is no message of the day")
        ok, _, _ = acc.admin(alice, acc.ADMIN_LIST_PLAYERS)
        assert ok, "Alice's admin menu should work"
        server.type("removeadmin Alice", "no longer an admin")
        ok, message, _ = acc.admin(alice, acc.ADMIN_LIST_PLAYERS)
        assert not ok and "Only admins" in message, "removing admin should take effect at once"
        alice.sock.close()

        print("Resetting Bob's password")
        said = server.type("resetpassword bob", "The password for Bob is reset")
        match = re.search(r"one-time code is (\d{8})", said)
        assert match, "no one-time code shown: " + said
        flags, _ = acc.try_login(port, "Bob", "anything")
        assert flags & acc.REFUSED, "a reset account could be claimed with any password"
        flags, _ = acc.try_login(port, "Bob", "bobpw1")
        assert flags & acc.REFUSED, "the old password still works after a reset"
        log_on = mp.Player(port, "Bob", match.group(1))
        changed, message = acc.change_password(log_on, match.group(1), "newbobpw")
        assert changed, message
        log_on.sock.close()

        print("Kicking a call sign with a space in it")
        topgun = mp.Player(port, "Top Gun", "topgunpw")
        server.type("kick top gun too fast", "Top Gun has been kicked")
        assert acc.wait_closed(topgun), "Top Gun was not disconnected"

        print("Banning, listing and lifting a ban")
        bob = mp.Player(port, "Bob", "newbobpw")
        server.type("ban Bob 60 cheating", "Bob has been banned for 1 hour and disconnected")
        assert acc.wait_closed(bob), "Bob was not disconnected"
        flags, message = acc.try_login(port, "Bob", "newbobpw")
        assert flags & acc.REFUSED and "banned" in message and "cheating" in message, (flags, message)
        server.type("bans", "1: Bob")
        server.type("unban 1", "The ban on Bob is lifted")
        server.type("ban Ghost", "Ghost has been banned permanently.")
        server.type("unban ghost", "The ban on Ghost is lifted")
        server.type("bans", "Nobody is banned")
        mp.Player(port, "Bob", "newbobpw").sock.close()

        print("Listing and deleting accounts from the game's admin menu")
        ADMIN_LIST_ACCOUNTS, ADMIN_DELETE_ACCOUNT = 12, 13
        server.type("makeadmin Alice", "Alice is now an admin")
        alice = mp.Player(port, "Alice", "alicepw")
        carol = mp.Player(port, "Carol", "carolpw")
        dave = mp.Player(port, "Dave", "davepw")
        # close() alone doesn't hang up while Dave's reader thread is waiting on the socket.
        dave.sock.shutdown(mp.socket.SHUT_RDWR)
        dave.sock.close()
        ok, _, pairs = acc.admin(alice, ADMIN_LIST_ACCOUNTS)
        names = [k for k, _ in pairs]
        assert ok and names == sorted(names, key=str.lower) and "Carol" in names and "Dave" in names, pairs
        assert any(k == "Alice" and "admin" in v for k, v in pairs), pairs
        ok, message, _ = acc.admin(alice, ADMIN_DELETE_ACCOUNT, mp.dotnet_string("Alice"))
        assert not ok and "your own" in message, message
        server.type("makeadmin Dave", "Dave is now an admin")
        ok, message, _ = acc.admin(alice, ADMIN_DELETE_ACCOUNT, mp.dotnet_string("dave"))
        assert not ok and "admin" in message, message
        server.type("removeadmin Dave", "no longer an admin")
        # The server takes a moment to notice that he left; until then, deleting his account says he was disconnected.
        deadline = time.time() + 10
        while "Dave" in server.type("players", "Type a command"):
            assert time.time() < deadline, "Dave left, but is still online"
            time.sleep(0.1)
        ok, message, _ = acc.admin(alice, ADMIN_DELETE_ACCOUNT, mp.dotnet_string("dave"))
        assert ok and "Dave's account is deleted." in message, message
        ok, message, _ = acc.admin(alice, ADMIN_DELETE_ACCOUNT, mp.dotnet_string("Carol"))
        assert ok and "disconnected" in message, message
        assert acc.wait_closed(carol), "Carol was not disconnected"
        ok, message, _ = acc.admin(alice, ADMIN_DELETE_ACCOUNT, mp.dotnet_string("Nobody"))
        assert not ok and "no registered player" in message, message
        saved = [p["Name"] for p in json.load(open(os.path.join(data_dir, "players.json")))]
        assert "Carol" not in saved and "Dave" not in saved and "Alice" in saved, saved
        ok, message, _ = acc.admin(bob := mp.Player(port, "Bob", "newbobpw"), ADMIN_LIST_ACCOUNTS)
        assert not ok and "Only admins" in message, "a player who isn't an admin listed accounts"
        bob.sock.close()
        alice.sock.close()
        server.type("removeadmin Alice", "no longer an admin")

        print("Listing and deleting accounts from the server window")
        server.type("accounts", "3 registered accounts:")
        server.type("accounts", "Top Gun, registered")
        topgun = mp.Player(port, "Top Gun", "topgunpw")
        server.type("deleteaccount top gun", "To go ahead, type: deleteaccount Top Gun yes")
        assert any(p["Name"] == "Top Gun" for p in json.load(open(os.path.join(data_dir, "players.json")))), "deleted without confirming"
        server.type("deleteaccount top gun yes", "Top Gun's account is deleted, and they were disconnected.")
        assert acc.wait_closed(topgun), "Top Gun was not disconnected"
        saved = [p["Name"] for p in json.load(open(os.path.join(data_dir, "players.json")))]
        assert "Top Gun" not in saved and "Alice" in saved, saved
        server.type("deleteaccount Nobody yes", "no registered player called Nobody")
        server.type("accounts", "2 registered accounts:")
        # The call sign is free again: registering it makes a new account.
        flags, message = acc.try_login(port, "Top Gun", "another1")
        assert not flags & acc.REFUSED, (flags, message)
        server.type("accounts", "3 registered accounts:")

        server.type("announce Maintenance at noon", "Announcement sent")
        server.type("restart", "Type how many minutes")
        server.type("fly away", "Unknown command fly away")
        server.exit()
        print("Server window test passed.")
    except Exception:
        if server.proc.poll() is None:
            server.proc.kill()
        time.sleep(0.2)
        print(server.text())
        raise


if __name__ == "__main__":
    main()
