"""The GNOME window's words, worked out from what the receiver reports, with the
rules of the Mac app's StatusText.swift and PairingCode.swift. Nothing here needs
GTK, so the tests run it with Python alone.

GNOME's rules (the interface-text rulebook's GNOME section): a banner has one
short title in the informal heading style, so each problem has a summary for its
banner and its whole explanation for the dialog its Show Details button opens. Text
of one sentence has no period. Apostrophes and quotation marks are curly. The
receiver's own sentences come curled on Linux (ReceiverEvents.Prose).
"""

import json
import re
from dataclasses import dataclass
from datetime import datetime
from urllib.parse import urlsplit

SUMMARY_LIMIT = 60


@dataclass(frozen=True)
class Problem:
    """Something that stops Issun from working: a short summary for the banner,
    the explanation with what to do, and what the banner's button does."""

    summary: str
    text: str
    # "funnel" turns Funnel on, "details" opens the explanation, "none" has no button.
    action: str = "details"


def present(text):
    """The text without spaces round it, or None for none at all."""
    text = (text or "").strip()
    return text or None


def summarize(text, fallback):
    """The first sentence of text, cut at a colon, for a banner, or fallback when
    that's too long for one line. "Discord isn’t running. Open the Discord desktop
    app…" gives "Discord isn’t running"."""
    first = re.split(r"(?<=[.:])\s", text.strip(), maxsplit=1)[0].rstrip(".:")
    return first if 0 < len(first) <= SUMMARY_LIMIT else fallback


def _with_details(summary, text):
    """A problem whose button shows the explanation, when it says more than the summary."""
    more = text.rstrip(".") != summary
    return Problem(summary, text, "details" if more else "none")


def discord_problem(discord, showing):
    """Why Discord isn't connected. None while it is, and before Issun's first try.
    While Issun tries again, the problem on show stays, as on the Mac."""
    state = discord.get("state")
    if state == "connected":
        return None
    if state == "connecting":
        return showing
    detail = present(discord.get("detail"))
    return _with_details(summarize(detail, "Discord isn’t connected"), detail) if detail else None


def receiver_problem(server, settings_file):
    """Why the receiver isn't listening, and how to change the port when the port
    is why. Only the settings file changes the port, as on Windows and the Mac."""
    if server.get("listening"):
        return None
    error = present(server.get("error"))
    if not error:
        return None
    summary = summarize(error, f"Issun isn’t listening on port {server.get('port')}")
    if server.get("portUnavailable") and settings_file:
        error += f" To use another port, quit Issun, change “port” in {settings_file}, and open Issun again."
    return _with_details(summary, error)


def funnel_reaches_issun(t):
    return bool(t.get("funnelOn") and t.get("funnelTargetsPort"))


def clean(t):
    """Funnel reaches Issun with nothing to add."""
    return funnel_reaches_issun(t) and present(t.get("detail")) is None


def tailscale_sentence(t, port):
    """Tailscale's state as a sentence, for the problem and the setup dialog."""
    if t is None:
        return "Checking…"
    detail = present(t.get("detail"))
    if funnel_reaches_issun(t):
        return detail or f"Funnel is on for port {port}"
    plain = ("Tailscale isn’t installed" if not t.get("installed")
             else "Tailscale isn’t running, or this computer isn’t signed in" if not t.get("running")
             else "Funnel is off, so nothing outside your tailnet can reach this computer" if not t.get("funnelOn")
             else f"Funnel is on, but not pointed at port {port}")
    return detail or plain


def offer_funnel(t):
    """Whether to offer Turn On Funnel: whenever Funnel isn't cleanly reaching
    Issun, once Tailscale is installed and signed in."""
    return bool(t and t.get("installed") and t.get("running") and not clean(t))


def tailscale_problem(t, port):
    """What Tailscale still needs. None while Funnel reaches Issun with nothing to
    add, and before Issun has asked Tailscale. The summaries are the Mac menu's
    short states. The banner's button turns Funnel on only when Tailscale said
    nothing more, because a detail can warn that Turn On Funnel replaces another
    route. Then the button shows the detail, and its dialog offers Turn On Funnel."""
    if t is None or clean(t):
        return None
    if funnel_reaches_issun(t):
        summary = "Funnel is temporary"
    elif not t.get("installed"):
        # In the sandbox, a stopped tailscaled looks the same as none at all.
        summary = "Issun can’t find Tailscale"
    elif not t.get("running"):
        summary = "Tailscale isn’t connected"
    elif not t.get("funnelOn"):
        summary = "Funnel is off"
    else:
        summary = "Funnel isn’t set up for Issun"
    plain = offer_funnel(t) and present(t.get("detail")) is None
    return Problem(summary, tailscale_sentence(t, port), "funnel" if plain else "details")


def problems(snapshot, showing, settings_file):
    """Every problem there is now, by name, from a snapshot. showing is the last
    result, which keeps Discord's problem on show while Issun tries again."""
    server = snapshot["server"]
    return {
        "discord": discord_problem(snapshot["discord"], showing.get("discord")),
        "receiver": receiver_problem(server, settings_file),
        "tailscale": tailscale_problem(snapshot.get("tailscale"), server.get("port")),
    }


def source_connected(snapshot):
    """Whether a source is checking in, for the Status row."""
    return bool(snapshot and snapshot.get("lastCheckinAt", 0) > 0 and not snapshot.get("phoneSilent"))


STATUS_LIMIT = 95


def clock(at, twelve_hour):
    """A time as GNOME Shell's clock shows one, by the desktop's clock-format: 9:14 PM
    with 12 hours and 21:14 with 24."""
    if twelve_hour:
        return f"{at.hour % 12 or 12}:{at.minute:02} {'AM' if at.hour < 12 else 'PM'}"
    return f"{at.hour:02}:{at.minute:02}"


def moment(at, now, twelve_hour):
    """A past moment as Windows' TimeText.Moment writes one: the time today, and the month
    and day before it on another day, such as September 20, 9:14 PM. The month is the
    locale's, as in a GNOME app with no translation."""
    time = clock(at, twelve_hour)
    return time if at.date() == now.date() else f"{at.strftime('%B')} {at.day}, {time}"


def status_line(snapshot, receiver_problem_text=None, twelve_hour=True, now=None):
    """The line GNOME Shell shows under Issun in Background Apps: what's playing,
    otherwise the thing most worth knowing, in the order and words of Windows' tray
    tooltip (TrayText.cs). The Background portal asks for fewer than 96 characters."""
    if receiver_problem_text:
        line = receiver_problem_text
    elif snapshot is None:
        line = "Starting"
    elif snapshot.get("track"):
        track = snapshot["track"]
        line = f"{track.get('title', '')} · {track.get('artist', '')}"
    elif not snapshot["server"].get("listening"):
        line = f"Not listening on port {snapshot['server'].get('port')}"
    elif snapshot.get("lastCheckinAt", 0) <= 0:
        line = "Waiting for the first push"
    elif snapshot.get("phoneSilent"):
        at = datetime.fromtimestamp(snapshot["lastCheckinAt"])
        line = f"Source quiet since {moment(at, now or datetime.now(), twelve_hour)}"
    elif snapshot["discord"].get("state") != "connected":
        line = "Discord isn’t connected"
    else:
        line = "Not playing"
    line = " ".join(line.split())
    return line if len(line) <= STATUS_LIMIT else line[: STATUS_LIMIT - 1].rstrip() + "…"


def address(typed):
    """What a typed endpoint means as an address, by Windows' NormaliseAddress:
    "" for a blank field, and None when it can't be one. https:// is assumed when
    no scheme is typed, and a pasted endpoint loses its /now-playing, which the
    code adds back for the source."""
    text = typed.strip().rstrip("/")
    if not text:
        return ""
    if "://" not in text:
        text = "https://" + text
    if text.lower().endswith("/now-playing"):
        text = text[: -len("/now-playing")].rstrip("/")
    if re.search(r"\s", text) or "?" in text or "#" in text:
        return None
    try:
        parts = urlsplit(text)
    except ValueError:
        return None
    if parts.scheme.lower() != "https" or "." not in (parts.hostname or ""):
        return None
    return text


def code_endpoint(typed_address, own_endpoint):
    """The endpoint the QR code holds: the field's as an address, none for a blank
    field, and Issun's own while the field can't be an address."""
    if typed_address is None:
        return own_endpoint
    if typed_address == "":
        return None
    return typed_address + "/now-playing"


def payload(endpoint, key):
    """The QR code's text: plain JSON with the endpoint and the key, the endpoint
    first and left out when there's none, so the source keeps its own. It isn't a
    link, so it names no app."""
    fields = {"key": key}
    if endpoint:
        fields["endpoint"] = endpoint
    return json.dumps(fields, sort_keys=True, separators=(",", ":"), ensure_ascii=False)
