"""Правила разделов документа. Каждый раздел сам знает, как удалять, копировать и чинить свои записи.

Новый раздел = новый класс + строка в SECTIONS. Document при этом не меняется.
"""
from abc import ABC, abstractmethod
from copy import deepcopy

from . import migrations, schema
from .logic import ports as logic_ports


class Section(ABC):
    """
    Общий предок разделов. ABC — «абстрактный класс» (как abstract class в C#): методы с @abstractmethod
    наследник обязан написать сам, иначе Python не даст создать объект.
    """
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


def relink(record, mapping):
    """Копия записи, где ссылки на объекты (id в полях компонентов, цели событий) переведены по mapping {старый id: новый}.
    Как в Unity: кнопка копии префаба включает панель этой же копии, а не образца."""
    def walk(value):
        if isinstance(value, str):
            return mapping.get(value, value)
        if isinstance(value, list):
            return [walk(one) for one in value]
        if isinstance(value, dict):
            return {key: walk(one) for key, one in value.items()}
        return value
    result = deepcopy(record)
    if isinstance(result.get("components"), dict):
        result["components"] = walk(result["components"])
    return result


class SceneSection(Section):
    """Объекты сцены: удаляются и копируются вместе с детьми; из файла чинится всё, что могло испортиться."""

    def with_dependents(self, items, ids):
        """ids и все их дети, внуки… — до тех пор, пока находятся новые."""
        result = set(ids)
        grew = True
        while grew:
            more = {item_key for item_key, item in items.items() if item["parent"] in result} - result
            result |= more
            grew = bool(more)
        return result

    def clone(self, items, ids, make_id):
        """Копии вместе с детьми; у копий-детей родитель — копия, а не оригинал."""
        mapping = {with_dependent: make_id() for with_dependent in self.with_dependents(items, ids) if with_dependent in items}
        copies = {new: relink(items[old], mapping) for old, new in mapping.items()}       # ссылки внутри копии — на копии
        for item in copies.values():
            item["parent"] = mapping.get(item["parent"], item["parent"])
        return copies, mapping

    def repair(self, items):
        """Объекты из файла: недостающее — по умолчанию, испорченное — убрать, старые поля — в новый вид."""
        for item in items.values():
            self._fill_basics(item)
            self._drop_bad_links(item)
            migrations.split_hero(item)
            self._repair_switched_off(item)
            self._repair_components(item)
        for start, item in items.items():
            self._break_bad_parent(items, start, item)

    @staticmethod
    def _fill_basics(item):
        """Родитель, включён, порядок, папка — если в файле их нет; имя — всегда строкой."""
        for key, default in (("parent", None), ("active", True), ("order", 0), ("folder", False)):
            item.setdefault(key, default)
        item["name"] = str(item["name"])

    @staticmethod
    def _drop_bad_links(item):
        """Связь с префабом, слой и теги неверного вида — убрать (объект останется, без них)."""
        source = item.get("source")
        good_source = isinstance(source, dict) and all(isinstance(source.get(key_name), str) for key_name in ("prefab", "id"))
        if source is not None and not good_source:
            del item["source"]
        if not isinstance(item.get("layer", ""), str):
            del item["layer"]
        tags = item.get("tags")
        if "tags" in item and not (isinstance(tags, list) and all(isinstance(tag, str) for tag in tags)):
            del item["tags"]

    @staticmethod
    def _repair_switched_off(item):
        """Список выключенных компонентов: только те, что у объекта есть, без Transform, по алфавиту."""
        off = item.pop("off", None)
        if not isinstance(off, list):
            return
        components = item["components"]
        kept = sorted(component_name for component_name in off if isinstance(component_name, str) and component_name in components and component_name != "Transform")
        if kept:
            item["off"] = kept

    @staticmethod
    def _repair_components(item):
        """Transform у каждого объекта (кроме папки); известные компоненты — в новый вид и с полями по умолчанию."""
        components = item["components"]
        if not item["folder"]:
            components.setdefault("Transform", {})
        for name, fields in schema.COMPONENTS.items():
            if name in components:          # неизвестные компоненты сохраняем как есть
                components[name] = schema.fill(migrations.upgrade(name, components[name]), fields)

    @staticmethod
    def _break_bad_parent(items, start, item):
        """Потерянный родитель или круг: объект становится корневым."""
        seen = {start}
        parent = item["parent"]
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
        """Копии на SHIFT точек правее и ниже, чтобы не легли ровно поверх."""
        mapping = {item_id: make_id() for item_id in ids}
        copies = {new: relink(items[old], mapping) for old, new in mapping.items()}       # ссылки внутри копии — на копии
        for item in copies.values():
            item["x"] += self.SHIFT
            item["y"] += self.SHIFT
        return copies, mapping


class GraphSection(ShiftedSection):
    """Узлы и провода графа (Shader Graph, VFX Graph, «Логика»). Провод — тоже запись: type "link", from и to."""

    def __init__(self, node_types, section=""):
        self.types = node_types
        self.section = section

    def saved(self, items):                     # графы из своих файлов живут в этих файлах
        return {item_key: item for item_key, item in items.items() if not item.get("file")}

    def with_dependents(self, items, ids):      # вместе с узлом исчезают его провода, с группой — всё, что внутри
        from . import graph_groups, graph_settings
        ids = {item_id for item_id in ids if item_id in items and items[item_id]["type"] != graph_settings.GRAPH}     # поля графа не удаляются
        ids -= graph_settings.last_layers(items, ids)                  # последний слой файла остаётся
        for item_id in list(ids):
            ids |= graph_groups.inside_all(items, item_id)
            if items[item_id]["type"] == graph_settings.LAYER:          # слой уходит со своими узлами
                ids |= {node_key for node_key, node in items.items() if node.get("layer") == item_id}
        return ids | {item_key for item_key, item in items.items() if item["type"] == "link" and {item["from"][0], item["to"][0]} & ids}

    def clone(self, items, ids, make_id):
        """Копии узлов и проводов между ними (провод к нескопированному узлу не копируется)."""
        copies, mapping = super().clone(items, [item_id for item_id in ids if items[item_id]["type"] != "link" and not items[item_id]["type"].startswith("@")], make_id)
        for item in items.values():
            if item["type"] == "link" and item["from"][0] in mapping and item["to"][0] in mapping:
                copies[make_id()] = {**item, "from": [mapping[item["from"][0]], item["from"][1]],
                                     "to": [mapping[item["to"][0]], item["to"][1]]}
        return copies, mapping

    def repair(self, items):
        """Граф из файла: переименованные узлы — под новым именем, значения полей — по описанию узла,
        провода к пропавшим узлам или портам — убрать."""
        for item in items.values():
            item["type"] = migrations.RENAMED_NODES.get(item["type"], item["type"])
        self._keep_unknown(items)
        for item in items.values():
            if item["type"].startswith("@"):
                continue                    # поля графа и слои (core/graph_settings.py): заполнены при чтении файла
            if item["type"] != "link":
                item["x"] = float(item["x"])
                item["y"] = float(item["y"])
                item["values"] = schema.fill(item.get("values"), self.types[item["type"]].fields)
        for link_key in [item_key for item_key, item in items.items() if item["type"] == "link" and not self._link_ok(items, item)]:
            del items[link_key]
        from . import graph_kinds
        for item in items.values():
            if item["type"] == "link" and (wire := graph_kinds.wire_type(self.section, item, items)) is not None:
                item["values"] = schema.fill(item.get("values"), wire.fields)       # поля провода (WireFields) — по описанию

    def _keep_unknown(self, items):
        """Узел «Логики», которого нет (метод [LogicNode] удалили или проект ещё не собран): пустышка, а не испорченный граф."""
        if self.section != "logic":
            from . import graph_kinds
            graph_kinds.keep_unknown(items, self.section)
            return
        from .logic import project_nodes
        links = [item for item in items.values() if item["type"] == "link"]
        for item_key, item in items.items():
            if item["type"] != "link" and item["type"] not in self.types:
                project_nodes.stale(item["type"], {link["to"][1] for link in links if link["to"][0] == item_key}, {link["from"][1] for link in links if link["from"][0] == item_key})

    def _link_ok(self, items, link):
        """Провод цел: оба узла есть, и такие кружки у них есть."""
        source, out = link["from"]
        target, inp = link["to"]
        if source not in items or target not in items:
            return False
        # кружки параметров метода зависят от других узлов и файлов интерфейсов, которые могли ещё не прочитать:
        # такой провод не выбрасываем — иначе при сохранении он пропал бы навсегда
        # то же у вызова чужой логики (её граф прочитают позже — или это тот же граф) и у структур (файлы типов)
        loose = (items[source]["type"] in ("Method", "Split") and out != "Do") or (items[source]["type"] in ("Call", "CallOn") and out == "Result") \
            or (items[target]["type"] in ("Call", "CallOn") and inp not in ("Do", "Target")) or items[target]["type"] == "Make"
        return loose or (out in logic_ports.ports(self.section, items[source], items)[1] and inp in logic_ports.ports(self.section, items[target], items)[0])


class PrefabSection(Section):
    """Образцы префабов, которые использует сцена: {путь: {root, items}}."""
    scene = SceneSection()

    def clone(self, items, ids, make_id):
        """Образцы префабов не копируют: копируют объекты сцены, ссылающиеся на них."""
        return {}, {}

    def repair(self, items):
        """У каждого образца — ровно один корень, и это не папка. Иначе файл испорчен (ValueError)."""
        for prefab in items.values():
            self.scene.repair(prefab["items"])
            roots = [item_key for item_key, item in prefab["items"].items() if item["parent"] is None]
            if roots != [prefab["root"]] or prefab["items"][prefab["root"]]["folder"]:
                raise ValueError("prefab must have one root")


class MaterialSection(Section):
    """Открытые материалы: у каждого свой файл, в сцену они не пишутся."""
    in_scene_file = False

    def clone(self, items, ids, make_id):
        """Не копируются: материал копируют файлом в «Проекте»."""
        return {}, {}

    def repair(self, items):
        """Из файла сцены не читаются: открытые материалы читаются из своих файлов."""
        items.clear()


class ModelSection(MaterialSection):
    """Открытые настройки моделей: у каждой свой файл .pgmodel."""


class TextureSection(MaterialSection):
    """Открытые настройки картинок (как Texture Import Settings): живут в паспорте .meta картинки."""


class ClipSection(MaterialSection):
    """Открытые анимации: у каждой свой файл .pganim."""


class ControllerSection(MaterialSection):
    """Открытые контроллеры анимаций: у каждого свой файл .pgcontroller."""


class PageSection(MaterialSection):
    """Открытые страницы интерфейса: файлы .html."""


class DataSection(MaterialSection):
    """Открытые файлы данных .pgdata."""


class TextSection(MaterialSection):
    """Таблицы переводов игры: файлы CSV."""


class InputSection(Section):
    """Управление: одно на весь проект, в своём файле."""
    in_scene_file = False

    def clone(self, items, ids, make_id):
        """Не копируется."""
        return {}, {}

    def repair(self, items):
        """Из файла сцены не читается: у управления свой файл."""
        items.clear()


# имя раздела документа → его правила. Новый раздел: класс выше + строка здесь
SECTIONS = {
    "mixer": InputSection(),            # микшер звука: один на проект, свой файл
    "texts": TextSection(),
    "data": DataSection(),
    "pages": PageSection(),
    "controllers": ControllerSection(),
    "clips": ClipSection(),
    "models": ModelSection(),
    "textures": TextureSection(),
    "input": InputSection(),
    "materials": MaterialSection(),
    "scene": SceneSection(),
    "prefabs": PrefabSection(),
    **{name: GraphSection(types, name) for name, types in schema.GRAPHS.items()},     # shader, vfx, logic
}
