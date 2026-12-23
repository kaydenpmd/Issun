#!/usr/bin/env python3
"""Reads and drives a running app through AT-SPI, the Linux accessibility bus, for
desktop_test.py. From the lab on the branch linux-lab, whose copy also runs as a command.
"""
import itertools
import json
import sys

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
    return children(Atspi.get_desktop(0))


def find_app(fragment):
    """The first app whose name on the bus holds FRAGMENT, or None."""
    return next((app for app in apps() if fragment.lower() in (safe(app.get_name, "") or "").lower()), None)


def children(node):
    for index in range(safe(node.get_child_count, 0)):
        child = safe(lambda: node.get_child_at_index(index))
        if child is not None:
            yield child


def walk(node):
    """The element and everything under it, each with its depth, up to MAX_NODES. Past
    that, nothing more is asked of the app."""
    return itertools.islice(_walk(node, 0), MAX_NODES)


def _walk(node, depth):
    yield depth, node
    for child in children(node):
        yield from _walk(child, depth + 1)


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


def is_showing(node):
    return "showing" in states_of(node)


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
    """Every element whose name holds NAME. Elements on screen come before hidden ones, such
    as a Next button on a setup page that a later page covers, and in each group those
    named exactly come first, each in the tree's order."""
    found = []
    for _, node in walk(app):
        node_name = safe(node.get_name, "") or ""
        if name.lower() in node_name.lower() and (role is None or safe(node.get_role_name, "") == role):
            found.append(((not is_showing(node), node_name != name), node))
    return [node for _, node in sorted(found, key=lambda pair: pair[0])]


def named(app, name, role=None):
    """The elements named exactly NAME, in find_all's order."""
    return [node for node in find_all(app, name, role) if safe(node.get_name, "") == name]


def _plain(text):
    return text.lower().replace("\u2019", "'")


def holds(app, texts, on_screen=False):
    """The first element whose name, description or text holds one of TEXTS, a string or
    a tuple, or None. Case and curly apostrophes don't count. With on_screen, only an
    element that's showing and has a size counts, because GNOME's banner keeps its title
    after it slides away, at a height of 0."""
    wanted = [_plain(text) for text in ((texts,) if isinstance(texts, str) else texts)]
    for _, node in walk(app):
        # Each read is a call that the window's main thread answers, so the name comes
        # first, the description and text only when the name doesn't match, and the
        # states and size only for an element that matches.
        if not any(value and any(text in _plain(value) for text in wanted) for value in _texts(node)):
            continue
        if not on_screen or (is_showing(node) and sane(rect_of(node))):
            return node
    return None


def _texts(node):
    yield safe(node.get_name, "")
    yield safe(node.get_description, "")
    yield text_of(node)


def showing_windows(app):
    """The app's top-level windows that are on screen."""
    return [window for window in children(app) if is_showing(window)]


def click_index(node):
    """The index of the element's first click action, as a screen reader takes the first
    as an element's default, or None when it has none. Qt lists Toggle before Press on a
    switch, and its Press doesn't change a switch (Qt 6.11's QQuickAbstractButton)."""
    return next((i for i, name in enumerate(actions_of(node)) if name.lower() in CLICK_ACTIONS), None)

