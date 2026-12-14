"""Редактор графов: один и тот же для Shader Graph и VFX Graph, узлы — из data/*.json."""
from PyQt6.QtCore import QPointF, Qt, pyqtSignal
from PyQt6.QtGui import QColor, QCursor, QPen
from PyQt6.QtWidgets import QGraphicsPathItem, QHBoxLayout, QLabel, QPushButton, QVBoxLayout, QWidget

from ...core import schema
from ...core.logic import ports as logic_ports
from ...core.document import new_id
from ...kit import call, tr
from ..shared.canvas import SectionView
from .items import COLORS, DOWN, LinkItem, NodeItem, curve
from .node_search import NodeSearch, fitting
from .previews import PreviewButton, Previews


class GraphView(SectionView):
    """Поле графа: узлы и провода — QGraphicsItem на QGraphicsScene (как GraphView в UI Toolkit).
    Общее с другими полями (выделение, перетаскивание, удаление) — в SectionView (panels/shared/canvas.py)."""
    break_wanted = pyqtSignal(list)     # F9 на выделенных узлах: точка остановки (app/logic_debugger.py)

    def __init__(self, doc, section):
        super().__init__(doc, section)
        # file — какой файл показан; пусто — граф внутри сцены
        self.wire = None
        self.wire_from = None
        self.file = ""
        self.setSceneRect(-5000, -5000, 10000, 10000)
        self.sync()

    def shows(self, record):
        """Показывать ли запись: только узлы и провода того файла, что открыт."""
        return record.get("file", "") == self.file

    def _mark(self):
        """Метка «из какого файла» для новых узлов и проводов."""
        return {"file": self.file} if self.file else {}

    def make_item(self, item_id, data):
        """Нарисовать запись: провод, рамку-комментарий, точку перегиба или обычный узел."""
        from .frames import FrameItem, RerouteItem
        if data["type"] == "link":
            return LinkItem(self, item_id, data)
        kind = {"frame": FrameItem, "reroute": RerouteItem}.get(schema.GRAPHS[self.section][data["type"]].look, NodeItem)
        return kind(self, item_id, data)

    def nodes(self):
        """Узлы на поле (без проводов): {id: NodeItem}."""
        return {i: n for i, n in self.items_by_id.items() if isinstance(n, NodeItem)}

    def refresh_links(self, node_id):
        """Узел сдвинули — перерисовать провода, которые к нему идут."""
        for item in self.items_by_id.values():
            if isinstance(item, LinkItem) and node_id in (item.ends["from"][0], item.ends["to"][0]):
                item.load(item.ends)

    def commit_positions(self):
        """Узлы перетащили мышью — записать их новые места в документ (одна отмена на всё)."""
        changes = {}
        for item_id, node in self.nodes().items():
            data = self.doc.data[self.section].get(item_id)
            if data and (data["x"], data["y"]) != (node.x(), node.y()):
                changes[item_id] = {**self.doc.copy(self.section, item_id), "x": node.x(), "y": node.y()}
        self.doc.edit("edit.move", self.section, changes)

    # --- узлы ---------------------------------------------------------------
    def add(self, kind, pos):
        """Новый узел kind в точке pos, со значениями по умолчанию; сразу выделен. Возвращает его id."""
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
        """Узел из поиска: поставить, а если поиск открыли, отпустив провод, — сразу подключить первый подходящий кружок."""
        new = self.add(name, pos)
        if not port:
            return
        (node, (own, kind, is_input, _at)) = port
        inputs, outputs = logic_ports.ports(self.section, self.doc.data[self.section][new], self.doc.data[self.section])
        for other, its in (outputs if is_input else inputs).items():
            if schema.compatible(its, kind) if is_input else schema.compatible(kind, its):
                self.connect_ports(*((new, other, node.item_id, own) if is_input else (node.item_id, own, new, other)))
                return

    def contextMenuEvent(self, e):
        """Правая кнопка по полю — поиск узлов."""
        self.node_menu(e.globalPos(), self.mapToScene(e.pos()))

    def keyPressEvent(self, e):
        """F9 — точка остановки («Логика»), C — рамка вокруг выделенного, пробел — поиск узлов."""
        if e.key() == Qt.Key.Key_F9 and self.section == "logic":
            self.break_wanted.emit([i.item_id for i in self.scene().selectedItems() if isinstance(i, NodeItem)])
            return
        if e.key() == Qt.Key.Key_C and "Comment" in schema.GRAPHS[self.section] and self.scene().selectedItems():
            self.frame_selection()
            return
        if e.key() == Qt.Key.Key_Space:
            at = QCursor.pos()
            self.node_menu(at, self.mapToScene(self.viewport().mapFromGlobal(at)))
        else:
            super().keyPressEvent(e)

    def frame_selection(self):
        """C: рамка вокруг выделенных узлов, с запасом, сразу выделена — пиши заголовок в «Свойствах»."""
        chosen = [i for i in self.scene().selectedItems() if isinstance(i, NodeItem)]
        if not chosen:
            return None
        area = chosen[0].sceneBoundingRect()
        for item in chosen[1:]:
            area = area.united(item.sceneBoundingRect())
        frame = self.add("Comment", area.topLeft() - QPointF(30, 50))
        data = self.doc.data[self.section][frame]
        self.doc.edit("edit.change", self.section, {frame: {**data, "values": {**data["values"], "Width": area.width() + 60, "Height": area.height() + 80}}})
        return frame

    # --- провода --------------------------------------------------------------
    def connect_ports(self, source, output, target, inp):
        """Соединить выход с входом. False — так соединять нельзя."""
        items = self.doc.data[self.section]
        types = schema.GRAPHS[self.section]
        kinds = (logic_ports.ports(self.section, items[source], items)[1].get(output), logic_ports.ports(self.section, items[target], items)[0].get(inp))
        if None in kinds:
            return False
        if not schema.compatible(*kinds) or self._reaches(target, source):
            return False
        links = {i: v for i, v in items.items() if v["type"] == "link"}
        changes = {i: None for i, v in links.items() if v["to"] == [target, inp]}   # во вход — один провод
        changes[new_id()] = {"type": "link", "from": [source, output], "to": [target, inp], **self._mark()}
        if inp == "Emission" and not items[target]["values"].get("EmissionPower"):
            changes[target] = {**items[target], "values": {**items[target]["values"], "EmissionPower": 1.0}}     # подвели свечение, а сила 0: ничего бы не засветилось
        self.doc.edit("graph.connect", self.section, changes)
        return True

    def _reaches(self, start, goal):
        """Можно ли по проводам дойти от start до goal (иначе получится круг)."""
        links = [v for v in self.doc.data[self.section].values() if v["type"] == "link"]
        queue = [start]
        seen = set()
        while queue:
            node = queue.pop()
            if node == goal:
                return True
            if node not in seen:
                seen.add(node)
                queue += [v["to"][0] for v in links if v["from"][0] == node]
        return False

    def start_wire(self, node, port):
        """Потянули из кружка узла: рисовать провод за мышью, пока не отпустят."""
        self.wire_from = (node, port)
        self.wire = QGraphicsPathItem()
        self.wire.setPen(QPen(QColor(COLORS[port[1]]), 2.5))
        self.wire.setZValue(10)
        self.scene().addItem(self.wire)

    def mouseMoveEvent(self, e):
        """Провод тянется за мышью."""
        super().mouseMoveEvent(e)
        if self.wire:
            node, (_n, kind, is_input, at) = self.wire_from
            a = node.mapToScene(at)
            b = self.mapToScene(e.position().toPoint())
            down = kind in DOWN
            self.wire.setPath(curve(b, a, down) if is_input else curve(a, b, down))

    def mouseReleaseEvent(self, e):
        """Отпустили провод: над подходящим кружком — соединить, над пустым местом — поиск узлов, которые к нему подойдут."""
        super().mouseReleaseEvent(e)
        if not self.wire or e.button() != Qt.MouseButton.LeftButton:
            return
        self.scene().removeItem(self.wire)
        node, port = self.wire_from
        self.wire = None
        self.wire_from = None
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
    """Вкладка «Shader Graph» или «VFX Graph»: полоска сверху (кнопка «Добавить», имя файла, подсказка, превью) и поле графа."""
    opened = pyqtSignal(str)            # показали граф из файла (панель переменных «Логики» обновляется)

    def __init__(self, doc, section):
        super().__init__()
        self.section = section
        self.file = ""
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
        self.previews = Previews(self.view) if section == "shader" else None
        if self.previews:
            bar.addWidget(PreviewButton(self.previews))
        column.addLayout(bar)
        column.addWidget(self.view, 1)

    def open_file(self, key):
        """Показать граф из файла; пусто — тот, что внутри сцены."""
        self.file = self.view.file = key
        self.title.setText(key.rpartition("/")[2])
        self.view.sync()
        if self.previews:
            self.previews.soon()
        if nodes := self.view.nodes():
            self.view.centerOn(next(iter(nodes.values())))
        self.opened.emit(key)
