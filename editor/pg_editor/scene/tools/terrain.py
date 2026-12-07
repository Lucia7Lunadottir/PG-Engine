"""Лепка и покраска ландшафта. Весь мазок — одна отмена."""
import itertools

from PyQt6.QtGui import QPen

from ...core import ground, terrain
from ...core.schema import Field
from ...kit import qt
from ..drawers import circle
from .base import Tool

INVERSE = {"Raise": "Lower", "Lower": "Raise"}
_stroke = itertools.count(1)


class TerrainTool(Tool):
    name, shortcut = "terrain", "T"
    options = (Field("Brush", "enum", "Raise", options=tuple(terrain.BRUSHES)),
               Field("Radius", "float", 8.0, min=.5, max=500), Field("Strength", "float", .3, min=.01, max=10),
               Field("Layer", "int", 2, min=1, max=terrain.LAYERS))

    def __init__(self, context):
        super().__init__(context)
        self.cursor = self.target_id = None

    def _choose(self, point):
        """Выделенный ландшафт, а если не выделен — тот, что под курсором."""
        found = ground.terrains(self.ctx.scene)
        chosen = [i for i in self.ctx.doc.selection["scene"] if i in found]
        under = [i for i, t in found.items() if abs(point.x() - t.center.x()) <= t.size / 2
                 and abs(point.z() - t.center.z()) <= t.size / 2]
        return next(iter(chosen or under), None)

    def press(self, pos, additive):
        point = self.ctx.ground(pos, snap=False)
        self.target_id = self._choose(point) if point is not None else None
        if self.target_id is None:
            return
        self.ctx.doc.select("scene", [self.target_id])
        brush = self.values["Brush"]
        self.brush = INVERSE.get(brush, brush) if additive else brush
        self.level, self.merge = point.y(), ("terrain", next(_stroke))
        self.move(pos)

    def move(self, pos):
        self.cursor = self.ctx.ground(pos, snap=False)
        if self.cursor is None or self.target_id not in self.ctx.scene:
            return
        item = self.ctx.doc.copy("scene", self.target_id)
        parts = item["components"]
        land = ground.terrains(self.ctx.scene).get(self.target_id)
        if land is None:
            return
        parts["Terrain"] = terrain.brushed(parts["Terrain"], land, self.brush, self.cursor, self.values["Radius"],
                                           self.values["Strength"], self.level, self.values["Layer"] - 1)
        self.ctx.doc.edit("tool.terrain", "scene", {self.target_id: item}, self.merge)

    def release(self, _pos):
        self.target_id = None

    def cancel(self):
        self.cursor = self.target_id = None

    def paint(self, p):
        if self.cursor is not None:
            p.setPen(QPen(qt.theme_color("accent"), 2.5))
            for line in self.ctx.projector().polyline(self.ctx.draped(circle(self.cursor, self.values["Radius"]))):
                p.drawLine(*line)
