"""Номера частей модели FBX, как их считает Unity (её деревья WWT 10.12: материалы листвы и ствола префаб назначает
по этим номерам, а таблицы «номер → имя» в .meta нет — Unity вычисляет их сама).

Номер = XXH64 (зерно 0) строки «Type:<тип>-><путь>0», прочитанный как знаковое 64-битное. Путь — от «//RootNode/root»:
у объекта — имена узлов через «/», у компонента — ещё и его тип: «//RootNode/root/Ветки_LOD0/MeshRenderer».
Если в файле один верхний узел, он и есть «root». Проверено на её Pine_Tree_2.fbx: все номера префаба совпали
(корень 919132149155446097, его Transform -8679921383154817045 — те же, что зашиты в unity_graph).
Источник правила — разбор awaken3d.dev («Computing Unity's fileIDs»)."""
import json
from pathlib import Path
import struct

_M = (1 << 64) - 1
_P1 = 11400714785074694791
_P2 = 14029467366897019727
_P3 = 1609587929392839161
_P4 = 9650029242287828579
_P5 = 2870177450012600261
RENDERERS = ("MeshRenderer", "SkinnedMeshRenderer")


def _rotl(x, r):
    return ((x << r) | (x >> (64 - r))) & _M


def _round(acc, value):
    return (_rotl((acc + value * _P2) & _M, 31) * _P1) & _M


def _word(data, at, size):
    return int.from_bytes(data[at:at + size], "little")


def xxh64(data, seed=0):
    """XXH64 — как у Unity (UNITY_XXH64)."""
    n = len(data)
    i = 0
    if n >= 32:
        v = [(seed + _P1 + _P2) & _M, (seed + _P2) & _M, seed, (seed - _P1) & _M]
        while i + 32 <= n:
            v = [_round(v[k], _word(data, i + 8 * k, 8)) for k in range(4)]
            i += 32
        h = (_rotl(v[0], 1) + _rotl(v[1], 7) + _rotl(v[2], 12) + _rotl(v[3], 18)) & _M
        for value in v:
            h = ((h ^ _round(0, value)) * _P1 + _P4) & _M
    else:
        h = (seed + _P5) & _M
    h = (h + n) & _M
    while i + 8 <= n:
        h = (_rotl(h ^ _round(0, _word(data, i, 8)), 27) * _P1 + _P4) & _M
        i += 8
    if i + 4 <= n:
        h = (_rotl(h ^ ((_word(data, i, 4) * _P1) & _M), 23) * _P2 + _P3) & _M
        i += 4
    while i < n:
        h = (_rotl(h ^ ((data[i] * _P5) & _M), 11) * _P1) & _M
        i += 1
    h ^= h >> 33
    h = (h * _P2) & _M
    h ^= h >> 29
    h = (h * _P3) & _M
    return h ^ (h >> 32)


def file_id(kind, path):
    """Номер объекта Unity: kind — тип («GameObject», «MeshRenderer»), path — его путь от «//RootNode/root»."""
    value = xxh64(f"Type:{kind}->{path}0".encode())
    return value - (1 << 64) if value >= 1 << 63 else value


def _nodes(model):
    """(имена, дети, верхние узлы) из .glb."""
    raw = Path(model).read_bytes()
    size = struct.unpack("<I", raw[12:16])[0]
    gltf = json.loads(raw[20:20 + size])
    nodes = gltf.get("nodes", [])
    scenes = gltf.get("scenes") or [{"nodes": list(range(len(nodes)))}]
    return [n.get("name", "") for n in nodes], [n.get("children", []) for n in nodes], scenes[gltf.get("scene", 0)].get("nodes", [])


def renderers(model):
    """{номер рисовальщика Unity: имя узла} для частей модели .glb (переведённой из того же FBX)."""
    names, children, tops = _nodes(model)
    result = {}

    def walk(index, path):
        here = f"{path}/{names[index]}"
        for kind in RENDERERS:
            result[file_id(kind, f"{here}/{kind}")] = names[index]
        for child in children[index]:
            walk(child, here)
    # один верхний узел сливается с корнем модели — его дети лежат прямо под «root»
    starts = children[tops[0]] if len(tops) == 1 else tops
    for top in starts:
        walk(top, "//RootNode/root")
    return result
