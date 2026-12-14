"""Файл Unity (сцена или префаб) со всеми вложенными префабами: раскрыты, правки поверх, удалённое убрано.

Раскрытый объект получает номер «номер вставки XOR номер в префабе». Внешний файл упоминает объекты вставки заглушками
(stripped): у заглушки свой номер, а какой это объект — говорят вставка и пара (файл префаба, номер в нём). Все ссылки
на заглушку переводятся на раскрытый объект. Правки находят объект по той же паре.
Модель (FBX) Unity тоже вставляет как префаб; её внутренности в файле не описаны, поэтому она — один объект с моделью.
"""
import copy
from dataclasses import dataclass, field
from pathlib import Path
import re

from .unity_yaml import parse

MASK = 0x7FFFFFFFFFFFFFFF
HEADER = re.compile(r"^--- !u!(\d+) &(-?\d+)([^\n]*)\n[^\n]*\n", re.M)
INSTANCE = "1001"
OBJECT = "1"
PLACE = "4"
RECT = "224"
MODEL = "model"                                 # не вид Unity: объект — вставленная модель (FBX), в data["guid"] её файл
# так Unity нумерует корень модели
MODEL_OBJECT = 919132149155446097
MODEL_PLACE = -8679921383154817045


@dataclass
class Node:
    kind: str                                   # вид записи Unity: 1 — объект, 4 — место, 114 — скрипт…
    data: dict
    sources: set = field(default_factory=set)   # (файл, номер в нём) на всех уровнях вложенности: по ним находят правки


def _records(text):
    """[(вид, номер, заглушка ли, запись)]. Заглушка — объект вложенного префаба, который внешний файл только упоминает."""
    marks = list(HEADER.finditer(text))
    for n, mark in enumerate(marks):
        end = marks[n + 1].start() if n + 1 < len(marks) else len(text)
        body = parse(text[mark.end():end])
        yield mark[1], int(mark[2]), "stripped" in mark[3], body if isinstance(body, dict) else {}


def _remap(value, inner, instance):
    """Ссылки внутри префаба ({fileID} без guid) — на номера во внешнем файле."""
    if isinstance(value, dict):
        if "fileID" in value and not value.get("guid") and _int(value["fileID"]) in inner:
            return {**value, "fileID": str((instance ^ _int(value["fileID"])) & MASK)}
        return {k: _remap(v, inner, instance) for k, v in value.items()}
    if isinstance(value, list):
        return [_remap(v, inner, instance) for v in value]
    return value


def _int(text):
    try:
        return int(text)
    except (TypeError, ValueError):
        return 0


def _alias(value, alias):
    if isinstance(value, dict):
        if "fileID" in value and not value.get("guid") and _int(value["fileID"]) in alias:
            return {**value, "fileID": str(alias[_int(value["fileID"])])}
        return {k: _alias(v, alias) for k, v in value.items()}
    if isinstance(value, list):
        return [_alias(v, alias) for v in value]
    return value


def _model(path, guid):
    """Модель как префаб: объект с именем файла, его место и запись «что за модель»."""
    marker = MODEL_OBJECT ^ 1
    return {MODEL_OBJECT: Node(OBJECT, {"m_Name": path.stem, "m_IsActive": "1", "m_Component": [{"component": {"fileID": str(MODEL_PLACE)}}, {"component": {"fileID": str(marker)}}]}, {(guid, MODEL_OBJECT)}),
            MODEL_PLACE: Node(PLACE, {"m_GameObject": {"fileID": str(MODEL_OBJECT)}, "m_LocalPosition": {}, "m_LocalRotation": {"w": "1"}, "m_LocalScale": {"x": "1", "y": "1", "z": "1"},
                                      "m_Father": {"fileID": "0"}, "m_Children": []}, {(guid, MODEL_PLACE)}),
            marker: Node(MODEL, {"m_GameObject": {"fileID": str(MODEL_OBJECT)}, "guid": guid, "path": str(path)}, {(guid, marker)})}


def _part_material(model, target, mod):
    """Префаб поменял материал части вставленной модели (листва, ствол): {номер рисовальщика: {слот: ссылка}}."""
    found = re.fullmatch(r"m_Materials\.Array\.data\[(\d+)\]", str(mod.get("propertyPath", "")))
    if found and ref(mod.get("objectReference")):
        model.setdefault("part_materials", {}).setdefault(str(_int(target.get("fileID"))), {})[int(found.group(1))] = mod["objectReference"]


def ref(value):
    """Номер записи из ссылки {fileID: …}; 0 — ссылки нет."""
    return _int(value.get("fileID")) if isinstance(value, dict) else 0


def set_path(data, path, value):
    """Правка Unity: «m_LocalPosition.x», «m_Materials.Array.data[1]», «m_Children.Array.size»."""
    parts = path.split(".")
    at = data
    for n, part in enumerate(parts):
        last = n == len(parts) - 1
        if part == "Array":
            continue
        index = re.fullmatch(r"data\[(\d+)\]", part)
        if index or part == "size":
            if not isinstance(at, list):
                return
            if part == "size":
                size = _int(value)
                del at[size:]
                at.extend({} for _ in range(size - len(at)))
                return
            i = int(index[1])
            at.extend({} for _ in range(i + 1 - len(at)))
            if last:
                at[i] = value
            elif not isinstance(at[i], (dict, list)):
                at[i] = {}
            at = at[i]
            continue
        if not isinstance(at, dict):
            return
        if last:
            at[part] = value
        else:
            if not isinstance(at.get(part), (dict, list)):
                at[part] = [] if parts[n + 1] == "Array" else {}
            at = at[part]


class Loader:
    """Читает файлы проекта Unity. find(guid) -> путь; один и тот же префаб раскрывается один раз."""

    def __init__(self, find):
        self.find = find
        self.cache = {}

    def load(self, path, guid=""):
        key = str(path)
        if key not in self.cache:
            self.cache[key] = {}                # от циклов: префаб внутри самого себя
            self.cache[key] = self._read(Path(path), guid)
        return self.cache[key]

    def _read(self, path, guid):
        nodes = {}
        instances = []
        stubs = []
        indexes = {}
        for kind, number, stripped, data in _records(path.read_text(encoding="utf-8", errors="replace")):
            if kind == INSTANCE:
                instances.append((number, data))
            elif stripped:
                stubs.append((kind, number, data))
            else:
                nodes[number] = Node(kind, data, {(guid, number)})
        for number, data in instances:
            indexes[number] = self._expand(nodes, number, data, guid)
        alias = self._stubs(stubs, indexes)
        if alias:
            for node in nodes.values():
                node.data = _alias(node.data, alias)
        return nodes

    @staticmethod
    def _stubs(stubs, indexes):
        """Номер заглушки -> номер раскрытого объекта."""
        alias = {}
        for kind, number, data in stubs:
            source = data.get("m_CorrespondingSourceObject") or {}
            index = indexes.get(ref(data.get("m_PrefabInstance"))) or {}
            found = index.get((source.get("guid", ""), _int(source.get("fileID"))))
            if found is None and index.get("model") is not None:        # часть модели (кость): пока — сама модель
                found = index["model"][0 if kind == OBJECT else 1]
            if found is not None:
                alias[number] = found
        return alias

    def _expand(self, nodes, instance, data, guid):
        source = (data.get("m_SourcePrefab") or {}).get("guid", "")
        path = self.find(source)
        if path is None:
            return {}
        inner = self.load(path, source) if Path(path).suffix.lower() in (".prefab", ".unity") else _model(Path(path), source)
        index = {}
        for number, node in inner.items():
            new = (instance ^ number) & MASK
            nodes[new] = Node(node.kind, _remap(copy.deepcopy(node.data), inner, instance), {*node.sources, (guid, new)})
            for s in nodes[new].sources:
                index[s] = new
        change = data.get("m_Modification") or {}
        marker = nodes.get((instance ^ MODEL_OBJECT ^ 1) & MASK)
        for mod in change.get("m_Modifications") or []:
            target = mod.get("target") or {}
            at = index.get((target.get("guid", ""), _int(target.get("fileID"))))
            if at is None and marker is not None and marker.kind == MODEL:
                _part_material(marker.data, target, mod)          # материал части модели — по её номеру, разберёт unity_parts
            if at is not None and mod.get("propertyPath"):
                reference = mod.get("objectReference") or {}
                value = reference if ref(reference) else mod.get("value", "")
                set_path(nodes[at].data, str(mod["propertyPath"]), value)
        for gone in [*(change.get("m_RemovedComponents") or []), *(change.get("m_RemovedGameObjects") or [])]:
            nodes.pop(index.get((gone.get("guid", ""), ref(gone))), None)
        self._attach(nodes, inner, instance, change.get("m_TransformParent"))
        if any(n.kind == MODEL for n in inner.values()):
            index["model"] = ((instance ^ MODEL_OBJECT) & MASK, (instance ^ MODEL_PLACE) & MASK)
        return index

    @staticmethod
    def _attach(nodes, inner, instance, parent):
        """Корень вставки встаёт к родителю, которого назвал внешний файл."""
        for number, node in inner.items():
            if node.kind in (PLACE, RECT) and not ref(node.data.get("m_Father")):
                root = nodes.get((instance ^ number) & MASK)
                if root is not None:
                    root.data["m_Father"] = parent or {"fileID": "0"}
