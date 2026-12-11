#!/usr/bin/env python3
"""Smoke test for the TDV multiplayer server binary.

Starts the server non-interactively on a free port, logs in with a call sign the
way the game client does, checks the login response, then sends SIGTERM and
expects a clean exit with code 0.

Usage: server-smoke-test.py <path-to-TDVServer>
"""
import os
import signal
import socket
import struct
import subprocess
import sys
import tempfile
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


def recv_exact(sock, n):
    data = b""
    while len(data) < n:
        chunk = sock.recv(n - len(data))
        if not chunk:
            raise RuntimeError("server closed the connection")
        data += chunk
    return data


def main():
    binary = os.path.abspath(sys.argv[1])
    port = free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-smoke-")
    motd = "smoke test"
    proc = subprocess.Popen(
        [binary, "--ports", str(port), "--bind", "127.0.0.1", "--log", "info,error"] + EXTRA_ARGS,
        env={**os.environ, "TDV_DATA_DIR": data_dir, "TDV_MOTD": motd},
        stdin=STDIN, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
    try:
        deadline = time.time() + 30
        while True:
            if proc.poll() is not None:
                raise RuntimeError("server exited early with code %d" % proc.returncode)
            try:
                sock = socket.create_connection(("127.0.0.1", port), timeout=2)
                break
            except OSError:
                if time.time() > deadline:
                    raise RuntimeError("server did not start listening on port %d" % port)
                time.sleep(0.25)

        with sock:
            sock.settimeout(10)
            # Call sign, protocol version (CSCommon.protocolVersion), password (blank: guest).
            payload = dotnet_string("SmokeTester") + struct.pack("<i", 3) + dotnet_string("")
            sock.sendall(struct.pack("<I", len(payload)) + payload)
            size = struct.unpack("<I", recv_exact(sock, 4))[0]
            body = recv_exact(sock, size)
            flags = struct.unpack("<i", body[:4])[0]
            tag, pos = read_dotnet_string(body, 4)
            day_msg, _ = read_dotnet_string(body, pos)
            assert flags & 16, "serverAssignedTag flag missing (flags=%d)" % flags
            assert flags & 64, "messageOfTheDay flag missing (flags=%d)" % flags
            assert flags & 128, "realisticFlight flag missing (flags=%d)" % flags
            assert len(tag) == 36, "unexpected server tag %r" % tag
            assert day_msg == motd, "unexpected message of the day %r" % day_msg
            assert flags & 1024, "guest flag missing for a login without a password (flags=%d)" % flags
            print("Login OK: flags=%d tag=%s motd=%r" % (flags, tag, day_msg))

        # A game from before protocol 2 sends only its call sign and must be told to update.
        with socket.create_connection(("127.0.0.1", port), timeout=10) as old:
            payload = dotnet_string("OldGame")
            old.sendall(struct.pack("<I", len(payload)) + payload)
            size = struct.unpack("<I", recv_exact(old, 4))[0]
            body = recv_exact(old, size)
            flags = struct.unpack("<i", body[:4])[0]
            assert flags & 32, "older game was not asked to update (flags=%d)" % flags
            print("Older game asked to update: flags=%d" % flags)
            time.sleep(1)

        stop_server(proc)
        out, _ = proc.communicate(timeout=30)
        print(out)
        if proc.returncode != 0:
            raise RuntimeError("server exited with code %d after being asked to stop" % proc.returncode)
        logs = [f for f in os.listdir(data_dir) if f.startswith("log") and f.endswith(".log")]
        assert logs, "no log file written to data dir %s" % data_dir
        assert os.path.exists(os.path.join(data_dir, "settings")), "settings file not saved"
        print("Smoke test passed. Data dir contents: %s" % sorted(os.listdir(data_dir)))
    except Exception:
        if proc.poll() is None:
            proc.kill()
        out, _ = proc.communicate()
        print(out)
        raise


if __name__ == "__main__":
    main()
