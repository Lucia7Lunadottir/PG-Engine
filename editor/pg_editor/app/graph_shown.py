"""Что окно графа на C# рисует: узлы с кружками, провода, выделенное. Собирает из раздела документа простые записи —
окну не нужно знать ни описания узлов (schema.GRAPHS), ни правил «Логики», по которым у узла появляются кружки."""
from ..core import graph_groups, graph_settings, schema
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
        self.crossing = {}          # кружки группы для проводов через её границу: (группа, кружок, вход ли) -> (узел внутри, его кружок)

    @property
    def items(self):
        return self.doc.data[self.section]

    def records(self, file, layer=None):
        """Узлы и провода открытого файла по порядку документа: {id: запись}. layer — только узлы этого слоя
        (core/graph_settings.py; провода — по концам). Поля графа и слои — не здесь: settings()."""
        found = {}
        for record_key, record in self.doc.ordered(self.section):
            if record.get("file", "") != file or graph_settings.is_service(record):
                continue
            if layer and record["type"] != "link" and record.get("layer", "") != layer:
                continue
            found[record_key] = record
        return found

    def settings(self, file):
        """Поля графа и слои открытого файла: {id: запись}."""
        return {record_key: record for record_key, record in self.doc.ordered(self.section)
                if record.get("file", "") == file and graph_settings.is_service(record)}

    def state(self, file, pictures, inside="", layer=""):
        """Поле одного уровня: узлы, провода, выделенное. pictures — {id узла: файл картинки-превью};
        inside — открытая группа (core/graph_groups.py), пусто — верхний уровень; layer — открытый слой."""
        records = self.records(file, layer)
        every = {record_key: self.node(record_key, record, pictures.get(record_key, "")) for record_key, record in records.items() if record["type"] != "link"}
        shown = {node_id: node for node_id, node in every.items() if graph_groups.level(records, node_id) == inside}
        self.crossing = {}
        for node_id, node in shown.items():
            if node["look"] == graph_groups.LOOK:
                self.group_ports(node, records, every)
        links = []
        for record_key, record in records.items():
            if record["type"] != "link":
                continue
            link = self.link(record_key, self.crossed(record, records, every, shown, inside), shown)
            if link is not None:
                links.append(link)
        chosen = [entity_id for entity_id in self.doc.selection[self.section] if entity_id in records]
        return {"nodes": list(shown.values()), "links": links, "selection": chosen}

    def group_ports(self, group, records, every):
        """Кружки группы — свободные концы узлов внутри неё: кружок, к которому внутри группы провода нет
        (а снаружи может быть). Имя — «Узел · кружок», у одинаковых узлов — с номером: «Реплика 2 · In»."""
        members = graph_groups.inside_all(records, group["id"])
        group["notes"] = [[str(tr("graph.inside")).format(len(members)), True]]
        wired_inside = set()
        crosses = set()             # к кружку идёт провод снаружи: он виден всегда, даже если есть провод и внутри
        for record in records.values():
            if record["type"] != "link":
                continue
            ends = ((record["from"][0], record["from"][1], False), (record["to"][0], record["to"][1], True))
            inside_ends = [end for end in ends if end[0] in members]
            (wired_inside if len(inside_ends) == 2 else crosses).update(inside_ends)
        seen_titles = {}
        for member_id, member in every.items():
            if member_id not in members or member["look"] == graph_groups.LOOK:
                continue
            seen_titles[member["title"]] = seen_titles.get(member["title"], 0) + 1
            number = seen_titles[member["title"]]
            title = member["title"] if number == 1 else f"{member['title']} {number}"
            for is_input, side in ((True, "inputs"), (False, "outputs")):
                for port, kind, color in member[side]:
                    end = (member_id, port, is_input)
                    if end in wired_inside and end not in crosses:
                        continue
                    name = f"{title} · {port}"
                    self.crossing[(group["id"], name, is_input)] = (member_id, port)
                    group[side].append([name, kind, color])

    def crossed(self, record, records, every, shown, inside):
        """Провод, как он виден на уровне inside: конец внутри закрытой группы — кружок самой группы
        («Узел · кружок»), он добавляется группе. Провод целиком внутри одной группы — None."""
        (source, output), (target, inp) = record["from"], record["to"]
        source_shown = graph_groups.shown_end(records, source, inside)
        target_shown = graph_groups.shown_end(records, target, inside)
        if source_shown is None or target_shown is None or source_shown == target_shown or source not in every or target not in every:
            return None
        if source_shown != source:
            output = self.group_port(source_shown, source, output, False)
        if target_shown != target:
            inp = self.group_port(target_shown, target, inp, True)
        return {**record, "from": [source_shown, output], "to": [target_shown, inp]}

    def group_port(self, group, node, port, is_input):
        """Имя кружка группы, за которым стоит кружок port узла node внутри неё; None — такого кружка у группы нет."""
        return next((name for (owner, name, side), end in self.crossing.items() if owner == group and side == is_input and end == (node, port)), None)

    def resolve(self, node, port, is_input):
        """Кружок группы → настоящий узел и кружок внутри неё (тянули провод от группы); иначе как есть."""
        return self.crossing.get((node, port, is_input), (node, port))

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
        if data is None:
            return None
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
