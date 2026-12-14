"""Лес: где стоит каждое дерево. В сцене — одна сжатая строка, как высоты ландшафта. engine: PG.Core/Terrains/TreeData.cs."""
import base64
from functools import lru_cache
import math
import zlib

import numpy as np

MOST = 100_000
COLUMNS = 4                 # x, z, поворот, размер


@lru_cache(maxsize=32)
def places_of(text):
    try:
        raw = zlib.decompressobj().decompress(base64.b64decode(text, validate=True), MOST * COLUMNS * 4)
        array = np.frombuffer(raw[:len(raw) // 16 * 16], "<f4").reshape(-1, COLUMNS)
    except (ValueError, zlib.error):
        array = np.zeros((0, COLUMNS), "<f4")
    array = array[np.isfinite(array).all(1)]
    array.setflags(write=False)
    return array


def packed(places):
    return base64.b64encode(zlib.compress(np.asarray(places, "<f4").tobytes(), 1)).decode()


def planted(values, x, z, radius, gap, count, rng):
    """Посадить до count деревьев в круге, не ближе gap друг к другу. x, z — от объекта."""
    old = places_of(values["Places"])
    near = old[np.abs(old[:, :2] - (x, z)).max(1) < radius + gap][:, :2].tolist() if len(old) else []
    fresh = []
    for _ in range(count * 4):
        if len(fresh) >= count or len(old) + len(fresh) >= MOST:
            break
        far = radius * math.sqrt(rng.random())
        turn = rng.random() * math.tau
        at = x + far * math.cos(turn), z + far * math.sin(turn)
        if all(math.dist(at, other) >= gap for other in near):
            near.append(at)
            low, high = sorted((values["MinScale"], values["MaxScale"]))
            fresh.append((*at, rng.random() * math.tau, low + (high - low) * rng.random()))
    return {**values, "Places": packed(np.vstack([old, np.array(fresh, "<f4")]))} if fresh else values


def cleared(values, x, z, radius):
    old = places_of(values["Places"])
    left = old[((old[:, :2] - (x, z)) ** 2).sum(1) > radius * radius]
    return {**values, "Places": packed(left)} if len(left) < len(old) else values
