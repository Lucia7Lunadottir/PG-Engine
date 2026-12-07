"""Холст «Аниматора»: состояния-плашки и стрелки между ними."""
import math

from PyQt6.QtCore import QPointF, QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QColor, QPainterPath, QPainterPathStroker, QPen, QPolygonF
from PyQt6.QtWidgets import QGraphicsItem, QMenu

from ..core import controller as ctl
from ..kit import qt, tr
from .canvas import CanvasView

WIDTH, HEIGHT, SIDE = 180, 42, 7        # SIDE — на сколько расходятся встречные стрелки
MIN_SCALE = .6                          # мельче надписи не видно
ANY_AT = QPointF(-260, -120)


class StateItem(QGraphicsItem):
    def __init__(self, view, key):
        super().__init__()
        self.view, self.key, self.data, self.first, self.live = view, key, {"name": ""}, False, None
        flags = QGraphicsItem.GraphicsItemFlag
        self.setFlags(flags.ItemIsMovable | flags.ItemIsSelectable | flags.ItemSendsGeometryChanges)

    def boundingRect(self):
        return QRectF(-3, -3, WIDTH + 6, HEIGHT + 6)

    def middle(self):
        return self.pos() + QPointF(WIDTH / 2, HEIGHT / 2)

    def show(self, data, first):
        self.data, self.first = data, first
        self.setToolTip(data["name"])
        self.update()

    def paint(self, p, _option, _widget=None):
        color = QColor("#45a89a") if self.key == ctl.ANY else QColor("#c9822f") if self.first else qt.theme_color("surface1")
        p.setPen(QPen(qt.theme_color("accent") if self.isSelected() else qt.theme_color("crust"), 3 if self.isSelected() else 1.5))
        p.setBrush(color)
        box = QRectF(0, 0, WIDTH, HEIGHT)
        p.drawRoundedRect(box, 6, 6)
        if self.live is not None:               # играет сейчас
            p.setPen(Qt.PenStyle.NoPen)
            p.setBrush(QColor("#4aa3ff"))
            p.drawRoundedRect(QRectF(4, HEIGHT - 9, (WIDTH - 8) * min(1.0, max(.03, self.live)), 5), 2, 2)
        p.setPen(QColor("white") if color.lightnessF() < .6 else QColor("black"))
        name = p.fontMetrics().elidedText(self.data["name"], Qt.TextElideMode.ElideMiddle, WIDTH - 14)
        p.drawText(box, Qt.AlignmentFlag.AlignCenter, name)

    def itemChange(self, change, value):
        if change == QGraphicsItem.GraphicsItemChange.ItemPositionHasChanged:
            self.view.place_arrows()
        return super().itemChange(change, value)

    def mouseReleaseEvent(self, e):
        super().mouseReleaseEvent(e)
        self.view.commit_positions()


class ArrowItem(QGraphicsItem):
    """Все стрелки между двумя состояниями в одну сторону: как в Unity, рисуются одной, с тремя наконечниками."""

    def __init__(self, view, start, end):
        super().__init__()
        self.view, self.start, self.end, self.ids, self.a, self.b, self.live = view, start, end, [], QPointF(), QPointF(), None
        self.setFlag(QGraphicsItem.GraphicsItemFlag.ItemIsSelectable)
        self.setZValue(-1)

    def place(self):
        a, b = self.view.states[self.start].middle(), self.view.states[self.end].middle()
        way = b - a
        length = math.hypot(way.x(), way.y())
        side = QPointF(-way.y(), way.x()) / length * SIDE if length > 1 else QPointF(0, -HEIGHT)
        self.prepareGeometryChange()
        self.a, self.b = a + side, b + side

    def _line(self):
        path = QPainterPath(self.a)
        path.lineTo(self.b)
        return path

    def boundingRect(self):
        return QRectF(self.a, self.b).normalized().adjusted(-12, -12, 12, 12)

    def shape(self):
        stroker = QPainterPathStroker()
        stroker.setWidth(13)
        return stroker.createStroke(self._line())

    def paint(self, p, _option, _widget=None):
        color = qt.theme_color("accent") if self.isSelected() else QColor("#4aa3ff") if self.live else qt.theme_color("subtext")
        p.setPen(QPen(color, 3 if self.isSelected() or self.live else 2))
        p.drawLine(self.a, self.b)
        way = self.b - self.a
        length = math.hypot(way.x(), way.y()) or 1
        way, side = way / length, QPointF(-way.y(), way.x()) / length
        p.setPen(Qt.PenStyle.NoPen)
        p.setBrush(color)
        for n in range(min(3, len(self.ids))):
            tip = (self.a + self.b) / 2 + way * (8 + (n - (min(3, len(self.ids)) - 1) / 2) * 13)
            p.drawPolygon(QPolygonF([tip, tip - way * 14 + side * 7, tip - way * 14 - side * 7]))


class AnimatorGraph(CanvasView):
    picked = pyqtSignal(str, list)          # "state", "transition" или "" и их id
    edited = pyqtSignal(object)             # новый слой

    def __init__(self):
        super().__init__()
        self.layer, self.states, self.arrows, self.busy, self.wire = None, {}, {}, False, None
        self.setSceneRect(-8000, -8000, 16000, 16000)
        self.setMouseTracking(True)
        self.scene().selectionChanged.connect(self._selected)

    # --- данные -> холст --------------------------------------------------------------
    def show_layer(self, layer):
        self.busy, self.layer = True, layer
        wanted = {ctl.ANY: {"name": "Any State"}, **layer["states"]} if layer else {}
        for key in [k for k in self.states if k not in wanted]:
            self.scene().removeItem(self.states.pop(key))
        for key, data in wanted.items():
            if key not in self.states:
                self.states[key] = StateItem(self, key)
                self.scene().addItem(self.states[key])
                if key == ctl.ANY:
                    self.states[key].setPos(ANY_AT)
            self.states[key].show(data, bool(layer) and key == layer["default"])
            if key != ctl.ANY:
                self.states[key].setPos(data["x"], data["y"])
        self._arrows(layer["transitions"] if layer else ())
        self.busy = False
        self.place_arrows()

    def _arrows(self, transitions):
        groups = {}
        for t in transitions:
            groups.setdefault((t["from"], t["to"]), []).append(t["id"])
        for ends in [e for e in self.arrows if e not in groups]:
            self.scene().removeItem(self.arrows.pop(ends))
        for ends, ids in groups.items():
            if ends not in self.arrows:
                self.arrows[ends] = ArrowItem(self, *ends)
                self.scene().addItem(self.arrows[ends])
            self.arrows[ends].ids = ids

    def place_arrows(self):
        if not self.busy:
            for arrow in self.arrows.values():
                arrow.place()
            self.viewport().update()

    def fit(self):
        """Показать всё."""
        box = QRectF()
        for item in self.states.values():
            box = box.united(item.sceneBoundingRect())
        if not box.isEmpty():
            self.fitInView(box.adjusted(-60, -60, 60, 60), Qt.AspectRatioMode.KeepAspectRatio)
            scale = self.transform().m11()
            if not MIN_SCALE <= scale <= 1:     # мельче не прочитать: лучше показать начало крупно
                self.resetTransform()
                self.scale(*[min(1, max(MIN_SCALE, scale))] * 2)
                first = self.states.get(self.layer["default"]) if self.layer else None
                self.centerOn(first.middle() if first and scale < MIN_SCALE else box.center())

    def show_live(self, order, state, next_state, progress):
        """Что сейчас играет. order — id состояний по порядку, как их нумерует движок."""
        def key(n):
            return order[n] if 0 <= n < len(order) else None
        for name, item in self.states.items():
            item.live = progress if name == key(state) and next_state < 0 else (1 - progress if name == key(state) else progress if name == key(next_state) else None)
            item.update()
        for ends, arrow in self.arrows.items():
            arrow.live = next_state >= 0 and ends[1] == key(next_state) and ends[0] in (key(state), ctl.ANY)
        self.viewport().update()

    # --- действия человека -------------------------------------------------------------------
    def _selected(self):
        items = self.scene().selectedItems()
        kind = "state" if items and isinstance(items[-1], StateItem) else "transition" if items else ""
        self.picked.emit(kind, [items[-1].key] if kind == "state" else list(items[-1].ids) if items else [])

    def commit_positions(self):
        layer = self.layer
        for key, item in self.states.items():
            if key in layer["states"] and (layer["states"][key]["x"], layer["states"][key]["y"]) != (item.x(), item.y()):
                layer = ctl.set_state(layer, key, x=item.x(), y=item.y())
        if layer is not self.layer:
            self.edited.emit(layer)

    def add_state(self, at, clip=""):
        name = clip.rsplit("/", 1)[-1].rsplit("#", 1)[-1].rsplit(".", 1)[0] if clip else str(tr("animator.state"))
        self.edited.emit(ctl.add_state(self.layer, ctl.state(name, at.x(), at.y(), clip))[0])

    def remove_selected(self):
        layer = self.layer
        for item in self.scene().selectedItems():
            if isinstance(item, ArrowItem):
                for i in item.ids:
                    layer = ctl.remove_transition(layer, i)
            elif item.key != ctl.ANY:
                layer = ctl.remove_state(layer, item.key)
        self.edited.emit(layer)

    def keyPressEvent(self, e):
        if e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_Backspace) and self.layer:
            self.remove_selected()
        elif e.key() == Qt.Key.Key_F:
            self.fit()
        else:
            super().keyPressEvent(e)

    def event(self, e):
        if e.type() == e.Type.ShortcutOverride and e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_F):
            e.accept()
            return True
        return super().event(e)

    def state_at(self, pos):
        return next((i for i in self.items(pos) if isinstance(i, StateItem)), None)

    def contextMenuEvent(self, e):
        if not self.layer:
            return
        menu, item, at = QMenu(self), self.state_at(e.pos()), self.mapToScene(e.pos())
        if item is None:
            menu.addAction(str(tr("animator.new_state")), lambda: self.add_state(at))
        else:
            menu.addAction(str(tr("animator.new_transition")), lambda: self.start_wire(item))
            if item.key != ctl.ANY:
                menu.addAction(str(tr("animator.make_default")), lambda: self.edited.emit({**self.layer, "default": item.key}))
        if self.scene().selectedItems():
            menu.addAction(str(tr("edit.delete")), self.remove_selected)
        menu.exec(e.globalPos())

    def start_wire(self, item):
        """Тянем стрелку: следующий щелчок по состоянию её закончит."""
        self.wire = item.key
        self.viewport().setCursor(Qt.CursorShape.CrossCursor)

    def mousePressEvent(self, e):
        if self.wire is not None:
            start, self.wire = self.wire, None
            self.viewport().unsetCursor()
            end = self.state_at(e.position().toPoint())
            if end is not None and end.key not in (ctl.ANY, start):
                self.edited.emit(ctl.connect(self.layer, start, end.key)[0])
            return
        super().mousePressEvent(e)
