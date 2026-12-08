"""Редактор графов: один и тот же для Shader Graph и VFX Graph, узлы — из data/*.json."""
from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QColor, QCursor, QPainterPath, QPainterPathStroker, QPen
from PyQt6.QtWidgets import (QGraphicsItem, QGraphicsPathItem, QHBoxLayout, QLabel, QPushButton,
                             QVBoxLayout, QWidget)

from ...core import schema
from ...core.document import new_id
from ...kit import call, qt, tr
from ..shared.canvas import SectionView
from .node_search import NodeSearch, fitting, meaning

COLORS = {"any": "#b7bdf8", "float": "#8bd5ca", "vec2": "#a6da95", "vec3": "#eed49f", "vec4": "#f5a97f",
          "texture": "#c6a0f6", "particles": "#ed8796"}
WIDTH, HEAD, ROW, RADIUS = 190, 34, 26, 6


def curve(a, b):
    path = QPainterPath(a)
    bend = max(40.0, abs(b.x() - a.x()) / 2)
    path.cubicTo(a + QPointF(bend, 0), b - QPointF(bend, 0), b)
    return path


class NodeItem(QGraphicsItem):
    def __init__(self, view, item_id, data):
        super().__init__()
        self.view, self.item_id, self.kind = view, item_id, data["type"]
        self.type = schema.GRAPHS[view.section][self.kind]
        self.setToolTip(meaning(self.kind))
        self.height = HEAD + ROW * max(1, len(self.type.inputs) + len(self.type.outputs)) + 10
        flags = QGraphicsItem.GraphicsItemFlag
        self.setFlags(flags.ItemIsMovable | flags.ItemIsSelectable | flags.ItemSendsGeometryChanges)

    def load(self, data):
        self.setPos(data["x"], data["y"])

    def boundingRect(self):
        return QRectF(-RADIUS - 2, -2, WIDTH + 2 * RADIUS + 4, self.height + 4)

    def ports(self):
        """(имя, тип, это_вход, точка) для каждого порта."""
        y = HEAD + ROW / 2 + 4
        for name, kind in self.type.outputs.items():
            yield name, kind, False, QPointF(WIDTH, y)
            y += ROW
        for name, kind in self.type.inputs.items():
            yield name, kind, True, QPointF(0, y)
            y += ROW

    def port_at(self, pos):
        return next((p for p in self.ports() if (p[3] - pos).manhattanLength() < 16), None)

    def port_point(self, name, is_input):
        return next(self.mapToScene(p[3]) for p in self.ports() if p[0] == name and p[2] == is_input)

    def paint(self, p, _option, _widget=None):
        body = QRectF(0, 0, WIDTH, self.height)
        p.setPen(QPen(qt.theme_color("accent" if self.isSelected() else "surface2"), 2))
        p.setBrush(qt.theme_color("surface0"))
        p.drawRoundedRect(body, 10, 10)
        font = p.font()
        font.setBold(True)
        p.setFont(font)
        p.setPen(qt.text_color("accent"))
        p.drawText(QRectF(12, 0, WIDTH - 24, HEAD), Qt.AlignmentFlag.AlignVCenter, self.kind)
        font.setBold(False)
        p.setFont(font)
        for name, kind, is_input, at in self.ports():
            p.setPen(qt.theme_color("text"))
            side = Qt.AlignmentFlag.AlignLeft if is_input else Qt.AlignmentFlag.AlignRight
            p.drawText(QRectF(14, at.y() - ROW / 2, WIDTH - 28, ROW), side | Qt.AlignmentFlag.AlignVCenter, name)
            p.setPen(QPen(qt.theme_color("crust"), 1.5))
            p.setBrush(QColor(COLORS[kind]))
            p.drawEllipse(at, RADIUS, RADIUS)

    def itemChange(self, change, value):
        if change == QGraphicsItem.GraphicsItemChange.ItemPositionHasChanged:
            self.view.refresh_links(self.item_id)
        return super().itemChange(change, value)

    def mousePressEvent(self, e):
        port = self.port_at(e.pos())
        if port and e.button() == Qt.MouseButton.LeftButton:
            self.view.start_wire(self, port)
            e.accept()
        else:
            super().mousePressEvent(e)

    def mouseMoveEvent(self, e):
        if not self.view.wire:              # тянут провод — сам узел стоит на месте
            super().mouseMoveEvent(e)

    def mouseReleaseEvent(self, e):
        super().mouseReleaseEvent(e)
        self.view.commit_positions()


class LinkItem(QGraphicsPathItem):
    kind = "link"

    def __init__(self, view, item_id, data):
        super().__init__()
        self.view, self.item_id, self.ends = view, item_id, data
        self.setFlag(QGraphicsItem.GraphicsItemFlag.ItemIsSelectable)
        self.setZValue(-1)

    def load(self, data):
        self.ends = data
        nodes = self.view.items_by_id
        (a, out), (b, inp) = data["from"], data["to"]
        if a in nodes and b in nodes:
            self.color = QColor(COLORS[nodes[a].type.outputs[out]])
            self.setPath(curve(nodes[a].port_point(out, False), nodes[b].port_point(inp, True)))

    def shape(self):
        stroker = QPainterPathStroker()
        stroker.setWidth(14)
        return stroker.createStroke(self.path())

    def boundingRect(self):
        return super().boundingRect().adjusted(-8, -8, 8, 8)

    def paint(self, p, _option, _widget=None):
        p.setPen(QPen(qt.theme_color("accent") if self.isSelected() else self.color, 4 if self.isSelected() else 2.5))
        p.drawPath(self.path())


class GraphView(SectionView):
    def __init__(self, doc, section):
        super().__init__(doc, section)
        self.wire, self.wire_from, self.file = None, None, ""      # file — какой файл показан; пусто — граф внутри сцены
        self.setSceneRect(-5000, -5000, 10000, 10000)
        self.sync()

    def shows(self, record):
        return record.get("file", "") == self.file

    def _mark(self):
        return {"file": self.file} if self.file else {}

    def make_item(self, item_id, data):
        return (LinkItem if data["type"] == "link" else NodeItem)(self, item_id, data)

    def nodes(self):
        return {i: n for i, n in self.items_by_id.items() if isinstance(n, NodeItem)}

    def refresh_links(self, node_id):
        for item in self.items_by_id.values():
            if isinstance(item, LinkItem) and node_id in (item.ends["from"][0], item.ends["to"][0]):
                item.load(item.ends)

    def commit_positions(self):
        changes = {}
        for item_id, node in self.nodes().items():
            data = self.doc.data[self.section].get(item_id)
            if data and (data["x"], data["y"]) != (node.x(), node.y()):
                changes[item_id] = {**self.doc.copy(self.section, item_id), "x": node.x(), "y": node.y()}
        self.doc.edit("edit.move", self.section, changes)

    # --- узлы ---------------------------------------------------------------
    def add(self, kind, pos):
        item_id = new_id()
        self.doc.edit("edit.create", self.section, {item_id: {
            "type": kind, "x": pos.x(), "y": pos.y(),
            "values": schema.defaults(schema.GRAPHS[self.section][kind].fields), **self._mark()}})
        self.doc.select(self.section, [item_id])
        return item_id

    def node_menu(self, global_pos, scene_pos, port=None):
        """Поиск нод. port — (нода, кружок): провод отпустили в пустоте, подойдут только совместимые."""
        popup = NodeSearch(self, self.section, fitting(self.section, port[1][1], port[1][2]) if port else None)
        popup.chosen.connect(lambda name: self._put(name, scene_pos, port))
        popup.move(global_pos)
        popup.show()
        return popup

    def _put(self, name, pos, port):
        new = self.add(name, pos)
        if not port:
            return
        (node, (own, kind, is_input, _at)), types = port, schema.GRAPHS[self.section][name]
        for other, its in (types.outputs if is_input else types.inputs).items():
            if schema.compatible(its, kind) if is_input else schema.compatible(kind, its):
                self.connect_ports(*((new, other, node.item_id, own) if is_input else (node.item_id, own, new, other)))
                return

    def contextMenuEvent(self, e):
        self.node_menu(e.globalPos(), self.mapToScene(e.pos()))

    def keyPressEvent(self, e):
        if e.key() == Qt.Key.Key_Space:
            at = QCursor.pos()
            self.node_menu(at, self.mapToScene(self.viewport().mapFromGlobal(at)))
        else:
            super().keyPressEvent(e)

    # --- провода --------------------------------------------------------------
    def connect_ports(self, source, output, target, inp):
        """Соединить выход с входом. False — так соединять нельзя."""
        items, types = self.doc.data[self.section], schema.GRAPHS[self.section]
        kinds = (types[items[source]["type"]].outputs[output], types[items[target]["type"]].inputs[inp])
        if not schema.compatible(*kinds) or self._reaches(target, source):
            return False
        links = {i: v for i, v in items.items() if v["type"] == "link"}
        changes = {i: None for i, v in links.items() if v["to"] == [target, inp]}   # во вход — один провод
        changes[new_id()] = {"type": "link", "from": [source, output], "to": [target, inp], **self._mark()}
        self.doc.edit("graph.connect", self.section, changes)
        return True

    def _reaches(self, start, goal):
        """Можно ли по проводам дойти от start до goal (иначе получится круг)."""
        links = [v for v in self.doc.data[self.section].values() if v["type"] == "link"]
        queue, seen = [start], set()
        while queue:
            node = queue.pop()
            if node == goal:
                return True
            if node not in seen:
                seen.add(node)
                queue += [v["to"][0] for v in links if v["from"][0] == node]
        return False

    def start_wire(self, node, port):
        self.wire_from = (node, port)
        self.wire = QGraphicsPathItem()
        self.wire.setPen(QPen(QColor(COLORS[port[1]]), 2.5))
        self.wire.setZValue(10)
        self.scene().addItem(self.wire)

    def mouseMoveEvent(self, e):
        super().mouseMoveEvent(e)
        if self.wire:
            node, (_n, _k, is_input, at) = self.wire_from
            a, b = node.mapToScene(at), self.mapToScene(e.position().toPoint())
            self.wire.setPath(curve(b, a) if is_input else curve(a, b))

    def mouseReleaseEvent(self, e):
        super().mouseReleaseEvent(e)
        if not self.wire or e.button() != Qt.MouseButton.LeftButton:
            return
        self.scene().removeItem(self.wire)
        (node, port), self.wire, self.wire_from = self.wire_from, None, None
        pos = self.mapToScene(e.position().toPoint())
        for other_id, other in self.nodes().items():
            hit = other.port_at(other.mapFromScene(pos))
            if hit and other is not node and hit[2] != port[2]:
                ends = (other_id, hit[0], node.item_id, port[0]) if port[2] else (node.item_id, port[0], other_id, hit[0])
                self.connect_ports(*ends)
                return
        if not any(isinstance(i, NodeItem) for i in self.items(e.position().toPoint())):
            self.node_menu(e.globalPosition().toPoint(), pos, (node, port))


class GraphEditor(QWidget):
    def __init__(self, doc, section):
        super().__init__()
        self.section, self.file = section, ""
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        bar = QHBoxLayout()
        bar.setContentsMargins(12, 10, 12, 10)
        bar.setSpacing(14)
        self.view = GraphView(doc, section)
        add = QPushButton()
        call(add.setText, tr("graph.add"))
        add.clicked.connect(lambda: self.view.node_menu(
            add.mapToGlobal(add.rect().bottomLeft()), self.view.mapToScene(self.view.viewport().rect().center())))
        self.title = QLabel()
        self.title.setObjectName("cardTitle")
        hint = QLabel()
        hint.setObjectName("hint")
        call(hint.setText, tr("graph.hint"))
        bar.addWidget(add)
        bar.addWidget(self.title)
        bar.addWidget(hint, 1)
        column.addLayout(bar)
        column.addWidget(self.view, 1)

    def open_file(self, key):
        """Показать граф из файла; пусто — тот, что внутри сцены."""
        self.file = self.view.file = key
        self.title.setText(key.rpartition("/")[2])
        self.view.sync()
        if nodes := self.view.nodes():
            self.view.centerOn(next(iter(nodes.values())))
