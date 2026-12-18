"""Мышь для обзора: курсор спрятан и не упирается в край окна."""
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QCursor

PATIENCE = 40           # столько движений ждём, пока система перенесёт курсор


def _length(offset):
    return offset.manhattanLength()


class MouseGrab:
    def __init__(self, widget, warp=QCursor.setPos):
        self.widget = widget
        self.warp = warp
        self.active = False
        self.last = self.target = None          # где мышь была; куда её просили перенести
        self.waited = 0

    def start(self):
        if not self.active:
            self.active = True
            self.last = None
            self.target = None
            self.widget.setCursor(Qt.CursorShape.BlankCursor)

    def stop(self):
        if self.active:
            self.active = False
            self.widget.unsetCursor()

    def moved(self, pos):
        """На сколько рука сдвинула мышь: перенос курсора в середину за движение не считается."""
        pos = QPointF(pos)
        if self.last is None:
            self.last = pos
        if self.target is not None:
            self.waited += 1
            if _length(pos - self.target) < _length(pos - self.last):
                self.last, self.target = self.target, None      # перенос сработал
            elif self.waited > PATIENCE:
                self.target = None                              # система не переносит: попробуем позже
        way, self.last = pos - self.last, pos
        self._recenter(pos)
        return way

    def _recenter(self, pos):
        middle = QPointF(self.widget.rect().center())
        if self.target is None and _length(pos - middle) > min(self.widget.width(), self.widget.height()) / 4:
            self.target = middle
            self.waited = 0
            self.warp(self.widget.mapToGlobal(middle.toPoint()))
