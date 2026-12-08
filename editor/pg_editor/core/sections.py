"""Правила разделов документа. Каждый раздел сам знает, как удалять, копировать и чинить свои записи.

Новый раздел = новый класс + строка в SECTIONS. Document при этом не меняется.
"""
from abc import ABC, abstractmethod
from copy import deepcopy

from . import migrations, schema


class Section(ABC):
    in_scene_file = True        # хранить ли раздел внутри файла сцены

    def saved(self, items):
        """Что из раздела пишется в файл сцены."""
        return items

    def with_dependents(self, _items, ids):
        """Что ещё исчезнет вместе с ids."""
        return set(ids)

    @abstractmethod
    def clone(self, items, ids, make_id):
        """Копии записей: ({новый id: запись}, {старый id: новый id})."""

    @abstractmethod
    def repair(self, items):
        """Проверить и починить записи из файла. Бросает KeyError/TypeError, если нельзя."""


class SceneSection(Section):
    def with_dependents(self, items, ids):
        result, grew = set(ids), True
        while grew:
            more = {i for i, e in items.items() if e["parent"] in result} - result
            result |= more
            grew = bool(more)
        return result

    def clone(self, items, ids, make_id):
        mapping = {i: make_id() for i in self.with_dependents(items, ids) if i in items}
        copies = {new: deepcopy(items[old]) for old, new in mapping.items()}
        for item in copies.values():
            item["parent"] = mapping.get(item["parent"], item["parent"])
        return copies, mapping

    def repair(self, items):
        for item in items.values():
            for key, default in (("parent", None), ("active", True), ("order", 0), ("folder", False)):
                item.setdefault(key, default)
            item["name"] = str(item["name"])
            source = item.get("source")
            if source is not None and not (isinstance(source, dict) and all(
                    isinstance(source.get(k), str) for k in ("prefab", "id"))):
                del item["source"]
            if not isinstance(item.get("layer", ""), str):
                del item["layer"]
            if "tags" in item and not (isinstance(item["tags"], list) and all(isinstance(t, str) for t in item["tags"])):
                del item["tags"]
            migrations.split_hero(item)
            components = item["components"]
            off = item.pop("off", None)
            if isinstance(off, list) and (off := sorted(n for n in off if isinstance(n, str) and n in components and n != "Transform")):
                item["off"] = off
            if not item["folder"]:
                components.setdefault("Transform", {})
            for name, fields in schema.COMPONENTS.items():
                if name in components:          # неизвестные компоненты сохраняем как есть
                    components[name] = schema.fill(migrations.upgrade(name, components[name]), fields)
        for start, item in items.items():
            self._break_bad_parent(items, start, item)

    @staticmethod
    def _break_bad_parent(items, start, item):
        """Потерянный родитель или круг: объект становится корневым."""
        seen, parent = {start}, item["parent"]
        while parent is not None:
            if parent not in items or parent in seen:
                item["parent"] = None
                return
            seen.add(parent)
            parent = items[parent]["parent"]


class ShiftedSection(Section):
    """Копии встают чуть в стороне."""
    SHIFT = 24

    def clone(self, items, ids, make_id):
        mapping = {i: make_id() for i in ids}
        copies = {new: deepcopy(items[old]) for old, new in mapping.items()}
        for item in copies.values():
            item["x"] += self.SHIFT
            item["y"] += self.SHIFT
        return copies, mapping


class UiSection(ShiftedSection):
    """Элементы интерфейса лежат друг в друге, как объекты сцены."""

    def with_dependents(self, items, ids):
        return SceneSection.with_dependents(self, items, ids)

    def clone(self, items, ids, make_id):
        copies, mapping = super().clone(items, [i for i in self.with_dependents(items, ids) if i in items], make_id)
        for old, new in mapping.items():
            parent = items[old]["parent"]
            copies[new]["parent"] = mapping.get(parent, parent)
            if parent in mapping:               # ребёнок стоит в своём родителе там же
                copies[new] |= {"x": items[old]["x"], "y": items[old]["y"]}
        return copies, mapping

    def repair(self, items):
        for i, item in items.items():
            items[i] = {"order": 0, "parent": None, "active": True, **schema.fill(item, schema.UI_TYPES[item["type"]])}
        for start, item in items.items():
            SceneSection._break_bad_parent(items, start, item)


class GraphSection(ShiftedSection):
    def __init__(self, node_types):
        self.types = node_types

    def saved(self, items):                     # графы из своих файлов живут в этих файлах
        return {i: v for i, v in items.items() if not v.get("file")}

    def with_dependents(self, items, ids):      # вместе с узлом исчезают его провода
        ids = set(ids)
        return ids | {i for i, v in items.items() if v["type"] == "link" and {v["from"][0], v["to"][0]} & ids}

    def clone(self, items, ids, make_id):
        copies, mapping = super().clone(items, [i for i in ids if items[i]["type"] != "link"], make_id)
        for item in items.values():
            if item["type"] == "link" and item["from"][0] in mapping and item["to"][0] in mapping:
                copies[make_id()] = {**item, "from": [mapping[item["from"][0]], item["from"][1]],
                                     "to": [mapping[item["to"][0]], item["to"][1]]}
        return copies, mapping

    def repair(self, items):
        for item in items.values():
            if item["type"] != "link":
                item["x"], item["y"] = float(item["x"]), float(item["y"])
                item["values"] = schema.fill(item.get("values"), self.types[item["type"]].fields)
        for i in [i for i, v in items.items() if v["type"] == "link" and not self._link_ok(items, v)]:
            del items[i]

    def _link_ok(self, items, link):
        (a, out), (b, inp) = link["from"], link["to"]
        return (a in items and b in items and out in self.types[items[a]["type"]].outputs
                and inp in self.types[items[b]["type"]].inputs)


class PrefabSection(Section):
    """Образцы префабов, которые использует сцена: {путь: {root, items}}."""
    scene = SceneSection()

    def clone(self, items, ids, make_id):
        return {}, {}

    def repair(self, items):
        for prefab in items.values():
            self.scene.repair(prefab["items"])
            roots = [i for i, v in prefab["items"].items() if v["parent"] is None]
            if roots != [prefab["root"]] or prefab["items"][prefab["root"]]["folder"]:
                raise ValueError("prefab must have one root")


class MaterialSection(Section):
    """Открытые материалы: у каждого свой файл, в сцену они не пишутся."""
    in_scene_file = False

    def clone(self, items, ids, make_id):
        return {}, {}

    def repair(self, items):
        items.clear()


class ModelSection(MaterialSection):
    """Открытые настройки моделей: у каждой свой файл .pgmodel."""


class ClipSection(MaterialSection):
    """Открытые анимации: у каждой свой файл .pganim."""


class ControllerSection(MaterialSection):
    """Открытые контроллеры анимаций: у каждого свой файл .pgcontroller."""


class PageSection(MaterialSection):
    """Открытые страницы интерфейса: файлы .html."""


class DataSection(MaterialSection):
    """Открытые файлы данных .pgdata."""


class InputSection(Section):
    """Управление: одно на весь проект, в своём файле."""
    in_scene_file = False

    def clone(self, items, ids, make_id):
        return {}, {}

    def repair(self, items):
        items.clear()


SECTIONS = {"mixer": InputSection(), "data": DataSection(), "pages": PageSection(), "controllers": ControllerSection(), "clips": ClipSection(), "models": ModelSection(), "input": InputSection(), "materials": MaterialSection(), "scene": SceneSection(), "prefabs": PrefabSection(), "ui": UiSection(),
            **{name: GraphSection(types) for name, types in schema.GRAPHS.items()}}
