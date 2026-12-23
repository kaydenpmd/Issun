"""What the receiver sees from Flatpak's sandbox, checked in CI's throwaway container
with the Flatpak CI just built, installed.

Flatpak shows an app a file from outside only if the file was there when the sandbox
started. So while Discord or tailscaled isn't found, the receiver looks for them from a
new sandbox every 15 s, and exits with code 75 when a new sandbox finds more than its
own does (FlatpakSandbox.Unix.cs). The windows then start it again at once. This test
plays the window's part. It starts the receiver as the windows do, through flatpak-spawn,
and checks three things:

1. With no Discord and no tailscaled, the receiver keeps running.
2. When a fake Discord's socket and a fake tailscaled's folder appear after the receiver
   started, the receiver exits with 75, and started again, it connects to both.
3. When Discord starts again with a new socket at the same path, the receiver exits
   with 75 again, and started again, it connects to the new one.

It keeps Issun's rules. The receiver listens on a free port, never 8787. The only Discord
and tailscaled here are this test's fakes, and the receiver only reads from tailscaled.

Run as root, in a D-Bus session: dbus-run-session -- python3 sandbox_test.py
"""

import http.server
import json
import os
import queue
import shutil
import socket
import socketserver
import struct
import subprocess
import sys
import threading
import time
from pathlib import Path

APP = "io.github.kaydenpmd.Issun"
RESTART = 75
RUNTIME = Path(os.environ["XDG_RUNTIME_DIR"])
DISCORD_SOCKET = RUNTIME / "discord-ipc-0"
TAILSCALE_FOLDER = Path("/run/tailscale")
TAILSCALE_SOCKET = TAILSCALE_FOLDER / "tailscaled.sock"
# Inside the app's own folder, which every sandbox of the app has at the same path.
HOME = Path.home() / ".var" / "app" / APP / "sandbox-test"
DNS_NAME = "mypc.example-tailnet.ts.net"
STARTED = time.monotonic()


def say(line):
    print(f"{time.monotonic() - STARTED:7.2f} {line}", flush=True)


def fail(line):
    say(f"FAILED: {line}")
    raise SystemExit(1)


def wait_until(test, seconds):
    """test()'s first true value within seconds, or its last value."""
    deadline = time.monotonic() + seconds
    while True:
        value = test()
        if value or time.monotonic() >= deadline:
            return value
        time.sleep(0.5)


def free_port():
    """A port the system says is free. Tests never use 8787, the owner's receiver's."""
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        port = s.getsockname()[1]
    if port == 8787:
        fail("the system offered port 8787, which tests never use")
    return port


class FakeDiscord:
    """Discord's IPC socket: a frame is a little-endian op and length, then JSON. It
    answers a handshake with READY, as Discord does (FakeDiscordServer.cs)."""

    READY = {
        "cmd": "DISPATCH",
        "evt": "READY",
        "nonce": None,
        "data": {
            "v": 1,
            "config": {"cdn_host": "cdn.discordapp.com", "api_endpoint": "//discord.com/api", "environment": "production"},
            "user": {"id": "100000000000000001", "username": "example", "discriminator": "0", "global_name": "Example Person", "avatar": None, "bot": False, "flags": 0, "premium_type": 0},
        },
    }

    def __init__(self, path, name):
        self.path = path
        self.name = name
        self.handshakes = []
        self.activities = []
        self.connections = []
        self.server = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
        self.server.bind(str(path))
        self.server.listen()
        threading.Thread(target=self._accept, daemon=True).start()
        say(f"{name}: listening at {path}")

    def _accept(self):
        while True:
            try:
                connection, _ = self.server.accept()
            except OSError:
                return
            self.connections.append(connection)
            threading.Thread(target=self._serve, args=(connection,), daemon=True).start()

    def _serve(self, connection):
        try:
            while True:
                header = self._read(connection, 8)
                op, length = struct.unpack("<ii", header)
                body = json.loads(self._read(connection, length))
                if op == 0:
                    self.handshakes.append(body)
                    # Never the ID itself, which stays out of the repository and so
                    # out of its public logs (DiscordApplication.cs).
                    has_id = str(body.get("client_id", "")).isdigit()
                    say(f"{self.name}: handshake {'with' if has_id else 'without'} an application ID")
                    self._write(connection, 1, self.READY)
                elif op == 3:
                    self._write(connection, 4, body)
                elif op == 1 and body.get("cmd") == "SET_ACTIVITY":
                    say(f"{self.name}: SET_ACTIVITY")
                    activity = body.get("args", {}).get("activity")
                    self.activities.append(activity)
                    self._write(connection, 1, {"cmd": "SET_ACTIVITY", "data": activity, "evt": None, "nonce": body.get("nonce")})
        except (OSError, EOFError, ValueError):
            pass
        finally:
            connection.close()

    @staticmethod
    def _read(connection, size):
        data = b""
        while len(data) < size:
            chunk = connection.recv(size - len(data))
            if not chunk:
                raise EOFError
            data += chunk
        return data

    @staticmethod
    def _write(connection, op, message):
        body = json.dumps(message).encode()
        connection.sendall(struct.pack("<ii", op, len(body)) + body)

    def stop(self):
        """Stops as a Discord that quits does. close() alone doesn't wake the thread in
        accept(), which then takes one more connection to the deleted socket, from a
        sandbox that still shows it, as no Discord that has quit can (CI run
        51215508605). shutdown() wakes it."""
        try:
            self.server.shutdown(socket.SHUT_RDWR)
        except OSError:
            pass
        self.server.close()
        for connection in self.connections:
            try:
                connection.shutdown(socket.SHUT_RDWR)
            except OSError:
                pass
            connection.close()
        self.path.unlink(missing_ok=True)
        say(f"{self.name}: stopped, and its socket removed")


STATUS = {
    "Version": "1.106.7",
    "BackendState": "Running",
    "Self": {"HostName": "MyPC", "DNSName": DNS_NAME + ".", "OS": "linux", "Online": True,
             "CapMap": {"funnel": None, "https": None, "https://tailscale.com/cap/funnel-ports?ports=443,8443,10000": None}},
    "MagicDNSSuffix": "example-tailnet.ts.net",
    "CurrentTailnet": {"Name": "example-tailnet", "MagicDNSSuffix": "example-tailnet.ts.net", "MagicDNSEnabled": True},
    "CertDomains": [DNS_NAME],
}


class FakeTailscaled(socketserver.ThreadingMixIn, socketserver.UnixStreamServer):
    """tailscaled's LocalAPI, on its socket: Tailscale running, signed in, Funnel off.
    It answers the two reads Issun makes and records every request."""

    daemon_threads = True

    def __init__(self):
        TAILSCALE_FOLDER.mkdir(mode=0o755)
        self.requests = []
        super().__init__(str(TAILSCALE_SOCKET), FakeTailscaledHandler)
        os.chmod(TAILSCALE_SOCKET, 0o666)
        threading.Thread(target=self.serve_forever, daemon=True).start()
        say(f"fake tailscaled: listening at {TAILSCALE_SOCKET}")

    def stop(self):
        self.shutdown()
        self.server_close()
        shutil.rmtree(TAILSCALE_FOLDER, ignore_errors=True)


class FakeTailscaledHandler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        self.server.requests.append(("GET", self.path, self.headers.get("Host")))
        if self.path == "/localapi/v0/status?peers=false":
            self._answer(200, json.dumps(STATUS))
        elif self.path == "/localapi/v0/serve-config":
            self._answer(200, "null", etag="etag-1")
        else:
            self._answer(404, "not found")

    def do_POST(self):
        self.server.requests.append(("POST", self.path, self.headers.get("Host")))
        self._answer(403, "this test's tailscaled changes nothing")

    def _answer(self, status, body, etag=None):
        data = body.encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        if etag:
            self.send_header("Etag", etag)
        self.end_headers()
        self.wfile.write(data)

    def log_message(self, format, *args):
        say("fake tailscaled: " + format % args)


class Receiver:
    """The receiver, started as the windows start it: in a sandbox of its own, through
    flatpak-spawn, from inside the app's sandbox."""

    def __init__(self, name):
        self.name = name
        self.events = queue.Queue()
        self.snapshot = None
        self.process = subprocess.Popen(
            ["flatpak", "run", "--command=flatpak-spawn", APP, "--watch-bus", f"--env=ISSUN_HOME={HOME}", "/app/bin/issun-receiver"],
            stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, bufsize=1)
        threading.Thread(target=self._read, daemon=True).start()
        threading.Thread(target=self._read_errors, daemon=True).start()
        say(f"{name}: started, process {self.process.pid}")

    def _read(self):
        for line in self.process.stdout:
            try:
                event = json.loads(line)
            except ValueError:
                say(f"{self.name}: not JSON: {line.rstrip()}")
                continue
            if event.get("event") != "snapshot":
                # Issun's keys stay out of logs, a test's own throwaway key too.
                shown = dict(event, key="(the key)") if "key" in event else event
                say(f"{self.name}: {json.dumps(shown, ensure_ascii=False)[:300]}")
            self.events.put(event)

    def _read_errors(self):
        for line in self.process.stderr:
            say(f"{self.name} stderr: {line.rstrip()}")

    def wait_for(self, what, test, seconds):
        """Waits for a snapshot that passes test, and returns it. The last snapshot
        counts too, because the receiver sends one only when something changes, and
        one snapshot can answer two waits."""
        if self.snapshot is not None and test(self.snapshot):
            say(f"{self.name}: {what}")
            return self.snapshot
        deadline = time.monotonic() + seconds
        while time.monotonic() < deadline:
            try:
                event = self.events.get(timeout=0.5)
            except queue.Empty:
                if self.process.poll() is not None:
                    fail(f"{self.name} exited with {self.process.returncode} while waiting for {what}")
                continue
            if event.get("event") == "snapshot":
                self.snapshot = event
                if test(event):
                    say(f"{self.name}: {what}")
                    return event
        fail(f"{self.name}: no snapshot showed {what} within {seconds} s. The last: {json.dumps(self.snapshot)[:600]}")

    def wait_for_exit(self, seconds):
        try:
            return self.process.wait(timeout=seconds)
        except subprocess.TimeoutExpired:
            return None

    def quit(self):
        if self.process.poll() is None:
            self.process.stdin.close()
            code = self.wait_for_exit(15)
            if code is None:
                self.process.kill()
                fail(f"{self.name} didn't quit within 15 s of its input closing")
            say(f"{self.name}: quit with {code} when its input closed")


def log_lines():
    log = HOME / "issun.log"
    return log.read_text(errors="replace").splitlines() if log.exists() else []


def expect_log(fragment, seconds=10):
    """Waits for a line in issun.log. The receiver can write a line just after the
    snapshot that answered the test's last wait, as it did in CI run 51236363319."""
    lines = wait_until(lambda: [line for line in log_lines() if fragment in line], seconds)
    if not lines:
        fail(f"issun.log has no line with {fragment!r} after {seconds} s")
    say(f"issun.log: {lines[-1]}")


def start_helpers():
    """flatpak-spawn asks Flatpak's portal for the new sandbox. The container has no
    systemd and the session bus may not know where the helpers are, so start them."""
    helpers = []
    for name in ("flatpak-session-helper", "flatpak-portal"):
        for folder in ("/usr/libexec", "/usr/lib/flatpak", "/app/libexec", "/usr/lib"):
            path = Path(folder) / name
            if path.exists():
                helpers.append(subprocess.Popen([str(path)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL))
                say(f"started {path}")
                break
        else:
            say(f"{name} isn't in this container; the session bus may start it")
    time.sleep(2)
    return helpers


def main():
    say(f"runtime folder {RUNTIME}, test home {HOME}")
    if DISCORD_SOCKET.exists() or TAILSCALE_FOLDER.exists():
        fail("this container already has a Discord socket or a tailscaled folder")
    helpers = start_helpers()
    shutil.rmtree(HOME, ignore_errors=True)
    HOME.mkdir(parents=True)
    port = free_port()
    (HOME / "settings.json").write_text(json.dumps({"port": port}))
    say(f"the receiver listens on port {port}")

    discord = tailscaled = None
    try:
        first = Receiver("receiver 1")
        first.wait_for("Issun listening, with no Discord", lambda s: s["server"]["listening"] and s["discord"]["state"] != "connected", 30)
        first.wait_for("Tailscale not found", lambda s: s.get("tailscale") and not s["tailscale"]["installed"], 30)
        expect_log("[sandbox] in Flatpak's sandbox")
        if first.wait_for_exit(20) is not None:
            fail(f"receiver 1 exited with {first.process.returncode} while nothing was new")
        say("receiver 1 kept running while no sandbox could find Discord or tailscaled")

        discord = FakeDiscord(DISCORD_SOCKET, "fake Discord 1")
        tailscaled = FakeTailscaled()
        code = first.wait_for_exit(45)
        if code != RESTART:
            fail(f"receiver 1 didn't exit with {RESTART} after Discord and tailscaled appeared: {code}")
        say(f"receiver 1 exited with {RESTART}")
        expect_log("a new sandbox reaches Discord at")

        second = Receiver("receiver 2")
        second.wait_for("Discord connected", lambda s: s["discord"]["state"] == "connected", 30)
        second.wait_for("Tailscale running", lambda s: (s.get("tailscale") or {}).get("running") and s["tailscale"]["dnsName"] == DNS_NAME, 30)
        if not discord.handshakes:
            fail("fake Discord 1 got no handshake")

        discord.stop()
        second.wait_for("Discord disconnected", lambda s: s["discord"]["state"] != "connected", 30)
        discord = FakeDiscord(DISCORD_SOCKET, "fake Discord 2")
        code = second.wait_for_exit(45)
        if code != RESTART:
            fail(f"receiver 2 didn't exit with {RESTART} after Discord's socket was made again: {code}")
        say(f"receiver 2 exited with {RESTART}")

        third = Receiver("receiver 3")
        third.wait_for("Discord connected again", lambda s: s["discord"]["state"] == "connected", 30)
        if not discord.handshakes:
            fail("fake Discord 2 got no handshake")
        third.quit()

        changes = [r for r in tailscaled.requests if r[0] != "GET"]
        if changes:
            fail(f"the receiver asked tailscaled to change something: {changes}")
        hosts = {r[2] for r in tailscaled.requests}
        say(f"tailscaled got {len(tailscaled.requests)} requests, all reads, with Host {sorted(hosts)}")
        say("PASSED")
    finally:
        for fake in (discord, tailscaled):
            if fake:
                fake.stop()
        say("issun.log:")
        for line in log_lines():
            print("    " + line, flush=True)
        for helper in helpers:
            helper.terminate()


if __name__ == "__main__":
    sys.exit(main())
