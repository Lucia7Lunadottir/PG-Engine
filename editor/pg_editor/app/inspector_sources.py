"""Что показывать в «Свойствах» для каждого раздела документа."""
from collections import namedtuple

from ..core import graph_kinds, graph_settings, schema

# title — заголовок; path — где лежат значения внутри записи; removable — имя компонента или None
Group = namedtuple("Group", "title path fields removable")


class Source:
    """Что показывать для одного раздела."""
    entity_header = False           # имя, галочка и кнопка «Добавить компонент»

    def groups(self, items):
        """Общие для всех записей группы полей."""
        raise NotImplementedError


class SceneSource(Source):
    entity_header = True

    def groups(self, items):
        flat = all("RectTransform" in item["components"] for item in items)
        for name in items[-1]["components"]:
            if name == "Transform" and flat:
                continue                    # у элемента интерфейса место другое
            fields = schema.COMPONENTS.get(name)
            if not all(name in item["components"] for item in items):
                continue
            if fields is None:
                yield Group(name, ("components", name), (), name)          # скрипт не найден: карточка скажет, какой файл вернуть
                continue
            yield Group(name, ("components", name), fields, None if name in ("Transform", "RectTransform") else name)
            yield from self._graph_values(name, items)

    @staticmethod
    def _graph_values(name, items):
        """Числа, которые VFX Graph отдал объекту: узлы с именем."""
        graphs = {item["components"][name].get("Graph", "") for item in items} if name == "VisualEffect" else ()
        if len(graphs) == 1 and (fields := schema.EFFECTS.get(*graphs)):
            yield Group("Values", ("components", name, "Values"), fields, None)


class GraphSource(Source):
    def __init__(self, section):
        self.section = section

    def groups(self, items):
        kinds = {item["type"] for item in items}
        if kinds in ({graph_settings.GRAPH}, {graph_settings.LAYER}) and len(items) == 1:       # поля графа или слоя
            item = items[0]
            file = item.get("file", "")
            if item["type"] == graph_settings.GRAPH:
                kind = graph_kinds.of_file(file)
                yield Group(kind.title if kind else "Graph", ("values",), graph_settings.graph_fields(file), None)
            elif (layer := graph_settings.layer_type(file)) is not None:
                yield Group(layer.title or "Layer", ("values",), layer.fields, None)
        elif len(kinds) == 1 and "link" not in kinds and not kinds & {graph_settings.GRAPH, graph_settings.LAYER}:
            kind = kinds.pop()
            node = schema.GRAPHS[self.section][kind]
            yield Group(node.title or kind, ("values",), node.fields, None)
        elif kinds == {"link"}:                 # провода с полями (WireFields): переход «Аниматора», шаг квеста
            wires = [graph_kinds.wire_type(self.section, item) for item in items]
            wire = wires[0]
            if wire is not None and all(other is wire for other in wires):
                yield Group(wire.title or wire.name, ("values",), wire.fields, None)


class NoSource(Source):
    """У вкладки «Управление» всё на ней самой."""

    def groups(self, items):
        return ()


class MaterialSource(Source):
    def groups(self, items):
        yield Group("Material", (), schema.MATERIAL, None)
        shaders = {item.get("Shader", "") for item in items}
        shader = shaders.pop() if len(shaders) == 1 else ""
        for title, path, known in (("Shader", "Values", schema.SHADERS), ("Surface", "Surface", schema.SURFACES)):
            if fields := known.get(shader):
                yield Group(title, (path,), fields, None)


class ModelSource(Source):
    def groups(self, items):
        yield Group("Model", (), schema.MODEL, None)


class TextureSource(Source):
    """Настройки картинки: вид, размер, фильтр, повтор (поля — TextureImport на C#)."""
    def groups(self, items):
        yield Group("Texture", (), schema.IMPORTS.get("asset:Texture", ()), None)


class DataSource(Source):
    def groups(self, items):
        if len({item["type"] for item in items}) == 1:
            yield Group(items[-1]["type"], ("values",), schema.DATA.get(items[-1]["type"], ()), None)


SOURCES = {"mixer": NoSource(), "texts": NoSource(), "pages": NoSource(), "data": DataSource(), "controllers": NoSource(), "models": ModelSource(), "textures": TextureSource(), "input": NoSource(), "materials": MaterialSource(), "scene": SceneSource(), "shader": GraphSource("shader"), "vfx": GraphSource("vfx"), "graph": GraphSource("graph"), "logic": GraphSource("logic")}
