#!/usr/bin/env python3
"""Voice chat test for the TDV server binary.

Logs in three fake players. Alice and Bob talk to the server over UDP; Carol's UDP is "blocked" (she never
sends any), so she must get voice over her TCP game connection instead. Checks that:

  * the login response offers voice chat and carries a voice token,
  * the server answers a UDP hello, and ignores packets with a wrong token,
  * voice sent over UDP reaches lobby players over UDP, or over TCP when their UDP isn't working,
  * voice sent over TCP (the fallback) reaches the others too,
  * in a game, voice goes to the other pilots and not to players still in the lobby,
  * the server still shuts down cleanly.

Usage: server-voice-test.py <path-to-TDVServer>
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

WINDOWS = os.name == "nt"
EXTRA_ARGS = ["--interactive", "true"] if WINDOWS else []
STDIN = subprocess.PIPE if WINDOWS else subprocess.DEVNULL

PROTOCOL_VERSION = 4
CMD_JOIN_FFA = 9
CMD_VOICE = 41
FLAG_TAG, FLAG_VOICE = 16, 256
UDP_HELLO, UDP_VOICE = 1, 2


def stop_server(proc):
    if WINDOWS:
        proc.stdin.write("exit\n")
        proc.stdin.flush()
    else:
        proc.send_signal(signal.SIGTERM)


def free_port():
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


def dotnet_string(text):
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


def frame(payload):
    return struct.pack("<I", len(payload)) + payload


def command(cmd, args=b""):
    return frame(bytes([1, cmd]) + args)


def voice_frames(frames):
    out = bytes([len(frames)])
    for f in frames:
        out += struct.pack("<H", len(f)) + f
    return out


class Player:
    def __init__(self, port, name, use_udp):
        self.name = name
        self.port = port
        self.sock = socket.create_connection(("127.0.0.1", port), timeout=10)
        self.sock.sendall(frame(dotnet_string(name) + struct.pack("<i", PROTOCOL_VERSION) + dotnet_string("")))  # blank password: guest
        body = self._read_frame()
        flags = struct.unpack("<i", body[:4])[0]
        assert flags & FLAG_TAG, "%s: no server tag (flags=%d)" % (name, flags)
        assert flags & FLAG_VOICE, "%s: server doesn't offer voice chat (flags=%d)" % (name, flags)
        self.tag, pos = read_dotnet_string(body, 4)
        _, pos = read_dotnet_string(body, pos)  # message of the day
        if flags & 2048:
            _, pos = read_dotnet_string(body, pos)  # account note
        self.token = struct.unpack("<Q", body[pos:pos + 8])[0]
        assert self.token != 0, "%s: no voice token" % name
        self.tcp_voice = queue.Queue()
        self.udp_voice = queue.Queue()
        self.hello_acks = queue.Queue()
        threading.Thread(target=self._reader, daemon=True).start()
        self.udp = None
        if use_udp:
            self.udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            self.udp.connect(("127.0.0.1", port))
            threading.Thread(target=self._udp_reader, daemon=True).start()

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
                f = self._read_frame()
                if len(f) >= 2 and f[0] == 1 and f[1] == CMD_VOICE:
                    tag, pos = read_dotnet_string(f, 2)
                    seq = struct.unpack("<H", f[pos:pos + 2])[0]
                    self.tcp_voice.put((tag, seq, f[pos + 2:]))
        except (OSError, ConnectionError):
            pass

    def _udp_reader(self):
        while True:
            try:
                d = self.udp.recv(2048)
            except OSError:
                return
            if d[:1] == bytes([UDP_HELLO]):
                self.hello_acks.put(True)
            elif d[:1] == bytes([UDP_VOICE]):
                seq = struct.unpack("<H", d[1:3])[0]
                tag, pos = read_dotnet_string(d, 3)
                self.udp_voice.put((tag, seq, d[pos:]))

    def hello(self, token=None, answered=None):
        """Says hello; answered is whether the server's answers arrive (older games don't say)."""
        self.udp.send(bytes([UDP_HELLO]) + struct.pack("<Q", self.token if token is None else token)
                      + (b"" if answered is None else bytes([answered])))

    def send_udp_voice(self, seq, frames):
        self.udp.send(bytes([UDP_VOICE]) + struct.pack("<QH", self.token, seq) + voice_frames(frames))

    def send_tcp_voice(self, seq, frames):
        self.sock.sendall(command(CMD_VOICE, struct.pack("<H", seq) + voice_frames(frames)))

    def send(self, data):
        self.sock.sendall(data)


def expect(q, what, timeout=5):
    try:
        return q.get(timeout=timeout)
    except queue.Empty:
        raise AssertionError("timed out waiting for " + what)


def expect_nothing(q, what, timeout=1.5):
    try:
        item = q.get(timeout=timeout)
    except queue.Empty:
        return
    raise AssertionError("did not expect " + what + ", got " + repr(item))


def main():
    binary = os.path.abspath(sys.argv[1])
    port = free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-voice-")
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

        alice = Player(port, "Alice", True)
        bob = Player(port, "Bob", True)
        carol = Player(port, "Carol", False)
        time.sleep(0.5)

        alice.hello(token=alice.token ^ 0x5555)
        expect_nothing(alice.hello_acks, "an answer to a wrong voice token")
        for p in (alice, bob):
            p.hello()
            expect(p.hello_acks, p.name + "'s UDP hello to be answered")
        print("UDP hello answered; wrong token ignored")

        frames = [b"\x01\x02\x03", b"\x04" * 40, b"\x05" * 60]
        alice.send_udp_voice(7, frames)
        tag, seq, payload = expect(bob.udp_voice, "Alice's voice at Bob over UDP")
        assert (tag, seq, payload) == (alice.name, 7, voice_frames(frames)), (tag, seq, payload)
        tag, seq, payload = expect(carol.tcp_voice, "Alice's voice at Carol over TCP")
        assert (tag, seq, payload) == (alice.name, 7, voice_frames(frames)), (tag, seq, payload)
        expect_nothing(alice.udp_voice, "Alice to hear herself")
        expect_nothing(bob.tcp_voice, "Bob to get voice over TCP when his UDP works", 0.5)
        print("Lobby: UDP voice reached Bob over UDP and Carol over TCP")

        carol.send_tcp_voice(300, [b"\x09" * 20])
        for p in (alice, bob):
            tag, seq, payload = expect(p.udp_voice, "Carol's TCP voice at " + p.name)
            assert (tag, seq, payload) == (carol.name, 300, voice_frames([b"\x09" * 20])), (tag, seq, payload)
        print("Lobby: TCP voice reached the UDP players")

        # Dave's firewall lets his packets out but the server's not in, until he says that the answers arrive.
        dave = Player(port, "Dave", True)
        dave.hello(answered=False)
        expect(dave.hello_acks, "Dave's UDP hello to be answered")
        alice.send_udp_voice(301, frames)
        expect(dave.tcp_voice, "Alice's voice at Dave over TCP, as he can't get UDP")
        expect_nothing(dave.udp_voice, "Dave to be sent voice over UDP", 0.5)
        dave.hello(answered=True)
        expect(dave.hello_acks, "Dave's second hello to be answered")
        alice.send_udp_voice(302, frames)
        expect(dave.udp_voice, "Alice's voice at Dave over UDP")
        dave.hello(answered=False)
        expect(dave.hello_acks, "Dave's third hello to be answered")
        alice.send_udp_voice(303, frames)
        expect(dave.tcp_voice, "Alice's voice at Dave over TCP once his UDP stops working")
        for p in (bob, carol):
            q = p.udp_voice if p.udp else p.tcp_voice
            for _ in range(3):
                expect(q, "Alice's voice at " + p.name)
        print("Lobby: a player who can't receive UDP gets voice over TCP")

        # Alice and Bob go flying in the free-for-all; Carol stays in the lobby.
        for p in (alice, bob):
            p.send(command(CMD_JOIN_FFA, struct.pack("<i", 0)))
        time.sleep(1.5)
        alice.send_udp_voice(8, frames)
        tag, seq, _ = expect(bob.udp_voice, "Alice's voice at Bob in the game")
        assert (tag, seq) == (alice.name, 8), (tag, seq)
        expect_nothing(carol.tcp_voice, "Carol in the lobby to hear a pilot")
        bob.send_tcp_voice(9, frames)
        tag, seq, _ = expect(alice.udp_voice, "Bob's TCP voice at Alice in the game")
        assert (tag, seq) == (bob.name, 9), (tag, seq)
        print("Game: voice reached the other pilot and not the lobby")

        stop_server(proc)
        proc.wait(timeout=30)
        time.sleep(0.5)
        print("".join(output))
        if proc.returncode != 0:
            raise RuntimeError("server exited with code %d after being asked to stop" % proc.returncode)
        assert any("Voice chat listening on UDP port" in line for line in output), "no UDP listening message"
        print("Voice chat test passed.")
    finally:
        if proc.poll() is None:
            proc.kill()
            proc.wait()


if __name__ == "__main__":
    main()
