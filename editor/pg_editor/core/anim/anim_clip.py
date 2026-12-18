"""Анимация, сделанная в редакторе (.pganim). Записи неизменяемые: каждая функция возвращает новый клип.

{"length": 1.0, "loop": true, "smooth": true, "tracks": [{"kind", "target", "keys": [[время, значение], …]}]}
Третьим в ключе может стоять вид кривой: "auto", "linear", "step" или {"in": наклон, "out": наклон} — единиц в секунду;
{"in", "out", "step": true} — ступенька, у которой наклон входа сохранён (так приходят ключи из .anim).
Без него кривая в ключе останавливается (или, если smooth выключен, идёт прямо).

Кости: Turn — поворот от обычной позы (градусы), Place — сдвиг от обычного места. Клип, переведённый из .anim
(«Править», движок: UnityClipToPg.cs), помечен "from": "unity" и хранит позу кости как в Unity: BoneRotation (градусы),
BonePosition, BoneScale — у каждой кости по её пути в модели.
"""
import json
from pathlib import Path

SUFFIX = ".pganim"
OBJECT = ("Position", "Rotation", "Scale")      # движение самого объекта
BONES = ("Turn", "Place")                       # своё: поворот и сдвиг кости от её обычной позы
UNITY_BONES = ("BoneRotation", "BonePosition", "BoneScale")      # из .anim: поза кости как в Unity
# Field — любое поле, target — «Light.Intensity»: число или три; Shape — мимика, Event — событие для кода (target — его имя)
KINDS = (*OBJECT, *BONES, *UNITY_BONES, "Shape", "Event", "Field")
NUMBERS = ("Shape", "Event")
MODES = ("auto", "linear", "step")
SAME = 1 / 60                                   # ключи ближе этого — один и тот же


def empty():
    return {"length": 1.0, "loop": True, "smooth": True, "tracks": []}


def rest(kind):
    """Значение, когда ничего не делаем."""
    return 0.0 if kind in (*NUMBERS, "Field") else [1.0, 1.0, 1.0] if kind in ("Scale", "BoneScale") else [0.0, 0.0, 0.0]


def _number(value):
    return isinstance(value, (int, float)) and not isinstance(value, bool)


def _like(first, second):
    """Одинаковой формы: оба числа или оба списки одной длины."""
    return _number(first) and _number(second) or isinstance(first, list) and isinstance(second, list) and len(first) == len(second) and all(map(_number, first))


def _good(kind, key):
    if not (isinstance(key, list) and len(key) in (2, 3) and _number(key[0]) and key[0] >= 0):
        return False
    if len(key) == 3 and key[2] not in MODES and not (isinstance(key[2], dict) and all(_like(key[2].get(side), key[1]) for side in ("in", "out"))):
        return False
    value = key[1]
    if kind == "Field" and (_number(value) or isinstance(value, str) or isinstance(value, list) and len(value) == 2 and all(map(_number, value))):
        return True             # строка — выбор из списка, файл, ссылка: меняется ступенькой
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
    if raw.get("from") == "unity":
        clip["from"] = "unity"
    for track in raw["tracks"] if isinstance(raw.get("tracks"), list) else ():
        if isinstance(track, dict) and track.get("kind") in KINDS and isinstance(track.get("target"), str):
            keys = sorted((key_frame for key_frame in track.get("keys") or () if _good(track["kind"], key_frame)), key=lambda key_frame: key_frame[0])
            if keys:
                clip["tracks"].append({"kind": track["kind"], "target": track["target"], "keys": keys})
    return clip


def find(clip, kind, target):
    return next((track for track in clip["tracks"] if (track["kind"], track["target"]) == (kind, target)), None)


def _with(clip, kind, target, keys):
    """Клип с новыми ключами дорожки; без ключей дорожка исчезает."""
    tracks = [track for track in clip["tracks"] if (track["kind"], track["target"]) != (kind, target) or keys]
    new = {"kind": kind, "target": target, "keys": sorted(keys, key=lambda key_frame: key_frame[0])}
    if find(clip, kind, target):
        tracks = [new if (track["kind"], track["target"]) == (kind, target) else track for track in tracks]
    elif keys:
        tracks.append(new)
    return {**clip, "tracks": tracks}


# дорожки-галочки: объект включён, компонент включён. Их ключ — ступенькой, как у bool в Unity: «включить в 1 с» значит
# в 1 с, а не на полпути от прошлого ключа (плавная кривая пересекала бы середину раньше)
SWITCHES = ("Active", "Enabled")


def set_key(clip, kind, target, time, value):
    track = find(clip, kind, target)
    old = next((key_frame for key_frame in (track["keys"] if track else ()) if abs(key_frame[0] - time) <= SAME), [])
    keys = [key_frame for key_frame in (track["keys"] if track else ()) if abs(key_frame[0] - time) > SAME]
    mode = old[2:] or (["step"] if kind == "Field" and target.rsplit(".", 1)[-1] in SWITCHES else [])
    return _with(clip, kind, target, [*keys, [round(time, 4), value, *mode]])


def set_mode(clip, kind, target, time, mode):
    """Вид кривой в ключе: "" — обычный, «auto», «linear», «step» или {"in", "out"}."""
    track = find(clip, kind, target)
    return _with(clip, kind, target, [[*key[:2], *([mode] if mode else [])] if abs(key[0] - time) < 1e-6 else key for key in track["keys"]]) if track else clip


def remove_key(clip, kind, target, time):
    track = find(clip, kind, target)
    return _with(clip, kind, target, [key for key in track["keys"] if abs(key[0] - time) > 1e-6]) if track else clip


def move_key(clip, kind, target, old, new):
    track = find(clip, kind, target)
    key = next((key for key in track["keys"] if abs(key[0] - old) < 1e-6), None) if track else None
    if key is None:
        return clip
    new = max(0.0, new)
    return _with(clip, kind, target, [*(item_key for item_key in track["keys"] if item_key is not key and abs(item_key[0] - new) > SAME), [round(new, 4), *key[1:]]])


def _parts(value):
    return value if isinstance(value, list) else [value]


def _gentle(before, after, through):
    """Круче трёх соседних наклонов нельзя: кривая перелетит за ключ."""
    if before * after <= 0:
        return 0.0
    most = 3 * min(abs(before), abs(after))
    return max(-most, min(most, through))


def _auto(keys, position):
    """Наклон сам собой: плавно через соседей, но на вершине не перелетает."""
    if position in (0, len(keys) - 1) or any(isinstance(key_frame[1], str) for key_frame in keys[max(0, position - 1):position + 2]):
        return [0.0] * len(_parts(keys[position][1]))
    (ta, va, *_), (tb, vb, *_), (tc, vc, *_) = keys[position - 1:position + 2]
    if tb - ta < 1e-6 or tc - tb < 1e-6:
        return [0.0] * len(_parts(vb))
    return [_gentle((y - x) / (tb - ta), (z - y) / (tc - tb), (z - x) / (tc - ta)) for x, y, z in zip(_parts(va), _parts(vb), _parts(vc))]


def slopes(keys, position):
    """(вход, выход) кривой в ключе n, по числу на каждую составляющую."""
    mode = keys[position][2] if len(keys[position]) > 2 else ""
    if mode == "auto":
        return _auto(keys, position), _auto(keys, position)
    if isinstance(mode, dict):
        return list(map(float, _parts(mode["in"]))), list(map(float, _parts(mode["out"])))
    flat = [0.0] * len(_parts(keys[position][1]))
    return flat, flat


def curve(keys, position, time, smooth=True):
    """Значение между ключами n и n + 1."""
    (a, va, *more), (b, vb, *_) = keys[position], keys[position + 1]
    fraction = (time - a) / (b - a) if b > a else 1.0
    mode = more[0] if more else ""
    if mode == "step" or isinstance(mode, dict) and mode.get("step") or isinstance(va, str) or isinstance(vb, str):         # выбор из списка, файл: плавно не бывает
        return vb if fraction >= 1 else va
    if mode == "linear" or mode == "" and not smooth:
        mixed = [x + (y - x) * fraction for x, y in zip(_parts(va), _parts(vb))]
    else:
        span, way, back = b - a, slopes(keys, position)[1], slopes(keys, position + 1)[0]
        mixed = [x * (2 * fraction ** 3 - 3 * fraction * fraction + 1) + out_slope * span * (fraction ** 3 - 2 * fraction * fraction + fraction) + y * (3 * fraction * fraction - 2 * fraction ** 3) + channel * span * (fraction ** 3 - fraction * fraction) for x, y, out_slope, channel in zip(_parts(va), _parts(vb), way, back)]
    return mixed if isinstance(va, list) else mixed[0]


def sample(clip, kind, target, time):
    """Значение дорожки в этот момент."""
    track = find(clip, kind, target)
    if not track:
        return rest(kind)
    keys = track["keys"]
    if time <= keys[0][0]:
        return keys[0][1]
    for step in range(len(keys) - 1):
        if time <= keys[step + 1][0]:
            return curve(keys, step, time, clip["smooth"])
    return keys[-1][1]
