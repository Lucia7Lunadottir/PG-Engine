"""Лепка и покраска ландшафта. Весь мазок — одна отмена."""
import itertools

from PyQt6.QtGui import QVector3D

from ...core.land import ground, neighbors, terrain
from ...core import presets
from ...core.schema import Field
from ...kit import qt
from ..drawers import circle
from .base import Tool

NEIGHBOR = "Neighbor"              # не кисть: поставить рядом ещё один ландшафт
INVERSE = {"Raise": "Lower", "Lower": "Raise"}
_stroke = itertools.count(1)


class TerrainTool(Tool):
    name = "terrain"
    shortcut = "T"
    options = (Field("Brush", "enum", "Raise", options=(*terrain.BRUSHES, NEIGHBOR)),
               Field("Radius", "float", 8.0, min=.5, max=500), Field("Strength", "float", .3, min=.01, max=10),
               Field("Layer", "int", 2, min=1, max=terrain.LAYERS), Field("Shape", "enum", "Soft", options=tuple(terrain.SHAPES)),
               Field("Height", "float", 0.0, min=-10000, max=10000))

    def __init__(self, context):
        super().__init__(context)
        self.cursor = self.target_id = None
        from ..engine_brush import EngineBrush
        self.engine = EngineBrush(self)                 # пока движок рисует «Сцену», мазок считает он (SceneTools/Brushes)

    def chosen(self):
        """Выделенная земля (движку: на какой рисовать); "" — не выделена: возьмёт ту, что под курсором."""
        found = ground.terrains(self.ctx.scene)
        return next((i for i in reversed(self.ctx.doc.selection["scene"]) if i in found), "")

    def _choose(self, point):
        """Выделенный ландшафт, а если не выделен — тот, что под курсором."""
        found = ground.terrains(self.ctx.scene)
        chosen = [i for i in self.ctx.doc.selection["scene"] if i in found]
        under = [i for i, t in found.items() if abs(point.x() - t.center.x()) <= t.size / 2
                 and abs(point.z() - t.center.z()) <= t.size / 2]
        return next(iter(chosen or under), None)

    def press(self, pos, additive):
        if self.engine.active():
            self.cursor = self.ctx.ground(pos, snap=False)
            return self.engine.press(pos, additive)
        point = self.ctx.ground(pos, snap=False)
        if self.values["Brush"] == NEIGHBOR:
            return self._grow(point)
        self.target_id = self._choose(point) if point is not None else None
        if self.target_id is None:
            return
        self.ctx.doc.select("scene", [self.target_id])
        brush = self.values["Brush"]
        self.brush = INVERSE.get(brush, brush) if additive else brush
        self.level = point.y()
        self.merge = ("terrain", next(_stroke))
        if brush == "SetHeight":            # как Set Height: высота от низа земли, а не та, где нажали
            self.level = ground.terrains(self.ctx.scene)[self.target_id].center.y() + self.values["Height"]
        self.move(pos)

    def move(self, pos):
        self.cursor = self.ctx.ground(pos, snap=False)
        if self.engine.active():
            return self.engine.move(pos)
        if self.cursor is None or self.target_id not in self.ctx.scene:
            return
        radius = self.values["Radius"]
        changed = {}
        lands = ground.terrains(self.ctx.scene)
        for i, land in lands.items():           # у края кисть задевает и соседа
            own = i == self.target_id or self.target_id in lands and neighbors.side_of(lands[self.target_id], land)
            if own and max(abs(self.cursor.x() - land.center.x()), abs(self.cursor.z() - land.center.z())) <= land.size / 2 + radius:
                values = self.ctx.scene[i]["components"]["Terrain"]
                changed[i] = terrain.brushed(values, land, self.brush, self.cursor, radius, self.values["Strength"], self.level, self.values["Layer"] - 1, self.values["Shape"])
        if not changed:
            return
        items = {}
        for i, values in neighbors.welded(self.ctx.scene, changed).items():
            items[i] = self.ctx.doc.copy("scene", i)
            items[i]["components"]["Terrain"] = values
        self.ctx.doc.edit("tool.terrain", "scene", items, self.merge)

    def _grow(self, point):
        """Новый ландшафт там, куда щёлкнули, вплотную к соседнему."""
        place = neighbors.free_place(self.ctx.scene, point) if point is not None else None
        if place:
            record = neighbors.made(self.ctx.scene, *place)
            presets.add(self.ctx.doc, {**record, "order": self.ctx.doc.next_order("scene")})

    def release(self, pos):
        if self.engine.active():
            self.engine.release(pos)
        self.target_id = None

    def cancel(self):
        self.engine.cancel()
        self.cursor = self.target_id = None

    def shapes(self, out):
        if self.cursor is not None and self.values["Brush"] != NEIGHBOR:
            out.line(self.ctx.draped(circle(self.cursor, self.values["Radius"])), qt.theme_color("accent"), 2.5)
        elif self.cursor is not None and (place := neighbors.free_place(self.ctx.scene, self.cursor)):
            (x, y, z), half = place[1], ground.terrains(self.ctx.scene)[place[0]].size / 2
            corners = [QVector3D(x + dx * half, y, z + dz * half) for dx, dz in ((-1, -1), (1, -1), (1, 1), (-1, 1), (-1, -1))]
            out.line(corners, qt.theme_color("accent"), 2.5)
