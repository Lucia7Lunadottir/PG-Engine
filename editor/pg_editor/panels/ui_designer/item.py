"""Один элемент интерфейса на холсте: рисуется, двигается, растягивается за восемь ручек."""
from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QColor, QPainterPath, QPainterPathStroker, QPen, QPixmap
from PyQt6.QtWidgets import QGraphicsItem

from ...kit import qt

SNAP, HANDLE, EDGE = 8, 10, 8
HANDLES = [(x, y) for x in (0, .5, 1) for y in (0, .5, 1) if (x, y) != (.5, .5)]
CURSORS = {(0, 0): "SizeFDiagCursor", (1, 1): "SizeFDiagCursor", (0, 1): "SizeBDiagCursor", (1, 0): "SizeBDiagCursor",
           (.5, 0): "SizeVerCursor", (.5, 1): "SizeVerCursor", (0, .5): "SizeHorCursor", (1, .5): "SizeHorCursor"}


def snapped(value):
    return round(value / SNAP) * SNAP


class UiItem(QGraphicsItem):
    def __init__(self, view, item_id, data):
        super().__init__()
        self.view, self.item_id, self.kind, self.data_ = view, item_id, data["type"], data
        self.rect, self.pulled, self.dragging = QRectF(), None, False
        flags = QGraphicsItem.GraphicsItemFlag
        self.setFlags(flags.ItemIsMovable | flags.ItemIsSelectable | flags.ItemSendsGeometryChanges)
        self.setAcceptHoverEvents(True)

    def load(self, data):
        self.prepareGeometryChange()
        self.data_ = data
        x, y, w, h = self.view.rects[self.item_id]
        self.rect = QRectF(0, 0, w, h)
        self.setPos(x, y)
        self.setZValue(self.view.depth[self.item_id])
        self.setVisible(self.view.is_shown(self.item_id))
        self.update()

    def box(self):
        """Где он сейчас на экране, даже посреди перетаскивания."""
        return self.x(), self.y(), self.rect.width(), self.rect.height()

    def _grip(self):
        """Размер ручки: на экране всегда одинаковый."""
        return HANDLE / max(.05, self.view.transform().m11())

    def handle(self, x, y):
        g = self._grip()
        return QRectF(self.rect.width() * x - g / 2, self.rect.height() * y - g / 2, g, g)

    def handle_at(self, at):
        return next((h for h in HANDLES if self.isSelected() and self.handle(*h).contains(at)), None)

    def boundingRect(self):
        g = self._grip()
        return self.rect.adjusted(-g, -g, g, g)

    def shape(self):
        """Пустышку, пока её не выделили, хватают за край: внутри щёлкают по тому, что под ней."""
        path = QPainterPath()
        if self.kind != "Empty" or self.isSelected():
            path.addRect(self.boundingRect() if self.isSelected() else self.rect)
            return path
        path.addRect(self.rect)
        edge = QPainterPathStroker()
        edge.setWidth(EDGE)
        return edge.createStroke(path)

    # --- вид ----------------------------------------------------------------------
    def paint(self, p, _option, _widget=None):
        d = self.data_
        p.setOpacity(d.get("opacity", 1))
        if self.kind == "Empty":
            self._frame(p, qt.theme_color("subtext"), Qt.PenStyle.DashLine)
        elif "color" in d:
            self._fill(p)
        p.setOpacity(1)
        if "text" in d:
            self._words(p)
        if self.isSelected():
            self._frame(p, qt.theme_color("accent"), Qt.PenStyle.SolidLine)
            p.setBrush(qt.theme_color("accent"))
            for h in HANDLES:
                p.drawRect(self.handle(*h))

    def _frame(self, p, color, style):
        pen = QPen(color, 2 if style == Qt.PenStyle.SolidLine else 1, style)
        pen.setCosmetic(True)
        p.setPen(pen)
        p.setBrush(Qt.BrushStyle.NoBrush)
        p.drawRect(self.rect)

    def _fill(self, p):
        d, r, color = self.data_, self.rect, QColor(self.data_["color"])
        radius = min(d["radius"], r.width() / 2, r.height() / 2)
        path = QPainterPath()
        path.addRoundedRect(r, radius, radius)
        border = d.get("border", 0)
        p.setPen(QPen(QColor(d["border_color"]), border) if border else Qt.PenStyle.NoPen)
        picture = self.view.picture(d.get("source", ""))
        if "value" in d:
            p.fillPath(path, color.darker(280))
            p.setClipRect(QRectF(0, 0, r.width() * d["value"], r.height()))
            p.fillPath(path, color)
        elif isinstance(picture, QPixmap):
            p.setClipPath(path)
            p.drawPixmap(r, picture, QRectF(picture.rect()))
        else:
            p.setBrush(color)
            p.drawPath(path)
        p.setClipping(False)

    def _words(self, p):
        d, font = self.data_, p.font()
        font.setPixelSize(d["font_size"])
        font.setBold(d.get("bold", False))
        p.setFont(font)
        p.setPen(QColor(d["text_color"]))
        side = {"Left": Qt.AlignmentFlag.AlignLeft, "Right": Qt.AlignmentFlag.AlignRight}.get(d.get("text_align"), Qt.AlignmentFlag.AlignHCenter)
        p.drawText(self.rect, side | Qt.AlignmentFlag.AlignVCenter | Qt.TextFlag.TextWordWrap, d["text"])

    # --- мышь ---------------------------------------------------------------------
    def itemChange(self, change, value):
        if change == QGraphicsItem.GraphicsItemChange.ItemPositionChange and self.dragging:
            value = QPointF(snapped(value.x()), snapped(value.y()))
            self.view.follow(self.item_id, value - self.pos())
            return value
        if change == QGraphicsItem.GraphicsItemChange.ItemSelectedChange:
            self.prepareGeometryChange()
        return super().itemChange(change, value)

    def hoverMoveEvent(self, e):
        handle = self.handle_at(e.pos())
        if handle:
            self.setCursor(getattr(Qt.CursorShape, CURSORS[handle]))
        else:
            self.unsetCursor()

    def mousePressEvent(self, e):
        self.pulled = self.handle_at(e.pos())
        if self.pulled:
            return e.accept()
        super().mousePressEvent(e)
        for item in self.scene().selectedItems():
            item.dragging = True

    def mouseMoveEvent(self, e):
        if not self.pulled:
            return super().mouseMoveEvent(e)
        at, (hx, hy) = self.mapToScene(e.pos()), self.pulled
        left, top, right, bottom = self.x(), self.y(), self.x() + self.rect.width(), self.y() + self.rect.height()
        if hx == 0:
            left = min(snapped(at.x()), right - SNAP)
        elif hx == 1:
            right = max(snapped(at.x()), left + SNAP)
        if hy == 0:
            top = min(snapped(at.y()), bottom - SNAP)
        elif hy == 1:
            bottom = max(snapped(at.y()), top + SNAP)
        self.prepareGeometryChange()
        self.setPos(left, top)
        self.rect = QRectF(0, 0, right - left, bottom - top)
        self.update()

    def mouseReleaseEvent(self, e):
        pulled, self.pulled = self.pulled, None
        if pulled:
            return self.view.commit([self], True)
        super().mouseReleaseEvent(e)
        for item in self.view.items_by_id.values():
            item.dragging = False
        self.view.commit(self.scene().selectedItems(), False)
