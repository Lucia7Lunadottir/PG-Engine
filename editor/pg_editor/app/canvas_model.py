"""Холст, открытый на вкладке «Интерфейс»: что на нём и где. Сами элементы — обычные объекты сцены, выделение тоже общее.

Показывает его окно на C# (engine/src/PG.Editor/UiCanvas): оно берёт отсюда раскладку (state) и просит правки командами
canvas_… (app/remote_canvas.py). Раскладывает холст движок — тем же кодом, что в игре (app/pages.py)."""
from PyQt6.QtCore import QObject, pyqtSignal

from ..core import rects, scene_ops, ui_presets
from ..kit import tr

GRAPHICS = ("Image", "Text")
SIDES = ("left", "center_x", "right", "top", "center_y", "bottom")      # к чему прижимают: canvas_align


class CanvasModel(QObject):
    wanted = pyqtSignal(dict)           # разложи этот холст
    shown = pyqtSignal()                # пришла раскладка
    listed = pyqtSignal()               # холстов стало больше или меньше

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.canvas = None
        self.boxes = {}
        self.draws = []
        self.visible = set()
        self.placed = set()
        self.screen = (1920, 1080)
        self.known = None
        self.words = {}
        self.version = 0                # растёт с каждой новой раскладкой и выделением: окно не перечитывает зря
        self.shown.connect(self._count)
        doc.changed.connect(lambda section, ids: section == "scene" and self._changed(ids))
        doc.selected.connect(lambda section: section == "scene" and self._selected())
        doc.loaded.connect(self.refresh)

    def _count(self):
        self.version += 1

    def state(self):
        """Всё, что показывает окно: рамки видимых элементов (нижние первыми), что рисовать, выделенное и кого можно двигать."""
        scene = self.scene
        seen = [box for box in self.boxes if box != self.canvas and box in self.visible and box in scene]
        plain = [element_id for element_id in seen if not any(graphic in scene[element_id]["components"] for graphic in GRAPHICS)]
        # ids — порядок рисования отдельным списком: в словаре он по пути к окну не сохраняется
        return {"version": self.version, "canvas": self.canvas or "", "size": list(self.size), "draws": self.draws, "ids": seen,
                "boxes": {element_id: list(self.boxes[element_id]) for element_id in seen}, "around": {element_id: list(self.parent_box(element_id)) for element_id in seen},
                "parents": {entity_id: scene[entity_id]["parent"] or "" for entity_id in seen}, "plain": plain, "placed": [entity_id for entity_id in seen if entity_id in self.placed],
                "chosen": self.chosen, "movable": self.movable() if self.canvas else [],
                "presets": [[preset, str(tr(f"preset.{preset}"))] for preset in ui_presets.ELEMENTS]}

    @property
    def scene(self):
        return self.doc.data["scene"]

    @property
    def chosen(self):
        """Выделенные элементы этого холста, без самого холста."""
        return [entity_id for entity_id in self.doc.selection["scene"] if entity_id in self.boxes and entity_id != self.canvas and entity_id in self.scene]

    def _changed(self, ids):
        if self.canvas in ids or any(item_id in self.boxes or item_id in self.scene and rects.is_element(self.scene[item_id]) for item_id in ids):
            self.refresh()

    def _selected(self):
        """Выделили элемент другого холста — показываем тот холст."""
        for entity_id in reversed(self.doc.selection["scene"]):
            canvas = rects.canvas_of(self.scene, entity_id)
            if canvas and canvas != self.canvas:
                self.open(canvas)
                break
        self.shown.emit()

    def open(self, canvas):
        self.canvas = canvas
        self.refresh()

    def refresh(self):
        found = rects.canvases(self.scene)
        if self.canvas not in found:
            self.canvas = next(iter(found), None)
            self.boxes = {}
            self.draws = []
        names = [(entity_id, self.scene[entity_id]["name"]) for entity_id in found]
        if names != self.known:
            self.known = names
            self.listed.emit()
        if self.canvas is None:
            return self.shown.emit()
        entities = rects.inside(self.scene, self.canvas)
        keys = {entity["components"]["LocalizeText"]["Key"] for entity in entities.values() if entity and "LocalizeText" in entity["components"]}
        self.wanted.emit({"canvas": self.canvas, "entities": entities, "words": {key: self.words[key] for key in keys if key in self.words}, "width": self.size[0], "height": self.size[1]})

    def use_words(self, words):
        """Переводы для надписей: {ключ: текст}."""
        if words != self.words:
            self.words = words
            self.refresh()

    @property
    def size(self):
        """Экран в точках холста."""
        return rects.screen_in(self.scene[self.canvas]["components"][rects.CANVAS], *self.screen) if self.canvas in self.scene else (1920.0, 1080.0)

    def laid(self, answer):
        if answer["canvas"] == self.canvas:
            self.boxes = answer["boxes"]
            self.draws = answer["draws"]
            self.visible = set(answer["shown"])
            self.placed = set(answer["placed"])
            self.shown.emit()

    # --- что где --------------------------------------------------------------------------
    def parent_box(self, item_id):
        return self.boxes.get(self.scene[item_id]["parent"], (0, 0, *self.size))

    def at(self, x, y):
        """Все элементы под точкой, верхний первым. Пустышки — после картинок: сквозь них видно."""
        found = [box_key for box_key, (l, t, w, h) in self.boxes.items() if box_key != self.canvas and box_key in self.visible and box_key in self.scene and l <= x < l + w and t <= y < t + h][::-1]
        drawn = [element_id for element_id in found if any(graphic in self.scene[element_id]["components"] for graphic in GRAPHICS)]
        return drawn + [element_id for element_id in found if element_id not in drawn]

    def within(self, area):
        x, y, width, height = area
        return [box_key for box_key, (l, t, bw, bh) in self.boxes.items() if box_key != self.canvas and box_key in self.visible and l >= x and t >= y and l + bw <= x + width and t + bh <= y + height]

    def movable(self):
        """Кого двигать мышью: без детей выделенных и без тех, кого расставляет группа."""
        return [root for root in scene_ops.roots(self.doc, self.chosen) if root not in self.placed]

    # --- правки -----------------------------------------------------------------------------
    def put(self, boxes, merge=None):
        """Поставить элементы в эти рамки: {id: (x, y, w, h)}."""
        changes = {}
        for box_key, where in boxes.items():
            item = self.scene[box_key]
            rect = rects.placed(item["components"][rects.RECT], where, self.parent_box(box_key))
            changes[box_key] = {**item, "components": {**item["components"], rects.RECT: rect}}
        if changes:
            self.doc.edit("edit.move", "scene", changes, merge=merge)

    def align(self, side):
        """Прижать к краю или середине: одного — к родителю, нескольких — друг к другу."""
        ids = self.movable()
        if not ids:
            return
        around = self.parent_box(ids[0])
        if len(ids) > 1:
            all_ = [self.boxes[item_id] for item_id in ids]
            x = min(box[0] for box in all_)
            y = min(box[1] for box in all_)
            around = (x, y, max(box[0] + box[2] for box in all_) - x, max(box[1] + box[3] for box in all_) - y)
        result = {}
        for item_id in ids:
            x, y, width, height = self.boxes[item_id]
            ax, ay, aw, ah = around
            x = {"left": ax, "center_x": ax + (aw - width) / 2, "right": ax + aw - width}.get(side, x)
            y = {"top": ay, "center_y": ay + (ah - height) / 2, "bottom": ay + ah - height}.get(side, y)
            result[item_id] = (x, y, width, height)
        self.put(result)

    def reorder(self, item_id, x, y):
        """Перетащили внутри группы: новый порядок — по месту."""
        parent = self.scene[item_id]["parent"]
        group = self.scene[parent]["components"]
        others = [entity_id for entity_id, entity in self.doc.ordered("scene") if entity["parent"] == parent and entity_id != item_id and entity_id in self.placed]
        along = 1 if "VerticalLayoutGroup" in group else 0
        nearest = min(others, key=lambda element_id: abs(self.boxes[element_id][0] + self.boxes[element_id][2] / 2 - x) + abs(self.boxes[element_id][1] + self.boxes[element_id][3] / 2 - y), default=None)
        if nearest:
            middle = self.boxes[nearest][along] + self.boxes[nearest][2 + along] / 2
            scene_ops.reparent(self.doc, [item_id], nearest, "below" if (x, y)[along] > middle else "above")
