"""Лес: где стоит каждое дерево и какого оно вида. В сцене — одна сжатая строка, как высоты ландшафта.
engine: PG.Core/Terrains/TreeData.cs. Новая строка начинается с «2:» — у дерева пять чисел (x, z, поворот, размер, вид);
старая — четыре, все деревья в ней первого вида."""
import base64
from functools import lru_cache
import zlib

import numpy

MOST = 100_000
COLUMNS = 5                 # x, z, поворот, размер, вид (номер строки Kinds)
VERSION = "2:"


@lru_cache(maxsize=32)
def places_of(text):
    kinds = text.startswith(VERSION)
    columns = COLUMNS if kinds else 4
    try:
        raw = zlib.decompressobj().decompress(base64.b64decode(text[len(VERSION):] if kinds else text, validate=True), MOST * columns * 4)
        array = numpy.frombuffer(raw[:len(raw) // (columns * 4) * (columns * 4)], "<f4").reshape(-1, columns)
        if not kinds:
            array = numpy.hstack([array, numpy.zeros((len(array), 1), "<f4")])
    except (ValueError, zlib.error):
        array = numpy.zeros((0, COLUMNS), "<f4")
    array = array[numpy.isfinite(array).all(1)]
    array.setflags(write=False)
    return array


def packed(places):
    """Сжать места; у дерева 5 чисел, а без вида (4) — первого вида."""
    array = numpy.asarray(places, "<f4").reshape(len(places), -1) if len(places) else numpy.zeros((0, COLUMNS), "<f4")
    if array.shape[1] == 4:
        array = numpy.hstack([array, numpy.zeros((len(array), 1), "<f4")])
    return VERSION + base64.b64encode(zlib.compress(array.tobytes(), 1)).decode()
