"""Анимация, сделанная в редакторе (.pganim). Записи неизменяемые: каждая функция возвращает новый клип.

{"length": 1.0, "loop": true, "smooth": true, "tracks": [{"kind", "target", "keys": [[время, значение], …]}]}
"""
import json
from pathlib import Path

SUFFIX = ".pganim"
OBJECT = ("Position", "Rotation", "Scale")      # движение самого объекта
KINDS = (*OBJECT, "Turn", "Shape", "Event", "Field")     # Field — любое поле, target — «Light.Intensity»: число или три; Turn — поворот кости, Shape — мимика, Event — событие для кода (target — его имя)
NUMBERS = ("Shape", "Event")
SAME = 1 / 60                                   # ключи ближе этого — один и тот же


def empty():
    return {"length": 1.0, "loop": True, "smooth": True, "tracks": []}


def rest(kind):
    """Значение, когда ничего не делаем."""
    return 0.0 if kind in (*NUMBERS, "Field") else [1.0, 1.0, 1.0] if kind == "Scale" else [0.0, 0.0, 0.0]


def _number(value):
    return isinstance(value, (int, float)) and not isinstance(value, bool)


def _good(kind, key):
    if not (isinstance(key, list) and len(key) == 2 and _number(key[0]) and key[0] >= 0):
        return False
    value = key[1]
    if kind == "Field" and _number(value):
        return True
    return _number(value) if kind in NUMBERS else isinstance(value, list) and len(value) == 3 and all(map(_number, value))


def load(path):
    """ValueError, если файл испорчен; плохие дорожки просто пропускаются."""
    raw = json.loads(Path(path).read_text(encoding="utf-8"))
    if not isinstance(raw, dict):
        raise ValueError("bad animation")
    clip = empty()
    if _number(raw.get("length")) and 0 < raw["length"] <= 600:
        clip["length"] = float(raw["length"])
    for name in ("loop", "smooth"):
        if isinstance(raw.get(name), bool):
            clip[name] = raw[name]
    for track in raw["tracks"] if isinstance(raw.get("tracks"), list) else ():
        if isinstance(track, dict) and track.get("kind") in KINDS and isinstance(track.get("target"), str):
            keys = sorted((k for k in track.get("keys") or () if _good(track["kind"], k)), key=lambda k: k[0])
            if keys:
                clip["tracks"].append({"kind": track["kind"], "target": track["target"], "keys": keys})
    return clip


def find(clip, kind, target):
    return next((t for t in clip["tracks"] if (t["kind"], t["target"]) == (kind, target)), None)


def _with(clip, kind, target, keys):
    """Клип с новыми ключами дорожки; без ключей дорожка исчезает."""
    tracks = [t for t in clip["tracks"] if (t["kind"], t["target"]) != (kind, target) or keys]
    new = {"kind": kind, "target": target, "keys": sorted(keys)}
    if find(clip, kind, target):
        tracks = [new if (t["kind"], t["target"]) == (kind, target) else t for t in tracks]
    elif keys:
        tracks.append(new)
    return {**clip, "tracks": tracks}


def set_key(clip, kind, target, time, value):
    track = find(clip, kind, target)
    keys = [k for k in (track["keys"] if track else ()) if abs(k[0] - time) > SAME]
    return _with(clip, kind, target, [*keys, [round(time, 4), value]])


def remove_key(clip, kind, target, time):
    track = find(clip, kind, target)
    return _with(clip, kind, target, [k for k in track["keys"] if abs(k[0] - time) > 1e-6]) if track else clip


def move_key(clip, kind, target, old, new):
    track = find(clip, kind, target)
    key = next((k for k in track["keys"] if abs(k[0] - old) < 1e-6), None) if track else None
    if key is None:
        return clip
    new = max(0.0, new)
    return _with(clip, kind, target, [*(k for k in track["keys"] if k is not key and abs(k[0] - new) > SAME), [round(new, 4), key[1]]])


def sample(clip, kind, target, time):
    """Значение дорожки в этот момент."""
    track = find(clip, kind, target)
    if not track:
        return rest(kind)
    keys = track["keys"]
    if time <= keys[0][0]:
        return keys[0][1]
    for (a, va), (b, vb) in zip(keys, keys[1:]):
        if time <= b:
            t = (time - a) / (b - a) if b > a else 1.0
            t = t * t * (3 - 2 * t) if clip["smooth"] else t
            return va + (vb - va) * t if _number(va) else [x + (y - x) * t for x, y in zip(va, vb)]
    return keys[-1][1]
