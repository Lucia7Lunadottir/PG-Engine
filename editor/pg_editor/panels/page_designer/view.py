"""Экран со страницей: выделить, подвинуть, растянуть."""
from PyQt6.QtCore import QEvent, QPointF, QRectF, Qt
from PyQt6.QtGui import QPen
from PyQt6.QtWidgets import QGraphicsView, QInputDialog

from ...kit import qt, tr
from ..shared.canvas import CanvasView
from .picture import PagePicture

HANDLES = [(x, y) for x in (0, .5, 1) for y in (0, .5, 1) if (x, y) != (.5, .5)]
GRIP = 10
START = 4
LEAST = 4


def pixels(value):
    return f"{round(value)}px"


class PageView(CanvasView):
    def __init__(self, model):
        super().__init__()
        self.model = model
        self.screen_size = (1280, 800)
        self.pulled = None
        self.press = None
        self.moved = False
        self.ghost = None
        self.drop = None
        self.setDragMode(QGraphicsView.DragMode.NoDrag)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.picture = PagePicture()
        self.scene().addItem(self.picture)
        model.shown.connect(self._show)
        model.picked.connect(self.viewport().update)

    def set_screen(self, w, h):
        """Страница делается под экран высотой 800 точек, как в игре: на других она просто крупнее."""
        self.screen_size = (w * 800 / h, 800)
        self.model.refresh()
        self._show()
        self.fit()

    def fit(self):
        w, h = self.screen_size
        self.setSceneRect(-w, -h, 3 * w, 3 * h)
        self.fitInView(QRectF(-40, -40, w + 80, h + 80), Qt.AspectRatioMode.KeepAspectRatio)

    def showEvent(self, e):
        super().showEvent(e)
        self.fit()

    def _show(self):
        self.picture.show_page(self.model.draws, *self.screen_size)
        self.viewport().update()

    # --- рамки ------------------------------------------------------------------------
    def _grip(self):
        return GRIP / max(.05, self.transform().m11())

    def box(self):
        """Рамка выделенного, даже посреди перетаскивания."""
        return self.ghost or (QRectF(*self.model.element["box"]) if self.model.element else None)

    def _handle(self, box, x, y):
        g = self._grip()
        return QRectF(box.x() + box.width() * x - g / 2, box.y() + box.height() * y - g / 2, g, g)

    def drawForeground(self, p, _rect):
        w, h = self.screen_size
        self._frame(p, QRectF(0, 0, w, h), qt.theme_color("surface2"))
        # пустышек не видно, поэтому у каждой — пунктир; и у родителя выделенного
        parent = self.model.element["parent"] if self.model.element else -1
        for i, e in enumerate(self.model.elements):
            if i and not e["hidden"] and (i == parent or self.model.is_bare(i)):
                self._frame(p, QRectF(*e["box"]), qt.theme_color("subtext"), Qt.PenStyle.DotLine)
        if self.drop:
            self._frame(p, self.drop[0], qt.theme_color("accent"), width=4)
        box = self.box()
        if box is None:
            return
        self._frame(p, box, qt.theme_color("accent"), width=2)
        p.setBrush(qt.theme_color("accent"))
        for handle in HANDLES:
            p.drawRect(self._handle(box, *handle))

    @staticmethod
    def _frame(p, box, color, style=Qt.PenStyle.SolidLine, width=1):
        pen = QPen(color, width, style)
        pen.setCosmetic(True)
        p.setPen(pen)
        p.setBrush(Qt.BrushStyle.NoBrush)
        p.drawRect(box)

    # --- мышь ---------------------------------------------------------------------------
    def mousePressEvent(self, e):
        if e.button() != Qt.MouseButton.LeftButton:
            return super().mousePressEvent(e)
        self.setFocus()
        at = self.mapToScene(e.position().toPoint())
        box = self.box()
        self.pulled = next((h for h in HANDLES if box and self._handle(box, *h).contains(at)), None)
        if not self.pulled:
            found = self.model.at(at.x(), at.y())
            # щелчок внутри выделенного не сбрасывает его: сначала дают потянуть
            inside = box is not None and box.contains(at) and e.modifiers() & Qt.KeyboardModifier.AltModifier
            if not inside and found != self.model.selected:
                self.model.select(found)
        self.press = (at, self.box())
        self.moved = False

    def mouseMoveEvent(self, e):
        if self.press is None or self.press[1] is None:
            return super().mouseMoveEvent(e)
        way = self.mapToScene(e.position().toPoint()) - self.press[0]
        if not self.moved and max(abs(way.x()), abs(way.y())) * self.transform().m11() < START:
            return
        self.moved = True
        box = QRectF(self.press[1])
        if self.pulled:
            self._stretch(box, way)
        else:
            box.translate(way)
            if not self.model.element["absolute"]:
                self.drop = self._place(self.press[0] + way)
        self.ghost = box
        self.viewport().update()

    def _stretch(self, box, way):
        x, y = self.pulled
        if x == 0:
            box.setLeft(min(box.left() + way.x(), box.right() - LEAST))
        elif x == 1:
            box.setRight(max(box.right() + way.x(), box.left() + LEAST))
        if y == 0:
            box.setTop(min(box.top() + way.y(), box.bottom() - LEAST))
        elif y == 1:
            box.setBottom(max(box.bottom() + way.y(), box.top() + LEAST))

    def mouseReleaseEvent(self, e):
        if e.button() != Qt.MouseButton.LeftButton:
            return super().mouseReleaseEvent(e)
        box = self.ghost
        drop = self.drop
        pulled = self.pulled
        self.press = self.ghost = self.drop = self.pulled = None
        if self.moved and box is not None and self.model.element:
            self.moved = False
            if pulled:
                self._resized(box, pulled)
            elif self.model.element["absolute"]:
                self.model.set_style(self.placed(box))
            elif drop:
                self.model.move(self.model.selected, drop[1], drop[2])
        self.viewport().update()

    def placed(self, box):
        """Новое место свободного элемента: держится за те же края, что и раньше."""
        element = self.model.element
        x, y, w, h = self.model.parent_box(element)
        said = element["css"]
        values = {}
        far_x = "right" in said and "left" not in said
        far_y = "bottom" in said and "top" not in said
        values["right" if far_x else "left"] = pixels(x + w - box.right() if far_x else box.left() - x)
        values["bottom" if far_y else "top"] = pixels(y + h - box.bottom() if far_y else box.top() - y)
        return values

    def _resized(self, box, pulled):
        values = {}
        if pulled[0] != .5:
            values["width"] = pixels(box.width())
        if pulled[1] != .5:
            values["height"] = pixels(box.height())
        if self.model.element["absolute"] and 0 in pulled:
            values |= self.placed(box)
        self.model.set_style(values)

    def _place(self, at):
        """Куда встанет элемент: (полоска, номер соседа, выше или ниже)."""
        index = self.model.selected
        best = None
        for i in self.model.siblings(index):
            box = QRectF(*self.model.elements[i]["box"])
            distance = (box.center() - at).manhattanLength()
            if best is None or distance < best[0]:
                best = (distance, i, box)
        if best is None:
            return None
        _distance, i, box = best
        parent = self.model.elements[self.model.elements[i]["parent"]]
        row = parent["row"]
        after = at.x() > box.center().x() if row else at.y() > box.center().y()
        if row:
            x = box.right() if after else box.left()
            return QRectF(x - 1, box.top(), 2, box.height()), i, "below" if after else "above"
        y = box.bottom() if after else box.top()
        return QRectF(box.left(), y - 1, box.width(), 2), i, "below" if after else "above"

    def mouseDoubleClickEvent(self, e):
        if e.button() == Qt.MouseButton.LeftButton and self.model.can_write():
            text, ok = QInputDialog.getMultiLineText(self, str(tr("page.text")), "", self.model.element["text"])
            if ok:
                self.model.set_text(text)

    # --- клавиши --------------------------------------------------------------------------
    def event(self, e):
        if e.type() == QEvent.Type.ShortcutOverride and e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_D, Qt.Key.Key_Escape):
            e.accept()              # иначе клавишу заберёт меню редактора
            return True
        return super().event(e)

    def keyPressEvent(self, e):
        step = 10 if e.modifiers() & Qt.KeyboardModifier.ShiftModifier else 1
        ways = {Qt.Key.Key_Left: (-step, 0), Qt.Key.Key_Right: (step, 0), Qt.Key.Key_Up: (0, -step), Qt.Key.Key_Down: (0, step)}
        if e.key() == Qt.Key.Key_Delete:
            self.model.remove()
        elif e.key() == Qt.Key.Key_D and e.modifiers() & Qt.KeyboardModifier.ControlModifier:
            self.model.duplicate()
        elif e.key() == Qt.Key.Key_Escape and self.model.element:
            self.model.select(self.model.element["parent"])
        elif e.key() in ways and self.model.element and self.model.element["absolute"]:
            box = self.box()
            self.model.set_style(self.placed(box.translated(QPointF(*ways[e.key()]))), merge=("nudge", self.model.selected))
        else:
            super().keyPressEvent(e)
