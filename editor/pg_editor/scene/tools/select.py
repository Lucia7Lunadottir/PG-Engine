from PyQt6.QtCore import QRectF
from PyQt6.QtGui import QPen

from ...kit import qt
from .base import Tool


class SelectTool(Tool):
    """Щелчок выбирает, рамка выбирает несколько."""
    name, shortcut = "select", "Q"

    def __init__(self, context):
        super().__init__(context)
        self.start = self.now = None
        self.additive = False

    def press(self, pos, additive):
        self.start, self.now, self.additive = pos, pos, additive

    def move(self, pos):
        self.now = pos

    def release(self, pos):
        if self.start is None:
            return
        if (pos - self.start).manhattanLength() <= 6:
            self._click(pos)
        else:
            box = QRectF(self.start, pos).normalized()
            inside = [i for i, at in self.ctx.visible_points() if box.contains(at)]
            old = self.ctx.doc.selection["scene"] if self.additive else []
            self.ctx.doc.select("scene", old + [i for i in inside if i not in old])
        self.cancel()

    def _click(self, pos):
        hit = self.ctx.pick(pos)
        chosen = list(self.ctx.doc.selection["scene"]) if self.additive else []
        if hit in chosen:
            chosen.remove(hit)
        elif hit:
            chosen.append(hit)
        self.ctx.doc.select("scene", chosen)

    def cancel(self):
        self.start = self.now = None

    def paint(self, painter):
        if self.start:
            painter.setPen(QPen(qt.theme_color("accent"), 1.5))
            painter.setBrush(qt.theme_color("accent", 40))
            painter.drawRect(QRectF(self.start, self.now).normalized())
