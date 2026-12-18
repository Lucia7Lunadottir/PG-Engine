"""Плитки: кисть кладёт выбранную плитку в клетку Tilemap, Ctrl — стирает. Весь мазок — одна отмена. Мазок считает
движок (scene/engine_brush.py → engine/src/PG.EditorHost/SceneTools/Brushes/TileBrushTool.cs); без движка кисть не кладёт."""
from PyQt6.QtGui import QMatrix4x4, QVector3D

from ...core import transforms
from ...core.land import ground
from ...core.schema import Field
from ...kit import qt
from .base import Tool


class TileTool(Tool):
    name = "tiles"
    shortcut = "Shift+B"
    options = (Field("Tile", "int", 0, min=0, max=4095),)

    def __init__(self, context):
        super().__init__(context)
        self.cursor = None
        from ..engine_brush import EngineBrush
        self.engine = EngineBrush(self)

    def chosen(self):
        """Выделенное поле плиток, а если не выделено — первое в сцене."""
        found = [key for key, value in self.ctx.scene.items() if "Tilemap" in value["components"] and transforms.visible(self.ctx.scene, key)]
        chosen = [entity_id for entity_id in self.ctx.doc.selection["scene"] if entity_id in found]
        return next(iter(chosen or found), "")

    def brush_allowed(self):
        return bool(self.chosen())

    def brush_settings(self):
        return {"tile": self.values["Tile"]}

    def written(self, change):
        """Ответ движка: новая строка Tiles поля."""
        items = {}
        for key, tiles in change.get("tiles", {}).items():
            if key in self.ctx.scene and "Tilemap" in self.ctx.scene[key]["components"]:
                item = self.ctx.doc.copy("scene", key)
                item["components"]["Tilemap"] = {**item["components"]["Tilemap"], "Tiles": tiles}
                items[key] = item
        return items

    def _cell(self, pos):
        """Углы клетки поля под курсором в мире; None — поля нет или курсор мимо его плоскости."""
        key = self.chosen()
        if not key:
            return None
        matrix = transforms.world_matrix(self.ctx.scene, key)
        projector = self.ctx.projector()
        normal = matrix.mapVector(QVector3D(0, 0, 1)).normalized()
        point = ground.on_plane(projector.origin(pos), projector.direction(pos), normal, matrix.map(QVector3D(0, 0, 0)))
        if point is None:
            return None
        inverse, _ok = matrix.inverted()
        local = inverse.map(point)
        width, height = self.ctx.scene[key]["components"]["Tilemap"].get("CellSize", [1, 1])
        if width <= 0 or height <= 0:
            return None
        x, y = local.x() // width * width, local.y() // height * height
        return [matrix.map(QVector3D(x + dx, y + dy, 0)) for dx, dy in ((0, 0), (width, 0), (width, height), (0, height), (0, 0))]

    def press(self, pos, additive):
        self.cursor = self._cell(pos)
        if self.engine.active():
            self.engine.press(pos, additive)

    def move(self, pos):
        self.cursor = self._cell(pos)
        if self.engine.active():
            self.engine.move(pos)

    def release(self, pos):
        if self.engine.active():
            self.engine.release(pos)

    def cancel(self):
        self.engine.cancel()
        self.cursor = None

    def shapes(self, out):
        if self.cursor is not None:
            out.line(self.cursor, qt.theme_color("accent"), 2.5)
