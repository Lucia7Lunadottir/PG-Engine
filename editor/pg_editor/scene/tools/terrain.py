"""Лепка и покраска ландшафта. Весь мазок — одна отмена. Мазок считает движок (scene/engine_brush.py →
engine/src/PG.EditorHost/SceneTools/Brushes); без движка кисть не рисует. «Соседняя земля» (новая земля рядом) — здесь."""
from PyQt6.QtGui import QVector3D

from ...core.land import ground, neighbors, terrain
from ...core import presets
from ...core.schema import Field
from ...kit import qt
from ..drawers import circle
from .base import Tool

NEIGHBOR = "Neighbor"              # не кисть: поставить рядом ещё один ландшафт
BRUSHES = ("Raise", "Lower", "Smooth", "Flatten", "SetHeight", "Paint")     # кисти движка (PG.Core/Terrains/TerrainBrush.cs)
SHAPES = ("Soft", "Hard", "Noise")


class TerrainTool(Tool):
    name = "terrain"
    shortcut = "T"
    options = (Field("Brush", "enum", "Raise", options=(*BRUSHES, NEIGHBOR)),
               Field("Radius", "float", 8.0, min=.5, max=500), Field("Strength", "float", .3, min=.01, max=10),
               Field("Layer", "int", 2, min=1, max=terrain.LAYERS), Field("Shape", "enum", "Soft", options=SHAPES),
               Field("Height", "float", 0.0, min=-10000, max=10000))

    def __init__(self, context):
        super().__init__(context)
        self.cursor = self.target_id = None
        from ..engine_brush import EngineBrush
        self.engine = EngineBrush(self)                 # пока движок рисует «Сцену», мазок считает он (SceneTools/Brushes)

    def chosen(self):
        """Выделенная земля (движку: на какой рисовать); "" — не выделена: возьмёт ту, что под курсором."""
        found = ground.terrains(self.ctx.scene)
        return next((entity_id for entity_id in reversed(self.ctx.doc.selection["scene"]) if entity_id in found), "")

    def brush_allowed(self):
        return self.values["Brush"] != NEIGHBOR

    def brush_settings(self):
        values = self.values
        return {"brush": values["Brush"], "radius": values["Radius"], "strength": values["Strength"], "layer": values["Layer"], "shape": values["Shape"], "height": values["Height"]}

    def written(self, change):
        """Ответ движка: изменившиеся полосы строк Terrain задетых земель (engine_brush.spliced)."""
        from ..engine_brush import spliced
        scene, items = self.ctx.scene, {}
        for key, fields in change.get("lands", {}).items():
            if key in scene and "Terrain" in scene[key]["components"]:
                item = self.ctx.doc.copy("scene", key)
                values = item["components"]["Terrain"]
                item["components"]["Terrain"] = {**values, **{field: spliced(values.get(field, ""), part) for field, part in fields.items()}}
                items[key] = item
        return items

    def press(self, pos, additive):
        if self.engine.active():
            self.cursor = self.ctx.ground(pos, snap=False)
            return self.engine.press(pos, additive)
        if self.values["Brush"] == NEIGHBOR:
            return self._grow(self.ctx.ground(pos, snap=False))

    def move(self, pos):
        self.cursor = self.ctx.ground(pos, snap=False)
        if self.engine.active():
            return self.engine.move(pos)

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
