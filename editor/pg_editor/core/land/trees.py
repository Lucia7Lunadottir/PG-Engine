"""Лес: где стоит каждое дерево и какого оно вида. В сцене — одна сжатая строка, как высоты ландшафта.
engine: PG.Core/Terrains/TreeData.cs. Новая строка начинается с «2:» — у дерева пять чисел (x, z, поворот, размер, вид);
старая — четыре, все деревья в ней первого вида."""
import base64
from functools import lru_cache
import math
import zlib

import numpy as np

MOST = 100_000
COLUMNS = 5                 # x, z, поворот, размер, вид (номер строки Kinds)
VERSION = "2:"


@lru_cache(maxsize=32)
def places_of(text):
    kinds = text.startswith(VERSION)
    columns = COLUMNS if kinds else 4
    try:
        raw = zlib.decompressobj().decompress(base64.b64decode(text[len(VERSION):] if kinds else text, validate=True), MOST * columns * 4)
        array = np.frombuffer(raw[:len(raw) // (columns * 4) * (columns * 4)], "<f4").reshape(-1, columns)
        if not kinds:
            array = np.hstack([array, np.zeros((len(array), 1), "<f4")])
    except (ValueError, zlib.error):
        array = np.zeros((0, COLUMNS), "<f4")
    array = array[np.isfinite(array).all(1)]
    array.setflags(write=False)
    return array


def packed(places):
    """Сжать места; у дерева 5 чисел, а без вида (4) — первого вида."""
    array = np.asarray(places, "<f4").reshape(len(places), -1) if len(places) else np.zeros((0, COLUMNS), "<f4")
    if array.shape[1] == 4:
        array = np.hstack([array, np.zeros((len(array), 1), "<f4")])
    return VERSION + base64.b64encode(zlib.compress(array.tobytes(), 1)).decode()


def weights_of(values):
    """Веса видов деревьев (строк Kinds); видов нет — один."""
    rows = values.get("Kinds") or []
    return [max(float(row.get("Weight", 1) or 0), 0.0) for row in rows] or [1.0]


def pick(weights, random):
    """Номер вида по случайному числу 0…1 с учётом весов (у всех 0 — первый). engine: TreeKinds.Pick."""
    total = sum(weights)
    if total <= 0:
        return 0
    at = random * total
    for i, weight in enumerate(weights):
        at -= weight
        if at < 0:
            return i
    return len(weights) - 1


def planted(values, x, z, radius, gap, count, rng):
    """Посадить до count деревьев в круге, не ближе gap друг к другу. x, z — от объекта."""
    old = places_of(values["Places"])
    near = old[np.abs(old[:, :2] - (x, z)).max(1) < radius + gap][:, :2].tolist() if len(old) else []
    fresh = []
    weights = weights_of(values)
    for _ in range(count * 4):
        if len(fresh) >= count or len(old) + len(fresh) >= MOST:
            break
        far = radius * math.sqrt(rng.random())
        turn = rng.random() * math.tau
        at = x + far * math.cos(turn), z + far * math.sin(turn)
        if all(math.dist(at, other) >= gap for other in near):
            near.append(at)
            low, high = sorted((values["MinScale"], values["MaxScale"]))
            fresh.append((*at, rng.random() * math.tau, low + (high - low) * rng.random(), pick(weights, rng.random())))
    return {**values, "Places": packed(np.vstack([old, np.array(fresh, "<f4")]))} if fresh else values


def cleared(values, x, z, radius):
    old = places_of(values["Places"])
    left = old[((old[:, :2] - (x, z)) ** 2).sum(1) > radius * radius]
    return {**values, "Places": packed(left)} if len(left) < len(old) else values
