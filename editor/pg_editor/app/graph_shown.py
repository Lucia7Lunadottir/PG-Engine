"""Что окно графа на C# рисует: узлы с кружками, провода, выделенное. Собирает из раздела документа простые записи —
окну не нужно знать ни описания узлов (schema.GRAPHS), ни правил «Логики», по которым у узла появляются кружки."""
from ..core import schema
from ..core.logic import interfaces as logic_interfaces
from ..core.logic import ports as logic_ports
from ..kit import tr
from .graph_search import meaning

COLORS = {"any": "#b7bdf8", "wire": "#b7bdf8", "float": "#8bd5ca", "vec2": "#a6da95", "vec3": "#eed49f", "vec4": "#f5a97f",
          "texture": "#c6a0f6", "particles": "#ed8796",
          # «Логика»: белый провод — порядок действий; остальные — значения
          "flow": "#f4f4f4", "bool": "#ed8796", "vector3": "#eed49f", "color": "#f5bde6", "string": "#f0c6c6", "object": "#7dc4e4", "array": "#8aadf4"}
ASSET = "#a6da95"           # ассеты (Timeline, Scene, AudioClip…): кружки одного цвета
FRAME_COLOR = "#8aadf4"


def color_of(kind):
    """Цвет кружка и провода по типу значения."""
    return COLORS.get(kind, ASSET if kind.startswith("asset:") else COLORS["any"])


class GraphShown:
    def __init__(self, doc, section):
        self.doc = doc
        self.section = section

    @property
    def items(self):
        return self.doc.data[self.section]

    def records(self, file):
        """Записи открытого файла по порядку документа: {id: запись}."""
        return {record_key: record for record_key, record in self.doc.ordered(self.section) if record.get("file", "") == file}

    def state(self, file, pictures):
        """Всё поле: узлы, провода, выделенное. pictures — {id узла: файл картинки-превью}."""
        records = self.records(file)
        nodes = [self.node(record_key, record, pictures.get(record_key, "")) for record_key, record in records.items() if record["type"] != "link"]
        known = {node["id"]: node for node in nodes}
        links = [link for record_key, record in records.items() if record["type"] == "link" and (link := self.link(record_key, record, known)) is not None]
        chosen = [entity_id for entity_id in self.doc.selection[self.section] if entity_id in records]
        return {"nodes": nodes, "links": links, "selection": chosen}

    def node(self, item_id, data, picture):
        """Один узел: место, заголовок, кружки с цветами, подсказка; у рамки — размер, текст и цвет."""
        kind = schema.GRAPHS[self.section][data["type"]]
        inputs, outputs = logic_ports.ports(self.section, data, self.items)
        values = data.get("values", {})
        shown = {"id": item_id, "type": data["type"], "look": kind.look, "x": data["x"], "y": data["y"], "title": self.title(data, kind),
                 "inputs": [[name, port, color_of(port)] for name, port in inputs.items()],
                 "outputs": [[name, port, color_of(port)] for name, port in outputs.items()],
                 "notes": self.notes(data), "tip": meaning(data["type"]), "picture": picture}
        if kind.look == "frame":
            shown["width"] = max(120.0, float(values.get("Width", 400)))
            shown["height"] = max(80.0, float(values.get("Height", 240)))
            shown["title"] = str(values.get("Text", ""))
            shown["color"] = str(values.get("Color", FRAME_COLOR))
        return shown

    @staticmethod
    def title(data, kind=None):
        """У узла с именем (переменная «Логики», поле Shader Graph, интерфейс у Implements) — его имя: так их отличить (её 10.12).
        У узла своего вида графа — его заголовок из [Node("…")]."""
        values = data.get("values", {})
        own = kind.title if kind is not None and kind.title else data["type"]
        if kind is not None and kind.label:
            name = labelled(kind, values)
        else:
            name = values.get("Name", "") or (values.get("Interface", "") if data["type"] == "Implements" else "")
        return f"{name}  ·  {own}" if isinstance(name, str) and name else own

    def notes(self, data):
        """Строки внутри узла без кружков: методы, которые обещает Implements, — [текст, нарисован ли]."""
        if data["type"] != "Implements":
            return []
        promised = logic_interfaces.promised(self.items, data)
        return [[str(tr("logic.promise_drawn" if drawn else "logic.promise_missing")).format(method), bool(drawn)] for method, drawn in promised]

    @staticmethod
    def link(item_id, data, nodes):
        """Провод. Кружка на конце больше нет (у метода убрали параметр) — провод не рисуется, но и не удаляется: None."""
        (a, out), (b, inp) = data["from"], data["to"]
        if a not in nodes or b not in nodes:
            return None
        kinds = {name: (port, color) for name, port, color in nodes[a]["outputs"]}
        if out not in kinds or inp not in {name for name, _port, _color in nodes[b]["inputs"]}:
            return None
        port, color = kinds[out]
        return {"id": item_id, "from": [a, out], "to": [b, inp], "color": color, "down": port == "particles"}


def labelled(kind, values):
    """Значения полей [Node(Label = …)] для заголовка: да/нет — имя поля, если включено; пустое — пропустить."""
    defaults = {field.name: field.default for field in kind.fields}
    parts = []
    for name in kind.label:
        value = values.get(name, defaults.get(name, ""))
        if isinstance(value, bool):
            parts.append(name if value else "")
        else:
            parts.append(str(value))
    return " ".join(part for part in parts if part)
