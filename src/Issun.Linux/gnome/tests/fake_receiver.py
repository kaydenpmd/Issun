"""A stand-in for issun-receiver, for test_receiver.py: it speaks the receiver's
protocol (ReceiverLoop.cs) over standard input and output, binds nothing and reaches
nothing. Its first argument says how it behaves:

  normal          hello, settings and a snapshot, then answers commands until its
                  input closes
  already         says another receiver is running, and exits with 3
  crash           hello, then exits with 1
  sandbox         hello, then exits with 75, as a receiver that wants a new sandbox does
  linger          like normal, but stays 30 s after its input closes, until SIGTERM

The KDE window's tests (kde/tests/tst_receiver.cpp) use it too.
"""

import json
import signal
import sys
import time

KEY = "test-key-0123456789abcdefghijklmn"


def send(event):
    print(json.dumps(event), flush=True)


def snapshot(track=None):
    return {
        "event": "snapshot", "track": track, "artworkUrl": None, "explicit": False, "lastCheckinAt": 0,
        "phoneSilent": False, "phoneVersion": None, "sourceName": None, "diagSummary": None,
        "discord": {"state": "disconnected", "detail": "Discord isn’t running. Open the Discord desktop app and Issun will connect by itself."},
        "server": {"listening": True, "port": 48123, "error": None, "portUnavailable": False},
        "tailscale": None, "endpointUrl": None,
    }


def main(mode):
    if mode == "already":
        send({"event": "alreadyRunning"})
        sys.exit(3)
    send({"event": "hello", "version": "2026.12.22-dev", "commit": "local", "process": 1, "firstRun": True,
          "logFile": "/tmp/issun-test/issun.log", "settingsFile": "/tmp/issun-test/settings.json"})
    if mode == "crash":
        sys.exit(1)
    if mode == "sandbox":
        sys.exit(75)
    send({"event": "settings", "key": KEY, "port": 48123, "publicRead": False})
    send(snapshot())
    if mode == "linger":
        signal.signal(signal.SIGTERM, lambda *_: sys.exit(143))
    for line in sys.stdin:
        command = json.loads(line)
        op = command.get("op")
        if op == "log":
            print(f"log: {command['line']}", file=sys.stderr, flush=True)
        elif op == "quit":
            break
        elif op == "newKey":
            send({"event": "settings", "key": KEY[::-1], "port": 48123, "publicRead": False})
            send({"event": "reply", "id": command["id"], "ok": True})
        elif op == "uptimeSummary":
            send({"event": "reply", "id": command["id"], "ok": True, "text": "no check-ins"})
        elif op == "enableFunnel":
            send({"event": "reply", "id": command["id"], "ok": False, "output": "Tailscale isn’t signed in."})
        else:
            send({"event": "reply", "id": command.get("id"), "ok": False, "error": f"unknown command {op}"})
    if mode == "linger":
        time.sleep(30)


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "normal")
