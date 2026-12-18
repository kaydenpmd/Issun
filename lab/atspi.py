#!/usr/bin/env python3
"""Reads and drives a running app through AT-SPI, the Linux accessibility bus.

APP is part of the app's name on the bus, and "a|b" tries each part in turn.

  apps                       lists the apps on the bus
  wait APP SECONDS           waits until the app has a window, and says how long it took
  dump APP OUT               writes the app's tree to OUT.txt and OUT.json
  do APP NAME [ROLE]         runs the first suitable action of the first element named NAME
  rect APP NAME [ROLE]       prints that element's x, y, width and height in its window
"""
import json
import sys
import time

import gi

gi.require_version("Atspi", "2.0")
from gi.repository import Atspi, GLib  # noqa: E402

# Calls to an app that stopped answering give up after 5 seconds, not 25.
Atspi.set_timeout(5000, 15000)

PREFERRED_ACTIONS = ("click", "press", "activate", "toggle", "jump")
MAX_NODES = 6000


def safe(call, default=None):
    try:
        return call()
    except GLib.Error:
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


def rect_of(node):
    component = safe(node.get_component_iface)
    if component is None:
        return None
    extents = safe(lambda: component.get_extents(Atspi.CoordType.WINDOW))
    if extents is None:
        return None
    return [extents.x, extents.y, extents.width, extents.height]


def actions_of(node):
    action = safe(node.get_action_iface)
    if action is None:
        return []
    return [safe(lambda i=i: action.get_action_name(i), "") for i in range(safe(action.get_n_actions, 0))]


def text_of(node):
    text = safe(node.get_text_iface)
    if text is None:
        return None
    count = safe(text.get_character_count, 0)
    return safe(lambda: text.get_text(0, min(count, 400)))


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


def find(app, name, role=None):
    nodes = [node for _, node in walk(app)]
    for exact in (True, False):
        for node in nodes:
            node_name = safe(node.get_name, "") or ""
            matches = node_name == name if exact else name.lower() in node_name.lower()
            if matches and (role is None or safe(node.get_role_name, "") == role):
                return node
    return None


def need_app(spec):
    app = find_app(spec)
    if app is None:
        print(f"no app matching {spec}", file=sys.stderr)
        sys.exit(2)
    return app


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
        app, out = need_app(argv[2]), argv[3]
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
        print(f"{len(rows)} elements")
    elif command in ("do", "rect"):
        app, name = need_app(argv[2]), argv[3]
        role = argv[4] if len(argv) > 4 else None
        node = find(app, name, role)
        if node is None:
            print(f"no element named {name}", file=sys.stderr)
            return 1
        if command == "rect":
            rect = rect_of(node)
            if rect is None:
                return 1
            print(*rect)
            return 0
        action = safe(node.get_action_iface)
        names = actions_of(node)
        if action is None or not names:
            print(f"{name} has no actions", file=sys.stderr)
            return 1
        lowered = [n.lower() for n in names]
        index = next((lowered.index(p) for p in PREFERRED_ACTIONS if p in lowered), 0)
        done = safe(lambda: action.do_action(index), False)
        print(f"{name}: {names[index]} {'done' if done else 'failed'}")
        return 0 if done else 1
    else:
        print(__doc__, file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
