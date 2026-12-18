"""Посадка леса кистью. Ctrl — рубить. Весь мазок — одна отмена. Мазок считает движок (scene/engine_brush.py →
engine/src/PG.EditorHost/SceneTools/Brushes/TreeBrushTool.cs, её 16.12: ядро по частям на C#); без движка кисть не сажает."""
from ...core import transforms
from ...core.schema import Field
from ...kit import qt
from ..drawers import circle
from .base import Tool


class TreeTool(Tool):
    name = "trees"
    shortcut = "Shift+T"
    options = (Field("Radius", "float", 6.0, min=.5, max=500), Field("Gap", "float", 2.5, min=.1, max=100), Field("Count", "int", 5, min=1, max=200))

    def __init__(self, context):
        super().__init__(context)
        self.cursor = None
        from ..engine_brush import EngineBrush
        self.engine = EngineBrush(self)

    def chosen(self):
        """Выделенный лес, а если не выделен — первый в сцене."""
        found = [key for key, value in self.ctx.scene.items() if "Trees" in value["components"] and transforms.visible(self.ctx.scene, key)]
        chosen = [entity_id for entity_id in self.ctx.doc.selection["scene"] if entity_id in found]
        return next(iter(chosen or found), "")

    def brush_allowed(self):
        return bool(self.chosen())

    def brush_settings(self):
        return {"radius": self.values["Radius"], "gap": self.values["Gap"], "count": self.values["Count"]}

    def written(self, change):
        """Ответ движка: новая строка Places леса."""
        items = {}
        for key, places in change.get("trees", {}).items():
            if key in self.ctx.scene and "Trees" in self.ctx.scene[key]["components"]:
                item = self.ctx.doc.copy("scene", key)
                item["components"]["Trees"] = {**item["components"]["Trees"], "Places": places}
                items[key] = item
        return items

    def press(self, pos, additive):
        self.cursor = self.ctx.ground(pos, snap=False)
        if self.engine.active():
            self.engine.press(pos, additive)

    def move(self, pos):
        self.cursor = self.ctx.ground(pos, snap=False)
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
            out.line(self.ctx.draped(circle(self.cursor, self.values["Radius"])), qt.theme_color("accent"), 2.5)
