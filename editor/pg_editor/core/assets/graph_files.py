"""Графы на диске: {"format": номер, "nodes": {id: узел или провод}}.

Открытые графы лежат в разделе документа все вместе; у каждой записи поле file — из какого она файла.
"""
import json
from pathlib import Path

from ..document import new_id, write_file
from ..sections import SECTIONS


def read(path, section):
    """(номер формата, узлы). ValueError, если файл испорчен."""
    try:
        raw = json.loads(Path(path).read_text(encoding="utf-8"))
        nodes = raw["nodes"]
        SECTIONS[section].repair(nodes)
    except (KeyError, TypeError, AttributeError, IndexError) as error:
        raise ValueError(f"bad graph: {error!r}") from error
    return raw.get("format", 1), nodes


def write(path, nodes, version):
    write_file(path, {"format": version, "nodes": nodes})


def with_file(nodes, key):
    """Записи файла для документа. Номера свои: два файла — копии друг друга — не перепутаются."""
    names = {i: new_id() for i in nodes}
    result = {}
    for i, v in nodes.items():
        ends = {end: [names[v[end][0]], v[end][1]] for end in ("from", "to")} if v["type"] == "link" else {}
        result[names[i]] = {**v, **ends, "file": key}
    return result


def by_file(items):
    """{файл: его записи} по разделу документа."""
    result = {}
    for i, v in items.items():
        if key := v.get("file"):
            result.setdefault(key, {})[i] = {k: x for k, x in v.items() if k != "file"}
    return result
