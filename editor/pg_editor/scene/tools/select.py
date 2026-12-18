from PyQt6.QtCore import QRectF
from PyQt6.QtGui import QPen

from ...kit import qt
from .base import Tool


class SelectTool(Tool):
    """Щелчок выбирает, рамка выбирает несколько."""
    name = "select"
    shortcut = "Q"

    def __init__(self, context):
        super().__init__(context)
        self.start = self.now = None
        self.kept = []

    def press(self, pos, additive):
        self.start = pos
        self.now = pos
        self.kept = list(self.ctx.doc.selection["scene"]) if additive else []

    def move(self, pos):
        self.now = pos
        if self.start is not None and (pos - self.start).manhattanLength() > 6:
            self._select_box(pos)               # видно сразу, не отпуская мышь

    def release(self, pos):
        if self.start is None:
            return
        if (pos - self.start).manhattanLength() <= 6:
            self._click(pos)
        else:
            self._select_box(pos)
        self.cancel()

    def _select_box(self, pos):
        box = QRectF(self.start, pos).normalized()
        inside = [entity_id for entity_id, at in self.ctx.visible_points() if box.contains(at)]
        self.ctx.doc.select("scene", self.kept + [entity_id for entity_id in inside if entity_id not in self.kept])

    def _click(self, pos):
        if (skeleton := self.ctx.skeleton) is not None and skeleton.shown_for(self.ctx.doc.selection["scene"]):
            bone = skeleton.pick(self.ctx.projector(), pos)          # кости выделенной модели — раньше объектов, как в Unity
            skeleton.choose(bone)
            if bone:
                return
        hit = self.ctx.pick(pos)
        chosen = list(self.kept)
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
