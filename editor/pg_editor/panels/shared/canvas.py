"""Общий холст для UI-дизайнера и графов: масштаб колесом, сдвиг средней кнопкой, точки сетки."""
from PyQt6.QtCore import QPointF, Qt, pyqtSignal
from PyQt6.QtGui import QPainter
from PyQt6.QtWidgets import QGraphicsScene, QGraphicsView

from ...kit import qt


class CanvasView(QGraphicsView):
    GRID = 24

    def __init__(self):
        super().__init__()
        self.setScene(QGraphicsScene(self))
        self.setRenderHint(QPainter.RenderHint.Antialiasing)
        self.setDragMode(QGraphicsView.DragMode.RubberBandDrag)
        self.setTransformationAnchor(QGraphicsView.ViewportAnchor.AnchorUnderMouse)
        self.setViewportUpdateMode(QGraphicsView.ViewportUpdateMode.FullViewportUpdate)
        self.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        self.setVerticalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        self._pan = None

    def drawBackground(self, p, rect):
        p.fillRect(rect, qt.theme_color("crust"))
        if self.transform().m11() < .4:
            return
        p.setPen(qt.theme_color("surface1"))
        g = self.GRID
        x0 = int(rect.left() // g) * g
        y0 = int(rect.top() // g) * g
        p.drawPoints([QPointF(x, y) for x in range(x0, int(rect.right()) + g, g)
                      for y in range(y0, int(rect.bottom()) + g, g)])

    def wheelEvent(self, e):
        k = 1.15 ** (e.angleDelta().y() / 120)
        if .1 < self.transform().m11() * k < 4:
            self.scale(k, k)

    def mousePressEvent(self, e):
        if e.button() == Qt.MouseButton.MiddleButton:
            self._pan = e.position()
            self.viewport().setCursor(Qt.CursorShape.ClosedHandCursor)
        else:
            super().mousePressEvent(e)

    def mouseMoveEvent(self, e):
        if self._pan is None:
            return super().mouseMoveEvent(e)
        d, self._pan = e.position() - self._pan, e.position()
        for bar, v in ((self.horizontalScrollBar(), d.x()), (self.verticalScrollBar(), d.y())):
            bar.setValue(bar.value() - round(v))

    def mouseReleaseEvent(self, e):
        if e.button() == Qt.MouseButton.MiddleButton:
            self._pan = None
            self.viewport().unsetCursor()
        else:
            super().mouseReleaseEvent(e)


class SectionView(CanvasView):
    """Холст, показывающий раздел документа. Элементы имеют item_id."""
    touched = pyqtSignal()              # щёлкнули по элементу, возможно уже выделенному

    def __init__(self, doc, section):
        super().__init__()
        self.doc = doc
        self.section = section
        self.busy = False
        self.items_by_id = {}
        self.scene().selectionChanged.connect(self._picked)
        doc.changed.connect(lambda s, _ids: s == section and self.sync())
        doc.selected.connect(lambda s: s == section and self._show_selection())
        doc.loaded.connect(self.sync)

    def mousePressEvent(self, e):
        super().mousePressEvent(e)
        if self.scene().selectedItems():
            self.touched.emit()

    def make_item(self, item_id, data):
        raise NotImplementedError

    def shows(self, _record):
        return True

    def sync(self):
        """Привести холст к данным, не пересоздавая то, что уже есть."""
        self.busy = True
        data = {i: v for i, v in self.doc.ordered(self.section) if self.shows(v)}
        for item_id in [i for i, item in self.items_by_id.items()
                        if i not in data or item.kind != data[i]["type"]]:
            self.scene().removeItem(self.items_by_id.pop(item_id))
        # сначала узлы, потом провода: провод ищет концы среди узлов
        for item_id, value in sorted(data.items(), key=lambda pair: pair[1]["type"] == "link"):
            if item_id not in self.items_by_id:
                self.items_by_id[item_id] = item = self.make_item(item_id, value)
                self.scene().addItem(item)
            self.items_by_id[item_id].load(value)
        self.busy = False
        self._show_selection()

    def _picked(self):
        if not self.busy:
            self.doc.select(self.section, [i.item_id for i in self.scene().selectedItems()])

    def _show_selection(self):
        if self.busy:
            return
        self.busy = True
        chosen = self.doc.selection[self.section]
        for item_id, item in self.items_by_id.items():
            item.setSelected(item_id in chosen)
        self.busy = False
