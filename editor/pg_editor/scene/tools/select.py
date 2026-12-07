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
        hit = self.ctx.pick(pos)
        chosen = list(self.ctx.doc.selection["scene"]) if additive else []
        if hit in chosen:
            chosen.remove(hit)
        elif hit:
            chosen.append(hit)
        self.ctx.doc.select("scene", chosen)
        self.start, self.now, self.additive = (None if hit else pos), pos, additive

    def move(self, pos):
        self.now = pos

    def release(self, pos):
        if self.start and (pos - self.start).manhattanLength() > 6:
            box = QRectF(self.start, pos).normalized()
            inside = [i for i, at in self.ctx.visible_points() if box.contains(at)]
            old = self.ctx.doc.selection["scene"] if self.additive else []
            self.ctx.doc.select("scene", old + [i for i in inside if i not in old])
        self.cancel()

    def cancel(self):
        self.start = self.now = None

    def paint(self, painter):
        if self.start:
            painter.setPen(QPen(qt.theme_color("accent"), 1.5))
            painter.setBrush(qt.theme_color("accent", 40))
            painter.drawRect(QRectF(self.start, self.now).normalized())
