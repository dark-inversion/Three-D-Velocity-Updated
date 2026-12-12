#!/usr/bin/env python3
"""Encrypted connections test for the TDV server binary.

The server makes its own key the first time it starts and keeps it, games that encrypt (TLS) and older games that
don't can play together, and with allow-unencrypted = false only encrypting games may log on.

Usage: server-encryption-test.py <path-to-TDVServer>
"""
import importlib.util
import os
import queue
import socket
import ssl
import struct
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
s = mp.dotnet_string


def tls_socket(port):
    raw = socket.create_connection(("127.0.0.1", port), timeout=10)
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
    # The server's certificate is its own (self-signed); games recognise it by its key instead.
    context.check_hostname = False
    context.verify_mode = ssl.CERT_NONE
    return context.wrap_socket(raw)


class TlsPlayer(mp.Player):
    """Like mp.Player, but over an encrypted connection, as current games connect."""

    def __init__(self, port, name, password=""):
        self.name = name
        self.sock = tls_socket(port)
        self.cert = self.sock.getpeercert(binary_form=True)
        self.sock.sendall(mp.frame(mp.login_payload(name, password)))
        body = self._read_frame()
        self.flags = struct.unpack("<i", body[:4])[0]
        if not self.flags & 16:
            message, _ = mp.read_dotnet_string(body, 4)
            raise mp.LoginRefused("%s: login refused (flags=%d): %s" % (name, self.flags, message))
        self.tag, _ = mp.read_dotnet_string(body, 4)
        self.frames = queue.Queue()
        self.closed = False
        self.lock = threading.Lock()
        threading.Thread(target=self._reader, daemon=True).start()


def chats(player, seconds=3):
    out = []
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            f = player.frames.get(timeout=0.2)
        except queue.Empty:
            continue
        if len(f) > 3 and f[0] == 1 and f[1] == CMD_CHAT:
            out.append(mp.read_dotnet_string(f, 3)[0])
    return out


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-encryption-")
    proc, output = acc.start_server(binary, port, data_dir)
    try:
        time.sleep(0.5)
        assert any("Made a new encryption key" in line and "Fingerprint:" in line for line in output), "no new key reported"
        assert os.path.exists(os.path.join(data_dir, "tdvserver-key.pfx")), "the key wasn't saved in the data folder"

        print("An encrypting game and an older game chat together")
        new_game = TlsPlayer(port, "Alice", "alicepw")
        old_game = mp.Player(port, "Bob", "bobpw1")
        first_cert = new_game.cert
        assert first_cert, "no certificate"
        time.sleep(0.5)
        old_game.drain()
        new_game.send(mp.command(CMD_CHAT, b"\x00" + s("hello from the new game")))
        heard = chats(old_game)
        assert any("hello from the new game" in h for h in heard), heard
        new_game.drain()
        old_game.send(mp.command(CMD_CHAT, b"\x00" + s("hello from the old game")))
        heard = chats(new_game)
        assert any("hello from the old game" in h for h in heard), heard
        new_game.sock.close()
        old_game.sock.close()
        time.sleep(0.5)
        acc.stop(proc, output)

        print("After a restart the key is the same, and allow-unencrypted = false turns older games away")
        proc, output = acc.start_server(binary, port, data_dir, ["--allow-unencrypted", "false"])
        time.sleep(0.5)
        assert any("Encryption key:" in line for line in output), "the saved key wasn't used"
        new_game = TlsPlayer(port, "Alice", "alicepw")
        assert new_game.cert == first_cert, "the server's certificate changed after a restart"
        flags, message = acc.try_login(port, "Bob", "bobpw1")
        assert flags & acc.REFUSED and "encrypted" in message, (flags, message)
        new_game.sock.close()
        time.sleep(0.5)
        acc.stop(proc, output)
        print("Encryption test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
        time.sleep(0.2)
        print("".join(output))
        raise


if __name__ == "__main__":
    main()
