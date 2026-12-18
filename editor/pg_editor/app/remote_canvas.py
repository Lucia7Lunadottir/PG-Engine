"""Команды пульта для окна холста на вкладке «Интерфейс» (оно на C#: engine/src/PG.Editor/UiCanvas/CanvasWindow.cs).
Элементы холста — обычные объекты сцены: правки идут через документ, с Ctrl+Z."""
from ..core import ui_presets
from .canvas_model import SIDES
from .remote_base import RemoteError, command, edit


class CanvasCommands:
    @property
    def _canvas(self):
        """Холст, открытый на вкладке (app/canvas_model.py)."""
        return self.window.ui_page.model

    def _elements(self, ids):
        """Элементы открытого холста; чужой id — отказ."""
        known = self._canvas.boxes
        ids = [str(item_id) for item_id in ids]
        for item_id in ids:
            if item_id not in known or item_id not in self.doc.data["scene"]:
                raise RemoteError(f"no element {item_id} on the open canvas")
        return ids

    @command
    def canvas_state(self):
        """What the canvas window shows: the open canvas and its size, boxes of visible elements (bottom first), what to draw, the selection, elements that may be moved, presets for the Add menu."""
        return self._canvas.state()

    @command
    def canvas_select(self, ids):
        """Select these elements of the open canvas (they are scene objects: the Hierarchy and the Inspector follow)."""
        self.doc.select("scene", self._elements(ids))

    @edit
    def canvas_put(self, boxes, merge=""):
        """Put elements into these boxes: {id: [x, y, width, height]} in canvas points. merge — a label: moves with the same label are one undo."""
        placed = {element: tuple(float(number) for number in boxes[element]) for element in self._elements(boxes)}
        self._canvas.put(placed, merge=("canvas", str(merge)) if merge else None)

    @edit
    def canvas_align(self, side):
        """Align the selected elements: left, center_x, right, top, center_y, bottom. One element — to its parent, several — to each other."""
        if side not in SIDES:
            raise RemoteError(f"no side {side}: {', '.join(SIDES)}")
        self._canvas.align(side)

    @edit
    def canvas_reorder(self, id, x, y):
        """An element of a layout group was dragged to this point of the canvas: it takes the place in the group's order by that point."""
        (item,) = self._elements([id])
        self._canvas.reorder(item, float(x), float(y))

    @edit
    def canvas_add(self, preset):
        """Add a UI element by its preset (ui_text, ui_image, ui_button…); canvas — a new canvas. Returns its id."""
        if preset != "canvas" and preset not in ui_presets.ELEMENTS:
            raise RemoteError(f"no UI preset {preset}: canvas, {', '.join(ui_presets.ELEMENTS)}")
        return ui_presets.create(self.doc, preset)

    @edit
    def canvas_drop(self, path, x, y):
        """A picture file was dropped on the canvas at this point: it is copied into the project and becomes an Image of its size."""
        self.window.pages.drop_picture(self.window.assets.bring(str(path)), float(x), float(y))
