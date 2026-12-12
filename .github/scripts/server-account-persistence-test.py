#!/usr/bin/env python3
"""Account saving test for the TDV server binary.

Checks that player accounts survive the server being killed outright (as when the computer crashes):
- a new account is on disk as soon as it is registered, not only when the server shuts down;
- a killed server keeps every account, not just the latest one;
- someone logging on with a taken call sign and another password is refused and nothing is overwritten;
- a damaged players.json (left empty by a crash) is replaced by the previous save in players.json.bak;
- a damaged players.json with no backup stops the server instead of starting with no accounts;
- plain "./TDVServer" with no options reads tdvserver.conf next to the program (a relative data-dir in it
  means relative to the file);
- with no data-dir set, accounts are kept next to the server program, wherever it is started from,
  but an older players.json in the current folder is still used.

Usage: server-account-persistence-test.py <path-to-TDVServer>
"""
import importlib.util
import json
import os
import shutil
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

REFUSED = acc.REFUSED


def launch(binary, port, data_dir=None, cwd=None, expect_running=True):
    env = {k: v for k, v in os.environ.items() if not k.startswith("TDV_")}
    if data_dir is not None:
        env["TDV_DATA_DIR"] = data_dir
    proc = subprocess.Popen(
        [binary, "--ports", str(port), "--bind", "127.0.0.1", "--log", "info,error"] + mp.EXTRA_ARGS,
        env=env, cwd=cwd, stdin=mp.STDIN, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
    output = []
    reader = threading.Thread(target=lambda: output.extend(proc.stdout), daemon=True)
    reader.start()
    deadline = time.time() + 30
    while True:
        if proc.poll() is not None:
            reader.join(5)
            if expect_running:
                raise RuntimeError("server exited early with code %d:\n%s" % (proc.returncode, "".join(output)))
            return proc, output
        try:
            mp.socket.create_connection(("127.0.0.1", port), timeout=2).close()
            break
        except OSError:
            if time.time() > deadline:
                raise RuntimeError("server did not start listening on port %d" % port)
            time.sleep(0.25)
    if not expect_running:
        proc.kill()
        raise AssertionError("server started but should have refused to:\n" + "".join(output))
    return proc, output


def crash(proc):
    """Kills the server with no chance to save, like a computer crash or closing its terminal window."""
    proc.kill()
    proc.wait(timeout=30)
    time.sleep(0.3)


def saved_names(data_dir):
    with open(os.path.join(data_dir, "players.json"), encoding="utf-8") as f:
        return sorted(p["Name"] for p in json.load(f))


def log_on(port, name, password):
    p = mp.Player(port, name, password)
    p.sock.close()
    return p.flags


def main():
    binary = os.path.abspath(sys.argv[1])
    port = mp.free_port()
    data_dir = tempfile.mkdtemp(prefix="tdv-persist-")
    proc, output = launch(binary, port, data_dir)
    try:
        print("Registering Alice and Bob, then checking they're on disk while the server is still running")
        log_on(port, "Alice", "alicepw")
        log_on(port, "Bob", "bobpw1")
        assert saved_names(data_dir) == ["Alice", "Bob"], saved_names(data_dir)

        print("Killing the server outright and starting it again")
        crash(proc)
        proc, output = launch(binary, port, data_dir)
        assert any("2 registered players" in line for line in output), "".join(output)
        log_on(port, "Alice", "alicepw")
        log_on(port, "Bob", "bobpw1")

        print("Registering Carol, then trying to take Alice's call sign with another password")
        log_on(port, "Carol", "carolpw")
        flags, message = acc.try_login(port, "alice", "notalice")
        print("  refused: %r" % message)
        assert flags & REFUSED and "taken" in message, (flags, message)
        flags, message = acc.try_login(port, " Alice ", "")
        assert flags & REFUSED and "registered" in message, (flags, message)
        assert saved_names(data_dir) == ["Alice", "Bob", "Carol"], saved_names(data_dir)
        log_on(port, "Alice", "alicepw")
        crash(proc)
        assert saved_names(data_dir) == ["Alice", "Bob", "Carol"], saved_names(data_dir)
        assert os.path.exists(os.path.join(data_dir, "players.json.bak")), os.listdir(data_dir)

        print("A crash left players.json empty: the server uses players.json.bak")
        open(os.path.join(data_dir, "players.json"), "wb").write(b"\0" * 64)
        proc, output = launch(binary, port, data_dir)
        print("".join(output))
        assert any("players.json was damaged" in line for line in output), "".join(output)
        assert any(name.startswith("players.json.damaged-") for name in os.listdir(data_dir)), os.listdir(data_dir)
        log_on(port, "Alice", "alicepw")
        log_on(port, "Bob", "bobpw1")
        crash(proc)
        assert "Alice" in saved_names(data_dir) and "Bob" in saved_names(data_dir), saved_names(data_dir)

        print("players.json damaged and no backup: the server refuses to start")
        os.remove(os.path.join(data_dir, "players.json.bak"))
        open(os.path.join(data_dir, "players.json"), "w").write("")
        proc, output = launch(binary, port, data_dir, expect_running=False)
        print("".join(output))
        assert proc.returncode != 0, proc.returncode
        assert os.path.getsize(os.path.join(data_dir, "players.json")) == 0, "the damaged file was written over"

        print("No data-dir set: accounts go next to the server program, whatever folder it's started from")
        program_dir = tempfile.mkdtemp(prefix="tdv-program-")
        copy = os.path.join(program_dir, os.path.basename(binary))
        shutil.copy2(binary, copy)
        elsewhere = tempfile.mkdtemp(prefix="tdv-elsewhere-")
        proc, output = launch(copy, port, cwd=elsewhere)
        log_on(port, "Dana", "danapw")
        crash(proc)
        assert saved_names(program_dir) == ["Dana"], os.listdir(program_dir)
        assert not os.path.exists(os.path.join(elsewhere, "players.json")), os.listdir(elsewhere)
        another = tempfile.mkdtemp(prefix="tdv-another-")
        proc, output = launch(copy, port, cwd=another)
        log_on(port, "Dana", "danapw")
        crash(proc)

        print("Plain ./TDVServer reads tdvserver.conf next to the program, and its data-dir")
        configured = os.path.join(program_dir, "saved")
        with open(os.path.join(program_dir, "tdvserver.conf"), "w") as f:
            f.write("# test config\ndata-dir = saved\n")
        proc, output = launch(copy, port, cwd=elsewhere)
        # Compare by folder name: on Windows the temp path can be a short 8.3 name (RUNNER~1) here but not in the log.
        conf = os.path.join(os.path.basename(program_dir), "tdvserver.conf")
        assert any("config=" in line and conf in line for line in output), "".join(output)
        log_on(port, "Erin", "erinpw")
        crash(proc)
        assert saved_names(configured) == ["Erin"], os.listdir(configured)
        os.remove(os.path.join(program_dir, "tdvserver.conf"))

        print("An older players.json in the current folder is still used")
        legacy = tempfile.mkdtemp(prefix="tdv-legacy-")
        shutil.copy2(os.path.join(program_dir, "players.json"), os.path.join(legacy, "players.json"))
        os.remove(os.path.join(program_dir, "players.json"))
        os.remove(os.path.join(program_dir, "players.json.bak")) if os.path.exists(os.path.join(program_dir, "players.json.bak")) else None
        proc, output = launch(copy, port, cwd=legacy)
        assert any("Using the current folder" in line for line in output), "".join(output)
        log_on(port, "Dana", "danapw")
        crash(proc)
        print("Account saving test passed.")
    except Exception:
        if proc.poll() is None:
            proc.kill()
        time.sleep(0.2)
        print("".join(output))
        raise


if __name__ == "__main__":
    main()
