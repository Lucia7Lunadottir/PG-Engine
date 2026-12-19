"""Контроллеры анимаций на диске (*.pgcontroller) — граф «Аниматор» на общем API графов
(engine/src/PG.Game/Graphs/Animator/AnimatorGraph.cs): {"format", "kind": "AnimatorGraph", "values": {Parameters},
"layers": [...], "nodes": {id: State, Group, Entry, AnyState, Exit или переход-провод}}.

Для app/graphs.py — то же, что shader_files и vfx_files: узлы лежат в разделе вкладки «Аниматор» под своими именами.
Файл старого вида (до 20.12.2026: {"parameters", "layers": [{states, transitions}]}) переводится при чтении
(core/anim/controller_graph.py), а записывается уже новым — игра читает оба."""
import json
from pathlib import Path

from .. import graph_settings
from ..anim import controller_graph
from ..document import new_id, write_file
from ..sections import SECTIONS
from .graph_files import by_file, with_file  # noqa: F401 — тот же порядок записей, что у Shader Graph и VFX

SUFFIX = ".pgcontroller"
SECTION = "animator"
KIND = controller_graph.KIND
FORMAT = controller_graph.FORMAT


def is_old(raw):
    """Файл старого вида: слои со словарём состояний, без "kind"."""
    return raw.get("kind") != KIND


def parse(raw):
    """Словарь из файла (любого вида) → записи для документа. ValueError, если он испорчен."""
    try:
        if is_old(raw):
            raw = controller_graph.to_graph(raw)
        nodes = dict(raw["nodes"])
        nodes.update(graph_settings.from_file(raw, KIND, new_id))           # параметры и слои — служебными записями
        graph_settings.put_in_first_layer(nodes)
        controller_graph.any_on_every_level(nodes)
        SECTIONS[SECTION].repair(nodes)
    except (KeyError, TypeError, AttributeError, IndexError, ValueError) as error:
        raise ValueError(f"bad controller: {error!r}") from error
    return nodes


def load(path):
    """ValueError, если файл испорчен."""
    try:
        raw = json.loads(Path(path).read_text(encoding="utf-8"))
    except json.JSONDecodeError as error:
        raise ValueError(f"bad controller: {error}") from error
    if not isinstance(raw, dict):
        raise ValueError("bad controller: not an object")
    return parse(raw)


def as_file(nodes):
    """Записи одного контроллера → словарь файла (его же получает игра)."""
    plain = {node_key: node for node_key, node in nodes.items() if not graph_settings.is_service(node)}
    return {"format": FORMAT, "kind": KIND, **graph_settings.to_file(nodes), "nodes": plain}


def games(items, files=None):
    """Открытые контроллеры для игры: {файл: словарь файла}; files — только эти."""
    return {key: as_file(nodes) for key, nodes in by_file(items).items() if files is None or key in files}


def save(path, nodes):
    write_file(path, as_file(nodes))


def starter():
    """Новый контроллер: один слой Base Layer, на нём Entry, Any State и Exit — как в новом контроллере Unity."""
    return parse(controller_graph.to_graph({"parameters": [], "layers": [{"name": graph_settings.FIRST_LAYER, "weight": 1.0, "mask": None,
                                                                          "default": "", "states": {}, "groups": {}, "transitions": []}]}))


def learn(_key, _nodes):
    """Контроллер ничего не отдаёт другим вкладкам."""
    return False


def forget():
    pass


def stores():
    return ()
