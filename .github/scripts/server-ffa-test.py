#!/usr/bin/env python3
"""Realistic and classic flight free-for-all test for the TDV server binary.

The server keeps two free-for-alls and says so at log on (flag 1 << 27). A newer game's cmd_joinFreeForAll carries a
bool after the entry mode (true = realistic); an older game sends only the entry mode and joins the realistic one
(the server's realistic-flight setting, on by default). Players in one don't meet players in the other.

Usage: server-ffa-test.py <path-to-TDVServer>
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

CMD_REQUEST_CREATE = 4
CMD_JOIN_FFA = 9
CMD_DISTRIBUTE_TAG = 1
TWO_FFAS = 1 << 27


def joined_realistic(player, timeout=10):
    """Waits for cmd_requestCreate and returns its realistic flight bool."""
    deadline = time.time() + timeout
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) >= 2 and f[0] == 1 and f[1] == CMD_REQUEST_CREATE:
            name, pos = mp.read_dotnet_string(f, 2)
            pos += 4  # max weight
            return f[pos] != 0
    raise AssertionError("%s wasn't put in a free-for-all" % player.name)


def heard_tags(player, seconds=1.5):
    """Tags of the other players the server announced to this one."""
    found = []
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) >= 2 and f[0] == 1 and f[1] == CMD_DISTRIBUTE_TAG:
            tag, _ = mp.read_dotnet_string(f, 2)
            found.append(tag)
    return found


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-ffa-")
    proc, output = acc.start_server(binary, port, data_dir)
    try:
        alice = mp.Player(port, "Alice")
        bob = mp.Player(port, "Bob")
        carol = mp.Player(port, "Carol")
        dave = mp.Player(port, "Dave")
        assert alice.flags & TWO_FFAS, "the server doesn't say it has two free-for-alls"

        print("A newer game joins the realistic free-for-all")
        alice.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0) + bytes([1])))
        assert joined_realistic(alice), "Alice wasn't given realistic flight"

        print("A newer game joins the classic free-for-all, and doesn't meet the realistic pilots")
        bob.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0) + bytes([0])))
        assert not joined_realistic(bob), "Bob wasn't given classic flight"
        assert alice.tag not in heard_tags(bob), "Bob (classic) was told about Alice (realistic)"

        print("An older game (no bool) joins the realistic one, with Alice")
        carol.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0)))
        assert joined_realistic(carol), "an older game wasn't given realistic flight"
        assert alice.tag in heard_tags(carol), "Carol wasn't told about Alice"

        print("A second classic pilot meets Bob")
        dave.send(mp.command(CMD_JOIN_FFA, struct.pack("<i", 0) + bytes([0])))
        assert not joined_realistic(dave), "Dave wasn't given classic flight"
        tags = heard_tags(dave)
        assert bob.tag in tags and alice.tag not in tags, "Dave heard %r" % tags
        print("PASS: realistic and classic free-for-alls")
    finally:
        acc.stop(proc, output)


if __name__ == "__main__":
    main()
