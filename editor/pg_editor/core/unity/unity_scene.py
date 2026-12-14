"""Сцена Unity (.unity) -> наша сцена. Вложенные префабы раскрыты (unity_graph), компоненты переводят классы из unity_parts.

Что не перевелось, собирается в lost: «имя компонента: сколько раз». Ничего не теряется молча.
"""
from collections import Counter
from pathlib import Path

from PyQt6.QtGui import QQuaternion

from .. import schema, transforms as tf
from . import unity_lods
from ..document import new_id
from .unity_files import Bringer
from .unity_graph import OBJECT, PLACE, RECT, Loader, ref
from .unity_materials import Materials
from .unity_parts import PARTS, QUIET_KINDS, QUIET_SCRIPTS
from .unity_ui import UI_PARTS, border_of, draw_built_in, font_of, rect
from .unity_prefab import Look, turn
from .unity_yaml import number, vector

SCRIPT = "114"


class Context:
    """Что видит перевод одного компонента: файлы, потерянное и соседей по объекту."""

    def __init__(self, converter):
        self.converter = converter
        self.lost = Counter()
        self.neighbors = {}
        self.nodes = []
        self.fonts = {}
        self.borders = {}
        self.materials = Materials(converter.files, converter.bringer, converter.project)
        self.look = Look(converter.files, converter.project, set())
        self.lost_names = self.look.lost
        self.lod_groups = []            # (компоненты объекта с LODGroup, пороги): модели находит Converter._lods

    def bring(self, guid):
        return self.converter.bringer.bring(guid) if guid else ""

    def lose(self, what):
        self.lost[what] += 1

    def sibling(self, kind):
        return self.neighbors.get(kind)

    def has_script(self, name):
        """Есть ли на объекте скрипт с этим именем."""
        return self.script(name) is not None

    def script(self, name):
        """Запись соседнего скрипта с этим именем или None."""
        return next((n.data for n in self.nodes if n.kind == SCRIPT and self.converter.script_name(n) == name), None)

    def id_of(self, unity):
        """Наш номер объекта по номеру Unity (объекта или его места); None — такого нет."""
        return self.converter.ids.get(unity)

    def drawn(self, name):
        """Своя картинка вместо встроенной в Unity: рисуется один раз в Packages/unity-built-in."""
        where = f"Packages/unity-built-in/{name}.png"
        target = self.converter.project / where
        if not target.exists():
            draw_built_in(name, target)
        return where

    def font(self, guid):
        if guid not in self.fonts:
            self.fonts[guid] = font_of(self.converter.files, self.bring, guid)
        return self.fonts[guid]

    def border(self, guid):
        if guid not in self.borders:
            self.borders[guid] = border_of(self.converter.files, guid)
        return self.borders[guid]


class Converter:
    def __init__(self, scene_path, files, project, convert=None):
        self.path = scene_path
        self.files = files
        self.project = Path(project)
        self.bringer = Bringer(files, project, convert)
        self.ctx = Context(self)
        self.nodes = Loader(files.find).load(scene_path, "scene")
        self.scripts = {}
        self.ids = {}

    def run(self):
        """({id: запись нашей сцены}, Counter потерянного)."""
        places = {i: n for i, n in self.nodes.items() if n.kind in (PLACE, RECT)}
        objects = {i: n for i, n in self.nodes.items() if n.kind == OBJECT}
        parts = {}
        for i, node in self.nodes.items():
            if "m_GameObject" in node.data and node.kind not in (PLACE, RECT):
                parts.setdefault(ref(node.data["m_GameObject"]), []).append(node)
        items = {}
        ids = self.ids
        order = self._ordered(places)
        for place in order:                     # номера раздаются заранее: ссылки бывают и на тех, кто ниже
            own = ref(places[place].data.get("m_GameObject"))
            if own in objects:
                ids[place] = ids[own] = new_id()
        for order, place in enumerate(order):
            own = ref(places[place].data.get("m_GameObject"))
            if own not in objects:
                continue
            parent = ids.get(ref(places[place].data.get("m_Father")))
            items[ids[place]] = self._item(objects[own], places[place], parts.get(own, []), parent, order)
        for item in items.values():
            if item["parent"] not in items:
                item["parent"] = None
        self._lods(items)
        if any("LocalizeText" in item["components"] for item in items.values()):
            self.bringer.bring_tables()
        return items, self.ctx.lost + Counter(self.ctx.lost_names)

    def _lods(self, items):
        """Пороги LODGroup — моделям этого объекта и его детей (у префаба WWT модель часто у ребёнка)."""
        for components, edges in self.ctx.lod_groups:
            root = next((i for i, item in items.items() if item["components"] is components), None)
            family = {root}
            grew = True
            while grew:
                more = {i for i, item in items.items() if item["parent"] in family} - family
                family, grew = family | more, bool(more)
            for i in family - {None}:
                if model := items[i]["components"].get("MeshRenderer", {}).get("Model"):
                    unity_lods.apply(self.project / model, edges)

    def _ordered(self, places):
        """Родители раньше детей, дети — в порядке Unity."""
        children = {}
        for i, node in places.items():
            children.setdefault(ref(node.data.get("m_Father")), []).append(i)
        for father, kids in children.items():
            listed = [ref(c) for c in (places[father].data.get("m_Children") or [])] if father in places else []
            kids.sort(key=lambda k: listed.index(k) if k in listed else len(listed))
        result = []
        stack = list(reversed([i for i in children.get(0, [])]))
        while stack:
            i = stack.pop()
            result.append(i)
            stack.extend(reversed(children.get(i, [])))
        return result

    def _item(self, obj, place, nodes, parent, order):
        data = place.data
        x, y, z = vector(data.get("m_LocalPosition"))
        q = vector(data.get("m_LocalRotation"), "xyzw")
        rotation = turn(*q) if any(q) else QQuaternion()
        components = {"Transform": {"Position": [x, y, -z], "Rotation": tf.euler(rotation), "Scale": vector(data.get("m_LocalScale"), default=1.0)}}
        if place.kind == RECT:
            components["RectTransform"] = rect(data)
        self.ctx.neighbors = {n.kind: n.data for n in nodes}
        self.ctx.nodes = nodes
        for node in nodes:
            self._component(node, components)
        for name, values in components.items():
            components[name] = schema.fill(values, schema.COMPONENTS[name]) if name in schema.COMPONENTS else values
        return {"name": str(obj.data.get("m_Name") or "Object"), "parent": parent, "active": number(obj.data.get("m_IsActive"), 1) > .5,
                "folder": False, "order": order, "components": components}

    def _component(self, node, components):
        if node.kind in QUIET_KINDS:
            return
        name = self.script_name(node) if node.kind == SCRIPT else ""
        if name in QUIET_SCRIPTS:
            return
        part = next((p for p in (*PARTS, *UI_PARTS) if node.kind in p.kinds or name and name in p.scripts), None)
        if part is None:
            self.ctx.lose(name or f"Unity {node.kind}")
            return
        part.put(self.ctx, components, node.data)

    def script_name(self, node):
        guid = (node.data.get("m_Script") or {}).get("guid", "") if isinstance(node.data.get("m_Script"), dict) else ""
        if guid not in self.scripts:
            path = self.files.find(guid) if guid else None
            self.scripts[guid] = path.stem if path is not None else ""
        return self.scripts[guid]


def convert(scene_path, files, project, convert_model=None):
    """({id: запись}, Counter потерянного)."""
    return Converter(scene_path, files, project, convert_model).run()
