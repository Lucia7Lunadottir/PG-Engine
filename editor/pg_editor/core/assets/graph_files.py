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
    names = {node: new_id() for node in nodes}
    result = {}
    for node_key, node in nodes.items():
        ends = {end: [names[node[end][0]], node[end][1]] for end in ("from", "to")} if node["type"] == "link" else {}
        result[names[node_key]] = {**node, **ends, "file": key}
    return result


def by_file(items):
    """{файл: его записи} по разделу документа."""
    result = {}
    for item_key, item in items.items():
        if key := item.get("file"):
            result.setdefault(key, {})[item_key] = {key: x for key, x in item.items() if key != "file"}
    return result
