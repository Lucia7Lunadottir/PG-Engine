"""Правки графа (Shader Graph, VFX Graph, «Логика»): новый узел, провод, рамка, места узлов. Всё — через документ, с Ctrl+Z.
Окно графа на C# (engine/src/PG.Editor/Graphs) просит их командами app/remote_graphs.py; боковые панели «Логики» — напрямую."""
from ..core import graph_groups, graph_kinds, schema
from ..core.document import new_id
from ..core.logic import ports as logic_ports

FRAME_SIDE = 30             # запас рамки вокруг узлов: по бокам и снизу
FRAME_HEAD = 50             # сверху — ещё и место заголовка
NODE_WIDTH = 190            # размеры узла на поле — те же, что в GraphLayout.cs
NODE_HEAD = 34
NODE_ROW = 26
NODE_PICTURE = 130          # картинка-превью под кружками, с отступом


class GraphEdits:
    def __init__(self, doc, section, file, pictured=lambda: (), inside=lambda: "", layer=lambda: ""):
        """file — функция: какой файл сейчас открыт (пусто — граф внутри сцены); pictured — функция: узлы с картинкой-превью;
        inside — функция: открытая группа (core/graph_groups.py), пусто — верхний уровень."""
        self.doc = doc
        self.section = section
        self.file = file
        self.pictured = pictured
        self.inside = inside
        self.layer = layer          # функция: открытый слой (core/graph_settings.py), пусто — слоёв нет
        self.last_wire = ""         # id последнего проведённого провода

    @property
    def items(self):
        return self.doc.data[self.section]

    def _mark(self):
        """Метка «из какого файла» для новых узлов и проводов."""
        return {"file": self.file()} if self.file() else {}

    def _place(self):
        """Где лежит новый узел: открытая группа и открытый слой."""
        place = {}
        if self.inside():
            place["group"] = self.inside()
        if self.layer():
            place["layer"] = self.layer()
        return place

    def ports(self, item_id):
        """(входы, выходы) узла: {имя: тип кружка}."""
        return logic_ports.ports(self.section, self.items[item_id], self.items)

    # --- узлы ---------------------------------------------------------------------------------------
    def add(self, kind, x, y):
        """Новый узел kind в точке поля, со значениями по умолчанию; сразу выделен. Возвращает его id."""
        item_id = new_id()
        values = schema.defaults(schema.GRAPHS[self.section][kind].fields)
        record = {"type": kind, "x": x, "y": y, "values": values, **self._mark(), **self._place()}      # в открытую группу и слой
        self.doc.edit("edit.create", self.section, {item_id: record})
        self.doc.select(self.section, [item_id])
        return item_id

    def put(self, kind, x, y, node="", port="", is_input=False):
        """Узел из поиска. Поиск открыли, отпустив провод от кружка port узла node, — сразу подключить первый подходящий кружок."""
        new = self.add(kind, x, y)
        if not node or node not in self.items:
            return new
        inputs, outputs = self.ports(node)
        wanted = (inputs if is_input else outputs).get(port)
        if wanted is None:
            return new
        new_inputs, new_outputs = self.ports(new)
        for other, its in (new_outputs if is_input else new_inputs).items():
            fits = schema.compatible(its, wanted) if is_input else schema.compatible(wanted, its)
            if fits:
                ends = (new, other, node, port) if is_input else (node, port, new, other)
                self.connect(*ends)
                break
        return new

    def move(self, places):
        """Узлы перетащили мышью: {id: [x, y]} — записать новые места (одна отмена на всё)."""
        changes = {}
        for item_id, (x, y) in places.items():
            data = self.items.get(item_id)
            if data and data["type"] != "link" and (data["x"], data["y"]) != (x, y):
                changes[item_id] = {**self.doc.copy(self.section, item_id), "x": x, "y": y}
        self.doc.edit("edit.move", self.section, changes)

    def frame(self, ids):
        """C: рамка вокруг узлов, с запасом, сразу выделена — пиши заголовок в «Свойствах». None — рамок в этом графе нет."""
        chosen = [item_id for item_id in ids if item_id in self.items and self.items[item_id]["type"] != "link"]
        if not chosen or "Comment" not in schema.GRAPHS[self.section]:
            return None
        pictured = set(self.pictured())
        nodes = [self.items[node_key] for node_key in chosen]
        left = min(node["x"] for node in nodes)
        top = min(node["y"] for node in nodes)
        right = max(node["x"] + NODE_WIDTH for node in nodes)
        bottom = max(self.items[node_key]["y"] + self.height(self.items[node_key]) + (NODE_PICTURE if node_key in pictured else 0) for node_key in chosen)
        frame = self.add("Comment", left - FRAME_SIDE, top - FRAME_HEAD)
        self.resize(frame, right - left + 2 * FRAME_SIDE, bottom - top + FRAME_HEAD + FRAME_SIDE)
        return frame

    def group(self, ids):
        """G: собрать узлы в группу (вложенный граф) — узел-группа встаёт на их место, они уходят внутрь.
        Возвращает id группы; None — групп в этом графе нет или собирать нечего."""
        kind = graph_groups.group_type(self.section, self.file())
        chosen = [item_id for item_id in ids if item_id in self.items and self.items[item_id]["type"] != "link"]
        if not kind or not chosen:
            return None
        nodes = [self.items[node_key] for node_key in chosen]
        middle_x = sum(node["x"] for node in nodes) / len(nodes)
        middle_y = sum(node["y"] for node in nodes) / len(nodes)
        group_id = new_id()
        record = {"type": kind, "x": middle_x, "y": middle_y, "values": schema.defaults(schema.GRAPHS[self.section][kind].fields),
                  **self._mark(), **self._place()}
        changes = {group_id: record}
        for node_key in chosen:
            changes[node_key] = {**self.doc.copy(self.section, node_key), "group": group_id}
        self.doc.edit("graph.group", self.section, changes)
        self.doc.select(self.section, [group_id])
        return group_id

    def height(self, record):
        """Высота узла на поле (без превью): заголовок и строка на каждый боковой кружок."""
        inputs, outputs = logic_ports.ports(self.section, record, self.items)
        rows = sum(1 for side in (inputs, outputs) for kind in side.values() if kind != "particles")
        return NODE_HEAD + NODE_ROW * max(1, rows) + 10

    def resize(self, frame, width, height):
        """Рамку потянули за угол."""
        data = self.items[frame]
        values = {**data["values"], "Width": width, "Height": height}
        self.doc.edit("edit.change", self.section, {frame: {**data, "values": values}})

    # --- провода ------------------------------------------------------------------------------------
    def connect(self, source, output, target, inp):
        """Соединить выход с входом. False — так соединять нельзя (не тот тип, круг, нет кружка)."""
        items = self.items
        if source not in items or target not in items:
            return False
        kinds = (self.ports(source)[1].get(output), self.ports(target)[0].get(inp))
        loops = graph_kinds.loops(self.section, self.file())          # [GraphKind(Loops)]: диалог может вернуться к прежней реплике
        if None in kinds or not schema.compatible(*kinds) or (not loops and self._reaches(target, source)):
            return False
        links = {item_key: item for item_key, item in items.items() if item["type"] == "link"}
        source_type = schema.GRAPHS[self.section].get(items[source]["type"])
        many = source_type is not None and output in source_type.many
        wire = {"type": "link", "from": [source, output], "to": [target, inp], **self._mark()}
        fields = graph_kinds.wire_type(self.section, wire, items)
        if fields is not None:
            wire["values"] = schema.fill({}, fields.fields)                           # поля провода (WireFields)
        # одно правило для всех графов (её 19.12: «единое API»): белый провод — из выхода один, во вход сколько угодно
        # (несколько белых проводов к одному Do, docs/LOGIC.md); значение — во вход один, из выхода сколько угодно
        if many and fields is not None:         # у провода свои поля (переход «Аниматора»): между теми же узлами — сколько угодно, у каждого свои условия
            changes = {}
        elif many:                              # [Output(Many = true)]: из выхода — сколько угодно, тот же провод — один раз
            changes = {link_key: None for link_key, link in links.items() if link["from"] == [source, output] and link["to"] == [target, inp]}
        elif kinds[0] == "flow":
            changes = {link_key: None for link_key, link in links.items() if link["from"] == [source, output]}
        else:
            changes = {link_key: None for link_key, link in links.items() if link["to"] == [target, inp]}
        wire_id = new_id()
        changes[wire_id] = self.wired(wire)
        if inp == "Emission" and not items[target]["values"].get("EmissionPower"):
            lit = {**items[target]["values"], "EmissionPower": 1.0}                     # подвели свечение, а сила 0: ничего бы не засветилось
            changes[target] = {**items[target], "values": lit}
        self.doc.edit("graph.connect", self.section, changes)
        self.last_wire = wire_id
        return True

    def wired(self, wire):
        """Новый провод перед записью: вид графа может дополнить его (у перехода «Аниматора» из состояния — Exit Time)."""
        return wire

    def _reaches(self, start, goal):
        """Можно ли по проводам дойти от start до goal (иначе получится круг)."""
        links = [item for item in self.items.values() if item["type"] == "link"]
        queue = [start]
        seen = set()
        while queue:
            node = queue.pop()
            if node == goal:
                return True
            if node not in seen:
                seen.add(node)
                queue += [link["to"][0] for link in links if link["from"][0] == node]
        return False
