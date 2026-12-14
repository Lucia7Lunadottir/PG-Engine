"""Плашки состояний и стрелки на холсте «Аниматора»."""
import math

from PyQt6.QtCore import QPointF, QRectF, Qt, QTimer
from PyQt6.QtGui import QColor, QPainterPath, QPainterPathStroker, QPen, QPolygonF
from PyQt6.QtWidgets import QGraphicsItem

from ...core.anim import controller as ctl, controller_groups as groups
from ...kit import qt

# SIDE — на сколько расходятся встречные стрелки
WIDTH = 180
HEIGHT = 42
SIDE = 7
# плашки, которые есть всегда: надпись, цвет
FIXED = {groups.ENTRY: ("Entry", "#4f9e4a"), ctl.ANY: ("Any State", "#45a89a"), groups.EXIT: ("Exit", "#b04a4a"), groups.UP: ("↑", "#6b6b80")}


class StateItem(QGraphicsItem):
    def __init__(self, view, key):
        super().__init__()
        self.view = view
        self.key = key
        self.data = {"name": ""}
        self.first = False
        self.live = None
        self.group = False
        flags = QGraphicsItem.GraphicsItemFlag
        self.setFlags(flags.ItemIsMovable | flags.ItemIsSelectable | flags.ItemSendsGeometryChanges)

    def boundingRect(self):
        return QRectF(-3, -3, WIDTH + 6, HEIGHT + 6)

    def middle(self):
        return self.pos() + QPointF(WIDTH / 2, HEIGHT / 2)

    def show(self, data, first, group):
        self.data = data
        self.first = first
        self.group = group
        self.setToolTip(data["name"])
        self.update()

    def paint(self, p, _option, _widget=None):
        color = QColor(FIXED[self.key][1]) if self.key in FIXED else QColor("#c9822f") if self.first else qt.theme_color("surface1")
        p.setPen(QPen(qt.theme_color("accent") if self.isSelected() else qt.theme_color("crust"), 3 if self.isSelected() else 1.5))
        p.setBrush(color)
        box = QRectF(0, 0, WIDTH, HEIGHT)
        if self.group:                          # шестиугольник
            p.drawPolygon(QPolygonF([QPointF(x, y) for x, y in ((14, 0), (WIDTH - 14, 0), (WIDTH, HEIGHT / 2), (WIDTH - 14, HEIGHT), (14, HEIGHT), (0, HEIGHT / 2))]))
        else:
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

    def mouseDoubleClickEvent(self, e):
        if self.group or self.key == groups.UP:
            QTimer.singleShot(0, lambda: self.view.enter(self.key))      # не сразу: сама плашка сейчас исчезнет
        else:
            super().mouseDoubleClickEvent(e)

    def mouseReleaseEvent(self, e):
        super().mouseReleaseEvent(e)
        self.view.commit_positions()


class ArrowItem(QGraphicsItem):
    """Все стрелки между двумя состояниями в одну сторону:, рисуются одной, с тремя наконечниками."""

    def __init__(self, view, start, end):
        super().__init__()
        self.view = view
        self.start = start
        self.end = end
        self.ids = []
        self.a = QPointF()
        self.b = QPointF()
        self.live = None
        self.setFlag(QGraphicsItem.GraphicsItemFlag.ItemIsSelectable)
        self.setZValue(-1)

    def place(self):
        a = self.view.states[self.start].middle()
        b = self.view.states[self.end].middle()
        way = b - a
        length = math.hypot(way.x(), way.y())
        side = QPointF(-way.y(), way.x()) / length * SIDE if length > 1 else QPointF(0, -HEIGHT)
        self.prepareGeometryChange()
        self.a = a + side
        self.b = b + side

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
