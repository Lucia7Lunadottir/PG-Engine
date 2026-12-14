"""Действия окна Timeline над дорожками и клипами: дублировать, разрезать по бегунку, Override-дорожка, порядок дорожек.
И расчёт плавных переходов (Blend) для рисования — тот же, что у движка (engine/src/PG.Core/Timeline/TimelineMath.cs).
Каждое действие — один шаг отмены (model.remember())."""
import copy
import json
import uuid
from functools import lru_cache
from pathlib import Path

from .timeline_model import SPOTS

CURVE_TABLE = Path(__file__).resolve().parents[2] / "data" / "generated" / "blend_curves.json"
SPLIT_GAP = .05             # ближе к краю клип не режем: вышел бы кусок короче самого короткого клипа


def is_clip_track(track):
    """Дорожка из клипов (у ключей и сигналов длины нет)."""
    return track["type"] not in SPOTS


def duplicate_item(model, track_index, item_index):
    """Копия клипа сразу за ним (ключа или сигнала — на полсекунды позже). Возвращает номер копии."""
    model.remember()
    spots = model.spots(model.tracks[track_index])
    item = copy.deepcopy(spots[item_index])
    if "start" in item:
        item["start"] = round(item["start"] + item.get("length", 0), 3)
    else:
        item["time"] = round(item.get("time", 0) + .5, 3)
    spots.append(item)
    return len(spots) - 1


def can_split(model, track_index, item_index, time):
    """Бегунок стоит внутри клипа, не у самого края."""
    track = model.tracks[track_index]
    if not is_clip_track(track) or not 0 <= item_index < len(model.spots(track)):
        return False
    item = model.spots(track)[item_index]
    return item["start"] + SPLIT_GAP < time < item["start"] + item["length"] - SPLIT_GAP


def split_item(model, track_index, item_index, time):
    """Разрезать клип по бегунку: левая часть кончается здесь, правая начинается. У анимации и звука правая часть
    продолжает с того же места файла (offset). Возвращает номер правой части или −1, если резать негде."""
    if not can_split(model, track_index, item_index, time):
        return -1
    model.remember()
    spots = model.spots(model.tracks[track_index])
    left = spots[item_index]
    right = copy.deepcopy(left)
    cut = round(time - left["start"], 3)
    right["start"] = round(time, 3)
    right["length"] = round(left["length"] - cut, 3)
    left["length"] = cut
    if "offset" in right:
        right["offset"] = round(right.get("offset", 0) + cut * abs(right.get("speed", 1) or 1), 3)
    left.pop("blendOut", None)                  # плавность была на краях целого клипа: на месте разреза её нет
    right.pop("blendIn", None)
    spots.append(right)
    return len(spots) - 1


def duplicate_track(model, track_index):
    """Копия дорожки со всеми клипами — сразу под ней. Возвращает её номер."""
    model.remember()
    track = copy.deepcopy(model.tracks[track_index])
    track["id"] = uuid.uuid4().hex[:8]
    model.tracks.insert(track_index + 1, track)
    return track_index + 1


def move_track(model, track_index, step):
    """Дорожку выше (step = −1) или ниже (+1). Возвращает её новый номер."""
    target = track_index + step
    if not 0 <= target < len(model.tracks):
        return track_index
    model.remember()
    model.tracks.insert(target, model.tracks.pop(track_index))
    return target


def add_override(model, track_index):
    """Override-дорожка под дорожкой Animation: тот же объект, анимация поверх основной. Возвращает её номер."""
    model.remember()
    parent = model.tracks[track_index]
    track = {"id": uuid.uuid4().hex[:8], "type": "Animation", "name": "Override", "override": True}
    if parent.get("target"):
        track["target"] = parent["target"]
    model.tracks.insert(track_index + 1, track)
    return track_index + 1


def blends(track):
    """Плавные переходы каждого клипа дорожки: [(blendIn, blendOut)] в секундах, в порядке клипов файла.
    Свои blendIn/blendOut клипа — или перекрытие с соседом, если оно больше (как считает движок)."""
    clips = track.get("clips", []) if is_clip_track(track) else []
    order = sorted(range(len(clips)), key=lambda i: clips[i].get("start", 0))
    found = [(0.0, 0.0)] * len(clips)
    for place, i in enumerate(order):
        clip = clips[i]
        start, end = clip.get("start", 0), clip.get("start", 0) + clip.get("length", 0)
        fade_in, fade_out = clip.get("blendIn", 0) or 0, clip.get("blendOut", 0) or 0
        if place > 0:
            before = clips[order[place - 1]]
            before_end = before.get("start", 0) + before.get("length", 0)
            if before_end > start:
                fade_in = max(fade_in, min(before_end, end) - start)
        if place + 1 < len(order):
            after = clips[order[place + 1]]
            if after.get("start", 0) < end:
                fade_out = max(fade_out, end - max(after.get("start", 0), start))
        found[i] = (fade_in, fade_out)
    return found


@lru_cache(maxsize=1)
def _curves():
    """Кривые перехода таблицей: их считает движок (TimelineMath.BlendCurves), сборка пишет в data/generated."""
    try:
        return json.loads(CURVE_TABLE.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return {}


def blend_weight(curve, part):
    """Вес клипа на доле part его перехода (0…1) по кривой curve — те же числа, что у движка. Нет таблицы — плавная."""
    part = min(1.0, max(0.0, part))
    table = _curves().get(curve or "Auto")
    if not table:
        return part * part * (3 - 2 * part)
    at = part * (len(table) - 1)
    low = min(int(at), len(table) - 2)
    return table[low] + (table[low + 1] - table[low]) * (at - low)
