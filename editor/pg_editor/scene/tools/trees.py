"""Посадка леса кистью. Ctrl — рубить. Весь мазок — одна отмена."""
import itertools
import random

from PyQt6.QtGui import QPen

from ...core import transforms as tf
from ...core.land import trees
from ...core.schema import Field
from ...kit import qt
from ..drawers import circle
from .base import Tool

_stroke = itertools.count(1)


class TreeTool(Tool):
    name = "trees"
    shortcut = "Shift+T"
    options = (Field("Radius", "float", 6.0, min=.5, max=500), Field("Gap", "float", 2.5, min=.1, max=100), Field("Count", "int", 5, min=1, max=200))

    def __init__(self, context):
        super().__init__(context)
        self.cursor = self.target_id = None
        self.rng = random.Random()

    def _choose(self):
        """Выделенный лес, а если не выделен — первый в сцене."""
        found = [i for i, e in self.ctx.scene.items() if "Trees" in e["components"] and tf.visible(self.ctx.scene, i)]
        chosen = [i for i in self.ctx.doc.selection["scene"] if i in found]
        return next(iter(chosen or found), None)

    def press(self, pos, additive):
        self.target_id = self._choose()
        self.cutting = additive
        self.last = None
        if self.target_id is None:
            return
        self.ctx.doc.select("scene", [self.target_id])
        self.merge = ("trees", next(_stroke))
        self.move(pos)

    def move(self, pos):
        self.cursor = self.ctx.ground(pos, snap=False)
        if self.cursor is None or self.target_id not in self.ctx.scene:
            return
        if self.last is not None and (self.cursor - self.last).length() < self.values["Radius"] / 3:
            return              # мышь почти не сдвинулась: в том же месте не сажаем
        self.last = self.cursor
        item = self.ctx.doc.copy("scene", self.target_id)
        parts = item["components"]
        center = tf.origin(self.ctx.scene, self.target_id)
        x = self.cursor.x() - center.x()
        z = self.cursor.z() - center.z()
        new = trees.cleared(parts["Trees"], x, z, self.values["Radius"]) if self.cutting else trees.planted(parts["Trees"], x, z, self.values["Radius"], self.values["Gap"], self.values["Count"], self.rng)
        if new is not parts["Trees"]:
            parts["Trees"] = new
            self.ctx.doc.edit("tool.trees", "scene", {self.target_id: item}, self.merge)

    def release(self, _pos):
        self.target_id = None

    def cancel(self):
        self.cursor = self.target_id = None

    def paint(self, p):
        if self.cursor is not None:
            p.setPen(QPen(qt.theme_color("accent"), 2.5))
            for line in self.ctx.projector().polyline(self.ctx.draped(circle(self.cursor, self.values["Radius"]))):
                p.drawLine(*line)
