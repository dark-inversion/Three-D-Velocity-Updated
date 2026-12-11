#!/usr/bin/env python3
"""Multiplayer robustness test for the TDV server binary.

Puts two players in the free-for-all, has one of them stream position updates,
then breaks things the way real players and networks do:

  * a pilot's connection is reset mid-flight (game crash, Wi-Fi drop),
  * a lobby player sends a malformed command,
  * a connection announces an absurd packet size,
  * a connection closes half-way through a packet header.

Each of these used to be able to end the game for everyone or stop the server.
The test passes if, afterwards, the remaining pilot still gets answers from the
game, a new player can still log in and use the lobby, and the server still
exits cleanly on SIGTERM.

Usage: server-multiplayer-test.py <path-to-TDVServer>
"""
import os
import queue
import signal
import socket
import struct
import subprocess
import sys
import tempfile
import threading
import time


# Windows has no SIGTERM to send, so there the server reads its "exit" admin command from stdin instead.
WINDOWS = os.name == "nt"
EXTRA_ARGS = ["--interactive", "true"] if WINDOWS else []
STDIN = subprocess.PIPE if WINDOWS else subprocess.DEVNULL


def stop_server(proc):
    """Ask the server to shut down cleanly: SIGTERM on Linux and macOS, the "exit" command on Windows."""
    if WINDOWS:
        proc.stdin.write("exit\n")
        proc.stdin.flush()
    else:
        proc.send_signal(signal.SIGTERM)

CMD_JOIN_FFA = 9
CMD_WHOIS = 15
CMD_RESP = 37
CMD_CHAT = 7
# Must match CSCommon.protocolVersion; the server turns away older games.
PROTOCOL = 4


def free_port():
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


def dotnet_string(text):
    """Encode a string like .NET BinaryWriter.Write(string): 7-bit length prefix + UTF-8."""
    data = text.encode("utf-8")
    n, prefix = len(data), bytearray()
    while n >= 0x80:
        prefix.append((n & 0x7F) | 0x80)
        n >>= 7
    prefix.append(n)
    return bytes(prefix) + data


def read_dotnet_string(buf, pos):
    n, shift = 0, 0
    while True:
        b = buf[pos]
        pos += 1
        n |= (b & 0x7F) << shift
        if not b & 0x80:
            break
        shift += 7
    return buf[pos:pos + n].decode("utf-8"), pos + n


def login_payload(name, password=""):
    """What the game sends to log on: call sign, protocol version, password (blank for a guest)."""
    return dotnet_string(name) + struct.pack("<i", PROTOCOL) + dotnet_string(password)


def frame(payload):
    return struct.pack("<I", len(payload)) + payload


# Older name for PROTOCOL, used by other tests.
PROTOCOL_VERSION = PROTOCOL


def command(cmd, args=b""):
    return frame(bytes([1, cmd]) + args)


class LoginRefused(Exception):
    pass


class Player:
    """A fake game client: logs in, then collects every frame the server sends on a background thread."""

    def __init__(self, port, name, password=""):
        self.name = name
        self.sock = socket.create_connection(("127.0.0.1", port), timeout=10)
        self.sock.sendall(frame(login_payload(name, password)))
        body = self._read_frame()
        flags = struct.unpack("<i", body[:4])[0]
        self.flags = flags
        if not flags & 16:
            message, _ = read_dotnet_string(body, 4)
            raise LoginRefused("%s: login refused (flags=%d): %s" % (name, flags, message))
        self.tag, _ = read_dotnet_string(body, 4)
        self.frames = queue.Queue()
        self.closed = False
        self.lock = threading.Lock()
        threading.Thread(target=self._reader, daemon=True).start()

    def _recv_exact(self, n):
        data = b""
        while len(data) < n:
            chunk = self.sock.recv(n - len(data))
            if not chunk:
                raise ConnectionError("server closed the connection")
            data += chunk
        return data

    def _read_frame(self):
        size = struct.unpack("<I", self._recv_exact(4))[0]
        return self._recv_exact(size)

    def _reader(self):
        self.sock.settimeout(None)
        try:
            while True:
                self.frames.put(self._read_frame())
        except OSError:
            self.closed = True
        except ConnectionError:
            self.closed = True

    def send(self, data):
        with self.lock:
            self.sock.sendall(data)

    def drain(self):
        while not self.frames.empty():
            self.frames.get_nowait()

    def wait_for_response(self, timeout):
        """Waits for a cmd_resp frame, the server's answer to a request."""
        deadline = time.time() + timeout
        while time.time() < deadline:
            try:
                f = self.frames.get(timeout=0.2)
            except queue.Empty:
                if self.closed:
                    return None
                continue
            if len(f) >= 2 and f[0] == 1 and f[1] == CMD_RESP:
                return f
        return None

    def reset(self):
        """Closes with a TCP reset instead of a normal close, like a crashed game or dropped network."""
        self.sock.setsockopt(socket.SOL_SOCKET, socket.SO_LINGER, struct.pack("ii", 1, 0))
        self.sock.close()


def position_update(tag, tick):
    """An aircraft state update in the same layout Client.completeBuild() produces (type 2, no fields)."""
    body = dotnet_string(tag) + struct.pack("<H", 2)
    body += bytes([1]) + struct.pack("<i", 100)       # damage
    body += bytes([2]) + struct.pack("<i", tick % 360)  # direction
    body += struct.pack("<h", 0)                       # no custom actions
    total = 1 + 4 + len(body)
    return frame(struct.pack("<bI", 2, total) + body)


def main():
    binary = os.path.abspath(sys.argv[1])
    port = free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-mp-")
    proc = subprocess.Popen(
        [binary, "--ports", str(port), "--bind", "127.0.0.1", "--log", "info,error"] + EXTRA_ARGS,
        env={**os.environ, "TDV_DATA_DIR": data_dir},
        stdin=STDIN, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
    output = []
    threading.Thread(target=lambda: output.extend(proc.stdout), daemon=True).start()
    try:
        deadline = time.time() + 30
        while True:
            if proc.poll() is not None:
                raise RuntimeError("server exited early with code %d" % proc.returncode)
            try:
                socket.create_connection(("127.0.0.1", port), timeout=2).close()
                break
            except OSError:
                if time.time() > deadline:
                    raise RuntimeError("server did not start listening on port %d" % port)
                time.sleep(0.25)

        alice = Player(port, "Alice")
        bob = Player(port, "Bob")
        carol = Player(port, "Carol")
        time.sleep(0.5)

        # Alice and Bob enter the free-for-all as pilots.
        for p in (alice, bob):
            p.send(command(CMD_JOIN_FFA, struct.pack("<i", 0)))
        time.sleep(1.5)

        stop = threading.Event()

        def fly():
            tick = 0
            while not stop.is_set():
                try:
                    alice.send(position_update(alice.tag, tick))
                except OSError:
                    return
                tick += 1
                time.sleep(0.05)

        flyer = threading.Thread(target=fly, daemon=True)
        flyer.start()
        time.sleep(1)

        print("Resetting Bob's connection mid-flight")
        bob.reset()
        time.sleep(3)

        print("Sending a malformed chat command from the lobby")
        carol.send(command(CMD_CHAT, b"\x01"))  # says "private" but has no recipient or text
        time.sleep(1)

        print("Sending an absurd packet size")
        with socket.create_connection(("127.0.0.1", port), timeout=10) as s:
            s.sendall(frame(login_payload("Dave")))
            s.recv(4096)
            s.sendall(struct.pack("<I", 0xFFFFFFF0) + b"\x01")
            time.sleep(1)

        print("Closing a connection half-way through a packet header")
        with socket.create_connection(("127.0.0.1", port), timeout=10) as s:
            s.sendall(frame(login_payload("Erin")))
            s.recv(4096)
            s.sendall(b"\x05\x00")
        time.sleep(2)

        stop.set()
        flyer.join(timeout=5)
        assert proc.poll() is None, "server exited during the test"

        # Alice should still be in a working game.
        alice.drain()
        alice.send(command(CMD_WHOIS))
        assert alice.wait_for_response(10) is not None, "the game stopped answering Alice after Bob's connection reset"
        print("Alice's game still answers")

        # The lobby should still work for someone new.
        frank = Player(port, "Frank")
        time.sleep(0.5)
        frank.send(command(CMD_WHOIS))
        assert frank.wait_for_response(10) is not None, "the lobby stopped answering after the bad connections"
        print("Lobby still answers a new player")

        stop_server(proc)
        proc.wait(timeout=30)
        time.sleep(0.5)
        print("".join(output))
        if proc.returncode != 0:
            raise RuntimeError("server exited with code %d after being asked to stop" % proc.returncode)
        print("Multiplayer robustness test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
            proc.wait()
        time.sleep(0.5)
        print("".join(output))
        raise


if __name__ == "__main__":
    main()
