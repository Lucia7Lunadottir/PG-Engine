"""Холст: элементы выделяются, двигаются и растягиваются мышью. Рисует и раскладывает движок, поэтому видно то же, что в игре."""
from pathlib import Path

from PyQt6.QtCore import QEvent, QPointF, QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QPen
from PyQt6.QtWidgets import QGraphicsView

from ...kit import qt
from ..page_designer.picture import PagePicture
from ..shared.canvas import CanvasView
from .snapping import snap

HANDLES = [(x, y) for x in (0, .5, 1) for y in (0, .5, 1) if (x, y) != (.5, .5)]
GRIP = 10
START = 4
REACH = 7
LEAST = 2
PICTURES = (".png", ".jpg", ".jpeg", ".bmp", ".tga")


class InterfaceView(CanvasView):
    picture_dropped = pyqtSignal(str, float, float)

    def __init__(self, model):
        super().__init__()
        self.model = model
        self.press = None
        self.pulled = None
        self.start = {}
        self.moved = False
        self.band = None
        self.guides = []
        self.drags = 0
        self.setDragMode(QGraphicsView.DragMode.NoDrag)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.setAcceptDrops(True)
        self.picture = PagePicture()
        self.scene().addItem(self.picture)
        model.shown.connect(self._show)

    def fit(self):
        w, h = self.model.size
        self.setSceneRect(-w, -h, 3 * w, 3 * h)
        self.fitInView(QRectF(-60, -60, w + 120, h + 120), Qt.AspectRatioMode.KeepAspectRatio)

    def showEvent(self, e):
        super().showEvent(e)
        self.fit()

    def _show(self):
        if QRectF(0, 0, *self.model.size) != self.picture.area:
            self.picture.show_page(self.model.draws, *self.model.size)
            self.fit()
        self.picture.show_page(self.model.draws, *self.model.size)
        self.viewport().update()

    def _zoom(self):
        return max(.05, self.transform().m11())

    # --- рамки ----------------------------------------------------------------------------
    def _handle(self, box, x, y):
        g = GRIP / self._zoom()
        return QRectF(box[0] + box[2] * x - g / 2, box[1] + box[3] * y - g / 2, g, g)

    def drawForeground(self, p, _rect):
        if self.model.canvas is None:
            return
        self._frame(p, QRectF(0, 0, *self.model.size), qt.theme_color("subtext"))
        chosen = self.model.chosen
        for i, box in self.model.boxes.items():
            if i in self.model.visible and i != self.model.canvas and i in self.model.scene and not {"Image", "Text"} & self.model.scene[i]["components"].keys():
                self._frame(p, QRectF(*box), qt.theme_color("subtext"), Qt.PenStyle.DotLine)        # пустышка
        for i in chosen:
            self._frame(p, QRectF(*self.model.boxes[i]), qt.theme_color("accent"), width=2)
        if len(chosen) == 1 and chosen[0] not in self.model.placed:
            p.setBrush(qt.theme_color("accent"))
            for handle in HANDLES:
                p.drawRect(self._handle(self.model.boxes[chosen[0]], *handle))
        self._draw_help(p)

    def _draw_help(self, p):
        w, h = self.model.size
        pen = QPen(qt.theme_color("red"), 1)
        pen.setCosmetic(True)
        p.setPen(pen)
        for axis, at in self.guides:
            p.drawLine(*((QPointF(at, -h), QPointF(at, 2 * h)) if axis == 0 else (QPointF(-w, at), QPointF(2 * w, at))))
        if self.band:
            self._frame(p, self.band, qt.theme_color("accent"), Qt.PenStyle.DashLine)

    @staticmethod
    def _frame(p, box, color, style=Qt.PenStyle.SolidLine, width=1):
        pen = QPen(color, width, style)
        pen.setCosmetic(True)
        p.setPen(pen)
        p.setBrush(Qt.BrushStyle.NoBrush)
        p.drawRect(box)

    # --- мышь -----------------------------------------------------------------------------
    def mousePressEvent(self, e):
        if e.button() != Qt.MouseButton.LeftButton or self.model.canvas is None:
            return super().mousePressEvent(e)
        self.setFocus()
        at = self.mapToScene(e.position().toPoint())
        chosen = self.model.chosen
        one = self.model.boxes[chosen[0]] if len(chosen) == 1 and chosen[0] not in self.model.placed else None
        self.pulled = next((h for h in HANDLES if one and self._handle(one, *h).contains(at)), None)
        self.moved, self.band, self.drags = False, None, self.drags + 1
        under = self.model.at(at.x(), at.y())
        more = e.modifiers() & (Qt.KeyboardModifier.ControlModifier | Qt.KeyboardModifier.ShiftModifier)
        if not self.pulled and not (set(under) & set(chosen)):      # внутри выделенного сначала дают потянуть
            self._pick(under[:1], more)
        self.press = (at, under, bool(more), set(under) & set(chosen))
        self.start = {i: tuple(self.model.boxes[i]) for i in (self.model.chosen if self.pulled else self.model.movable())}
        if not self.pulled and not under:
            self.band = QRectF(at, at)

    def _pick(self, ids, more):
        old = list(self.model.doc.selection["scene"]) if more else []
        self.model.doc.select("scene", [i for i in old if i not in ids] + [i for i in ids if i not in old])

    def mouseMoveEvent(self, e):
        if self.press is None:
            return super().mouseMoveEvent(e)
        way = self.mapToScene(e.position().toPoint()) - self.press[0]
        if not self.moved and max(abs(way.x()), abs(way.y())) * self._zoom() < START:
            return
        self.moved = True
        if self.band is not None:
            self.band = QRectF(self.press[0], self.press[0] + way).normalized()
        elif self.pulled:
            self._stretch(way, e.modifiers())
        elif self.start:
            self._move(way, e.modifiers())
        self.viewport().update()

    def _others(self):
        """К кому прилипать: родитель и соседи."""
        first = next(iter(self.start))
        parent = self.model.scene[first]["parent"]
        return [self.model.parent_box(first), *(b for i, b in self.model.boxes.items() if i in self.model.visible and i in self.model.scene and self.model.scene[i]["parent"] == parent and i not in self.start)]

    def _move(self, way, modifiers):
        x = way.x()
        y = way.y()
        box = next(iter(self.start.values()))
        self.guides = []
        if not modifiers & Qt.KeyboardModifier.ControlModifier:
            sx, sy, self.guides = snap((box[0] + x, box[1] + y, box[2], box[3]), self._others(), REACH / self._zoom())
            x, y = x + sx, y + sy
        self.model.put({i: (round(b[0] + x, 2), round(b[1] + y, 2), b[2], b[3]) for i, b in self.start.items()}, merge=("canvas", self.drags))

    def _stretch(self, way, modifiers):
        i, (x, y, w, h) = next(iter(self.start.items()))
        hx, hy = self.pulled
        left = x
        top = y
        right = x + w
        bottom = y + h
        if hx == 0:
            left = min(left + way.x(), right - LEAST)
        elif hx == 1:
            right = max(right + way.x(), left + LEAST)
        if hy == 0:
            top = min(top + way.y(), bottom - LEAST)
        elif hy == 1:
            bottom = max(bottom + way.y(), top + LEAST)
        self.guides = []
        if not modifiers & Qt.KeyboardModifier.ControlModifier:
            edge = (left if hx == 0 else right, top if hy == 0 else bottom, 0, 0)
            sx, sy, guides = snap(edge, self._others(), REACH / self._zoom())
            if hx != .5:
                left, right = (left + sx, right) if hx == 0 else (left, right + sx)
            if hy != .5:
                top, bottom = (top + sy, bottom) if hy == 0 else (top, bottom + sy)
            self.guides = [g for g in guides if (hx, hy)[g[0]] != .5]
        if modifiers & Qt.KeyboardModifier.ShiftModifier and hx != .5 and hy != .5 and h:       # пропорции
            bottom, top = (top + (right - left) * h / w, top) if hy == 1 else (bottom, bottom - (right - left) * h / w)
        self.model.put({i: (round(left, 2), round(top, 2), round(max(LEAST, right - left), 2), round(max(LEAST, bottom - top), 2))}, merge=("canvas", self.drags))

    def mouseReleaseEvent(self, e):
        if e.button() != Qt.MouseButton.LeftButton or self.press is None:
            return super().mouseReleaseEvent(e)
        at, under, more, inside = self.press
        band, self.press, self.band, self.guides = self.band, None, None, []
        here = self.mapToScene(e.position().toPoint())
        if band is not None:
            self._pick(self.model.within((band.x(), band.y(), band.width(), band.height())) if self.moved else [], more)
        elif not self.moved and inside and under and not self.pulled:
            # щелчок по выделенному: верхний, а если он и выделен — следующий под ним
            chosen = self.model.chosen
            following = under[(under.index(chosen[-1]) + 1) % len(under)] if len(chosen) == 1 and chosen[-1] in under else under[0]
            self._pick([following], more)
        elif self.moved and not self.start and len(self.model.chosen) == 1 and self.model.chosen[0] in self.model.placed:
            self.model.reorder(self.model.chosen[0], here.x(), here.y())
        self.pulled = None
        self.viewport().update()

    # --- клавиши и файлы ------------------------------------------------------------------------
    def event(self, e):
        if e.type() == QEvent.Type.ShortcutOverride and e.key() in (Qt.Key.Key_Left, Qt.Key.Key_Right, Qt.Key.Key_Up, Qt.Key.Key_Down, Qt.Key.Key_F):
            e.accept()
            return True
        return super().event(e)

    def keyPressEvent(self, e):
        step = 10 if e.modifiers() & Qt.KeyboardModifier.ShiftModifier else 1
        way = {Qt.Key.Key_Left: (-step, 0), Qt.Key.Key_Right: (step, 0), Qt.Key.Key_Up: (0, -step), Qt.Key.Key_Down: (0, step)}.get(e.key())
        if way:
            boxes = {i: self.model.boxes[i] for i in self.model.movable()}
            self.model.put({i: (b[0] + way[0], b[1] + way[1], b[2], b[3]) for i, b in boxes.items()}, merge=("nudge", tuple(boxes)))
        elif e.key() == Qt.Key.Key_F:
            self.fit()
        else:
            super().keyPressEvent(e)

    def _picture(self, mime):
        return next((u.toLocalFile() for u in mime.urls() if Path(u.toLocalFile()).suffix.lower() in PICTURES), None)

    def dragEnterEvent(self, e):
        if self._picture(e.mimeData()):
            e.acceptProposedAction()

    dragMoveEvent = dragEnterEvent

    def dropEvent(self, e):
        if path := self._picture(e.mimeData()):
            at = self.mapToScene(e.position().toPoint())
            self.picture_dropped.emit(path, at.x(), at.y())
            e.acceptProposedAction()
