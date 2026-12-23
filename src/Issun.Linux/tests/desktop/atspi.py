#!/usr/bin/env python3
"""Reads and drives a running app through AT-SPI, the Linux accessibility bus. From the lab
on the branch linux-lab, with the commands the desktop tests add.

APP is part of the app's name on the bus, and "a|b" tries each part in turn.

  apps                       lists the apps on the bus
  wait APP SECONDS           waits until the app has a window, and says how long it took
  dump APP OUT               writes the app's tree to OUT.txt and OUT.json
  do APP NAME [ROLE]         runs the click action of the first element named NAME that has one
  rect APP NAME [ROLE]       prints the x, y, width and height in its window of the first
                             element named NAME whose size the app reports
  has APP TEXT               whether an element's name, description or text holds TEXT
  wait-text APP TEXT SECONDS waits until an element holds TEXT
  wait-gone APP TEXT SECONDS waits until no element holds TEXT
  showing APP                whether one of the app's windows is on screen
"""
import json
import sys
import time

import gi

gi.require_version("Atspi", "2.0")
from gi.repository import Atspi  # noqa: E402

# Calls to an app that stopped answering give up after 5 seconds, not 25.
Atspi.set_timeout(5000, 15000)

# GTK 4 also lists a widget's own actions, such as a label's clipboard.copy, so only these count as a click.
CLICK_ACTIONS = ("click", "press", "activate", "toggle", "jump")
MAX_NODES = 6000
_reported = set()


def safe(call, default=None):
    """Runs call, and on any error returns default. An app's elements fail in many ways, and one
    element that fails shouldn't end a dump. Each kind of error goes to stderr once."""
    try:
        return call()
    except Exception as error:  # noqa: BLE001
        key = f"{type(error).__name__}: {error}"
        if key not in _reported:
            _reported.add(key)
            print(key, file=sys.stderr)
        return default


def apps():
    desktop = Atspi.get_desktop(0)
    for index in range(safe(desktop.get_child_count, 0)):
        app = safe(lambda: desktop.get_child_at_index(index))
        if app is not None:
            yield app


def find_app(spec):
    for fragment in spec.lower().split("|"):
        for app in apps():
            if fragment in (safe(app.get_name, "") or "").lower():
                return app
    return None


def children(node):
    for index in range(safe(node.get_child_count, 0)):
        child = safe(lambda: node.get_child_at_index(index))
        if child is not None:
            yield child


def walk(node, depth=0, counter=None):
    counter = counter if counter is not None else [0]
    if counter[0] >= MAX_NODES:
        return
    counter[0] += 1
    yield depth, node
    for child in children(node):
        yield from walk(child, depth + 1, counter)


# An element is also its interfaces, so node.get_text() would be Accessible's own deprecated
# get_text(). Each interface's functions are called through the interface's class instead.
def rect_of(node):
    if safe(node.get_component_iface) is None:
        return None
    extents = safe(lambda: Atspi.Component.get_extents(node, Atspi.CoordType.WINDOW))
    if extents is None:
        return None
    return [extents.x, extents.y, extents.width, extents.height]


def sane(rect):
    """GTK 4 reports nonsense for an element that isn't a widget, such as a view stack's page."""
    return rect is not None and rect[0] >= 0 and rect[1] >= 0 and 0 < rect[2] < 10000 and 0 < rect[3] < 10000


def actions_of(node):
    if safe(node.get_action_iface) is None:
        return []
    count = safe(lambda: Atspi.Action.get_n_actions(node), 0)
    return [safe(lambda i=i: Atspi.Action.get_action_name(node, i), "") for i in range(count)]


def text_of(node):
    if safe(node.get_text_iface) is None:
        return None
    count = safe(lambda: Atspi.Text.get_character_count(node), 0)
    return safe(lambda: Atspi.Text.get_text(node, 0, min(count, 400)))


def states_of(node):
    state_set = safe(node.get_state_set)
    if state_set is None:
        return []
    return sorted(state.value_nick for state in state_set.get_states())


def describe(depth, node):
    return {
        "depth": depth,
        "role": safe(node.get_role_name, ""),
        "name": safe(node.get_name, "") or "",
        "description": safe(node.get_description, "") or "",
        "rect": rect_of(node),
        "states": states_of(node),
        "actions": actions_of(node),
        "text": text_of(node),
    }


def write_tree(app, out):
    """Writes the app's tree to OUT.txt and OUT.json, and returns how many elements it has."""
    rows = [describe(depth, node) for depth, node in walk(app)]
    with open(out + ".json", "w", encoding="utf-8") as handle:
        json.dump(rows, handle, indent=1, ensure_ascii=False)
    with open(out + ".txt", "w", encoding="utf-8") as handle:
        for row in rows:
            rect = row["rect"]
            where = f" [{rect[0]},{rect[1]} {rect[2]}x{rect[3]}]" if rect else ""
            text = f" text={row['text']!r}" if row["text"] and row["text"] != row["name"] else ""
            extras = ""
            if row["states"]:
                extras += " {" + " ".join(row["states"]) + "}"
            if row["actions"]:
                extras += " actions=" + ",".join(row["actions"])
            description = f" desc={row['description']!r}" if row["description"] else ""
            handle.write(f"{'  ' * row['depth']}{row['role']} {row['name']!r}{where}{text}{description}{extras}\n")
    return len(rows)


def find_all(app, name, role=None):
    """Every element named NAME, those named exactly first, then those whose name contains it.
    Elements on screen come before hidden ones, such as a Next button on a setup page that
    a later page covers."""
    nodes = [node for _, node in walk(app)]
    found = []
    for exact in (True, False):
        for node in nodes:
            node_name = safe(node.get_name, "") or ""
            matches = node_name == name if exact else name.lower() in node_name.lower()
            if matches and (role is None or safe(node.get_role_name, "") == role) and node not in found:
                found.append(node)
    return sorted(found, key=lambda node: "showing" not in states_of(node))


def _plain(text):
    return text.lower().replace("\u2019", "'")


def holds(app, texts, on_screen=False):
    """The first element whose name, description or text holds one of TEXTS, a string or
    a tuple, or None. Case and curly apostrophes don't count. With on_screen, only an
    element that's showing and has a size counts, because GNOME's banner keeps its title
    after it slides away, at a height of 0."""
    wanted = [_plain(text) for text in ((texts,) if isinstance(texts, str) else texts)]
    for _, node in walk(app):
        if on_screen and not ("showing" in states_of(node) and sane(rect_of(node))):
            continue
        for value in (safe(node.get_name, ""), safe(node.get_description, ""), text_of(node)):
            if value and any(text in _plain(value) for text in wanted):
                return node
    return None


def showing(app):
    """Whether one of the app's top-level windows is on screen."""
    return any("showing" in states_of(window) for window in children(app))


def click_index(node):
    """The index of the element's first click action, as a screen reader takes the first
    as an element's default, or None when it has none. Qt lists Toggle before Press on a
    switch, and its Press doesn't change a switch (Qt 6.11's QQuickAbstractButton)."""
    return next((i for i, name in enumerate(actions_of(node)) if name.lower() in CLICK_ACTIONS), None)


def need_app(spec):
    app = find_app(spec)
    if app is None:
        print(f"no app matching {spec}", file=sys.stderr)
        sys.exit(2)
    return app


def wait_for(spec, text, seconds, present):
    """Waits until an element holds TEXT, or until none does, and says how long it took."""
    start = time.monotonic()
    while time.monotonic() - start < seconds:
        app = find_app(spec)
        found = holds(app, text) if app is not None else None
        if (found is not None) == present:
            what = f"the {safe(found.get_role_name, '')} {safe(found.get_name, '')!r}" if found is not None else "nothing"
            print(f"{text!r}: {what} after {time.monotonic() - start:.1f} s")
            return 0
        time.sleep(0.5)
    print(f"{text!r} {'never showed' if present else 'still showed'} after {seconds} s", file=sys.stderr)
    return 1


def main(argv):
    command = argv[1] if len(argv) > 1 else ""
    if command == "apps":
        for app in apps():
            print(safe(app.get_name, ""), safe(app.get_process_id, ""), safe(app.get_child_count, 0))
    elif command == "wait":
        spec, seconds = argv[2], float(argv[3])
        start = time.monotonic()
        while time.monotonic() - start < seconds:
            app = find_app(spec)
            if app is not None and safe(app.get_child_count, 0) > 0:
                print(f"{safe(app.get_name, '')} after {time.monotonic() - start:.1f} s")
                return 0
            time.sleep(0.5)
        print(f"no window for {spec} after {seconds} s", file=sys.stderr)
        return 1
    elif command == "dump":
        print(f"{write_tree(need_app(argv[2]), argv[3])} elements")
    elif command == "has":
        found = holds(need_app(argv[2]), argv[3])
        if found is None:
            print(f"nothing holds {argv[3]!r}", file=sys.stderr)
            return 1
        print(f"the {safe(found.get_role_name, '')} {safe(found.get_name, '')!r}")
    elif command in ("wait-text", "wait-gone"):
        return wait_for(argv[2], argv[3], float(argv[4]), command == "wait-text")
    elif command == "showing":
        app = find_app(argv[2])
        if app is None or not showing(app):
            print(f"no window of {argv[2]} is showing", file=sys.stderr)
            return 1
        print("showing")
    elif command in ("do", "rect"):
        app, name = need_app(argv[2]), argv[3]
        role = argv[4] if len(argv) > 4 else None
        found = find_all(app, name, role)
        if not found:
            print(f"no element named {name}", file=sys.stderr)
            return 1
        if command == "rect":
            for node in found:
                rect = rect_of(node)
                if sane(rect):
                    print(f"{name}: the {safe(node.get_role_name, '')} at {rect}", file=sys.stderr)
                    print(*rect)
                    return 0
            print(f"no element named {name} has a size", file=sys.stderr)
            return 1
        for node in found:
            index = click_index(node)
            if index is not None:
                done = safe(lambda: Atspi.Action.do_action(node, index), False)
                print(f"{name}: the {safe(node.get_role_name, '')}'s {actions_of(node)[index]} {'done' if done else 'failed'}")
                return 0 if done else 1
        roles = ", ".join(f"{safe(n.get_role_name, '')} {actions_of(n)}" for n in found[:5])
        print(f"no element named {name} has a click action: {roles}", file=sys.stderr)
        return 1
    else:
        print(__doc__, file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
