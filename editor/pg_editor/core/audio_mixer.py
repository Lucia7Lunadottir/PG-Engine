"""Микшер: группы звуков. В документе — раздел «mixer»: {имя группы: настройки}; на диске — ProjectSettings/Audio.pgmixer."""
import json

from . import layout
from .document import write_file

FILE = "Audio.pgmixer"
MASTER = "Master"
USUAL = "Effects"
DEFAULTS = {"parent": MASTER, "volume": 1.0, "mute": False, "solo": False, "lowpass": 0.0, "highpass": 0.0, "echo": 0.0, "echo_time": .35, "chorus": 0.0,
            "reverb": 0.0, "room_size": .5, "room_damp": .5, "duck_by": "", "duck_amount": .5, "zones": True}
# эффект -> его ручки: (поле, от, до, значение при включении)
EFFECTS = {
    "lowpass": (("lowpass", 100.0, 20000.0, 1500.0),),
    "highpass": (("highpass", 20.0, 8000.0, 400.0),),
    "echo": (("echo", 0.0, 1.0, .4), ("echo_time", .05, 1.5, .35)),
    "chorus": (("chorus", 0.0, 1.0, .5),),
    "reverb": (("reverb", 0.0, 1.0, .4), ("room_size", 0.0, 1.0, .6), ("room_damp", 0.0, 1.0, .5)),
    "duck": (("duck_amount", 0.0, 1.0, .5),),
}


def standard():
    return {MASTER: _group(0, parent="", zones=False), "Music": _group(1, zones=False, duck_by="Voice"), USUAL: _group(2), "Voice": _group(3), "UI": _group(4, zones=False)}


def _group(order, **values):
    return {**DEFAULTS, "order": order, **values}


def load(project):
    """Испорченный или отсутствующий файл — обычные группы: игра важнее."""
    try:
        raw = json.loads((layout.settings(project) / FILE).read_text(encoding="utf-8")) if project else []
    except (OSError, ValueError):
        raw = []
    groups = {}
    for n, one in enumerate(raw if isinstance(raw, list) else ()):
        if isinstance(one, dict) and isinstance(one.get("name"), str) and one["name"]:
            groups[one["name"]] = _group(n, **{k: one[k] for k, v in DEFAULTS.items() if type(one.get(k)) is type(v) or isinstance(v, float) and isinstance(one.get(k), int) and not isinstance(one.get(k), bool)})
    if MASTER not in groups:
        return standard()
    for name, group in groups.items():
        if name != MASTER and (group["parent"] not in groups or name in _above(groups, group["parent"])):
            group["parent"] = MASTER
    groups[MASTER]["parent"] = ""
    return groups


def _above(groups, name):
    """Группа и все, в кого она сходится."""
    seen = []
    while name in groups and name not in seen:
        seen.append(name)
        name = groups[name]["parent"]
    return seen


def names(groups):
    return sorted(groups, key=lambda n: groups[n].get("order", 0))


def as_list(groups):
    """Для файла и движка."""
    return [{"name": n, **{k: v for k, v in groups[n].items() if k != "order"}} for n in names(groups)]


def save(project, groups):
    write_file(layout.settings(project) / FILE, as_list(groups))


def is_on(group, effect):
    return bool(group["duck_by"]) if effect == "duck" else group[effect] > 0


def add(doc, name):
    """Новая группа; имя, если занято, получает номер."""
    groups = doc.data["mixer"]
    free = name
    n = 2
    while free in groups:
        free, n = f"{name} {n}", n + 1
    doc.edit("mixer.add", "mixer", {free: _group(doc.next_order("mixer"))})
    return free


def remove(doc, name):
    groups = doc.data["mixer"]
    if name == MASTER:
        return
    changes = {n: {**g, "parent": groups[name]["parent"]} for n, g in groups.items() if g["parent"] == name}
    changes |= {n: {**changes.get(n, g), "duck_by": ""} for n, g in groups.items() if g["duck_by"] == name}
    doc.edit("mixer.remove", "mixer", {**changes, name: None})


def change(doc, name, values, merge=None):
    doc.edit("mixer.change", "mixer", {name: {**doc.data["mixer"][name], **values}}, merge=merge)
