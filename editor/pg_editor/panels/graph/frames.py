"""Порядок в больших графах (её 11.12, «Логика» до production, пункт 3): рамки-комментарии и перегибы проводов.

Рамка (узел Comment) — полупрозрачный прямоугольник с заголовком под узлами: потянула рамку — едут и узлы внутри,
за нижний правый угол — меняется размер. Перегиб (узел Reroute) — точка, через которую идёт провод любого типа:
провод можно увести в сторону, чтобы он не шёл через весь граф. Сборщику «Логики» рамка не видна, перегиб — просто
продолжение провода (сборщик на C#: engine/src/PG.LogicGraph/GraphFlow.cs)."""
from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QColor, QPen

from ...kit import qt
from .items import NodeItem

CORNER = 18
DOT = 8


class FrameItem(NodeItem):
    def __init__(self, view, item_id, data):
        super().__init__(view, item_id, data)
        self.setZValue(-2)
        self.resizing = False
        self.carried = []
        self.size = (400.0, 240.0)
        self._read(data)

    def _read(self, data):
        values = data.get("values", {})
        size = (max(120.0, float(values.get("Width", 400))), max(80.0, float(values.get("Height", 240))))
        if size != self.size:
            self.prepareGeometryChange()
            self.size = size
        self.text = str(values.get("Text", ""))
        self.color = QColor(values.get("Color", "#8aadf4"))

    def load(self, data):
        super().load(data)
        self._read(data)
        self.title = self.text
        self.update()

    def ports(self):
        return iter(())

    def boundingRect(self):
        return QRectF(-2, -2, self.size[0] + 4, self.size[1] + 4)

    def paint(self, p, _option, _widget=None):
        body = QRectF(0, 0, *self.size)
        fill = QColor(self.color)
        fill.setAlpha(40)
        p.setBrush(fill)
        p.setPen(QPen(qt.theme_color("accent") if self.isSelected() else self.color, 2))
        p.drawRoundedRect(body, 8, 8)
        font = p.font()
        font.setBold(True)
        font.setPointSizeF(font.pointSizeF() * 1.2)
        p.setFont(font)
        p.setPen(qt.text_color("text"))
        p.drawText(QRectF(12, 4, self.size[0] - 24, 30), Qt.AlignmentFlag.AlignVCenter, self.text)
        p.setPen(QPen(self.color, 2))
        x, y = self.size
        p.drawLine(QPointF(x - CORNER, y - 4), QPointF(x - 4, y - CORNER))

    def _inside(self):
        """Узлы, которые целиком в рамке, — они едут вместе с ней."""
        area = self.sceneBoundingRect()
        return [n for n in self.view.nodes().values() if n is not self and not isinstance(n, FrameItem) and area.contains(n.sceneBoundingRect())]

    def mousePressEvent(self, e):
        x, y = self.size
        self.resizing = e.pos().x() > x - CORNER and e.pos().y() > y - CORNER
        self.carried = [] if self.resizing else [(n, n.pos() - self.pos()) for n in self._inside()]
        super().mousePressEvent(e)

    def mouseMoveEvent(self, e):
        if self.resizing:
            self.prepareGeometryChange()
            self.size = (max(120.0, e.pos().x()), max(80.0, e.pos().y()))
            self.update()
            return
        super().mouseMoveEvent(e)
        for node, offset in self.carried:
            node.setPos(self.pos() + offset)

    def mouseReleaseEvent(self, e):
        if self.resizing:
            self.resizing = False
            data = self.view.doc.data[self.view.section][self.item_id]
            self.view.doc.edit("edit.change", self.view.section,
                               {self.item_id: {**data, "values": {**data["values"], "Width": self.size[0], "Height": self.size[1]}}})
            return
        self.carried = []
        super().mouseReleaseEvent(e)


class RerouteItem(NodeItem):
    """Точка на проводе: вход и выход в одном месте."""

    def boundingRect(self):
        return QRectF(-DOT - 4, -DOT - 4, 2 * DOT + 8, 2 * DOT + 8)

    def ports(self):
        yield "Out", "any", False, QPointF(DOT * .5, 0)
        yield "In", "any", True, QPointF(-DOT * .5, 0)

    def port_at(self, pos):
        """Тянут от правой половины — выход, к левой — вход."""
        if (pos - QPointF(0, 0)).manhattanLength() > DOT * 2.5:
            return None
        return next(p for p in self.ports() if p[2] == (pos.x() < 0))

    def paint(self, p, _option, _widget=None):
        p.setPen(QPen(qt.theme_color("accent" if self.isSelected() else "text"), 2))
        p.setBrush(qt.theme_color("surface1"))
        p.drawEllipse(QPointF(0, 0), DOT, DOT)
