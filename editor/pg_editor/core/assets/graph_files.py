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


REFERENCES = ("group", "layer")          # у записи — id другой записи того же файла: группа узла, его слой


def with_file(nodes, key):
    """Записи файла для документа. Номера свои: два файла — копии друг друга — не перепутаются.
    Всё, что ссылается на запись по номеру, едет следом: концы провода, группа и слой узла и поля-ссылки на узел
    (начальное состояние слоя «Аниматора» — строка, равная id узла)."""
    names = {node: new_id() for node in nodes}
    result = {}
    for node_key, node in nodes.items():
        moved = {**node, "file": key}
        if node["type"] == "link":
            for end in ("from", "to"):
                moved[end] = [names[node[end][0]], node[end][1]]
        for reference in REFERENCES:
            if node.get(reference) in names:
                moved[reference] = names[node[reference]]
        if isinstance(node.get("values"), dict):
            moved["values"] = {name: names.get(value, value) if isinstance(value, str) else value for name, value in node["values"].items()}
        result[names[node_key]] = moved
    return result


def by_file(items):
    """{файл: его записи} по разделу документа."""
    result = {}
    for item_key, item in items.items():
        if key := item.get("file"):
            result.setdefault(key, {})[item_key] = {key: x for key, x in item.items() if key != "file"}
    return result
