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
        seen = [i for i in self.boxes if i != self.canvas and i in self.visible and i in scene]
        plain = [i for i in seen if not any(g in scene[i]["components"] for g in GRAPHICS)]
        # ids — порядок рисования отдельным списком: в словаре он по пути к окну не сохраняется
        return {"version": self.version, "canvas": self.canvas or "", "size": list(self.size), "draws": self.draws, "ids": seen,
                "boxes": {i: list(self.boxes[i]) for i in seen}, "around": {i: list(self.parent_box(i)) for i in seen},
                "parents": {i: scene[i]["parent"] or "" for i in seen}, "plain": plain, "placed": [i for i in seen if i in self.placed],
                "chosen": self.chosen, "movable": self.movable() if self.canvas else [],
                "presets": [[p, str(tr(f"preset.{p}"))] for p in ui_presets.ELEMENTS]}

    @property
    def scene(self):
        return self.doc.data["scene"]

    @property
    def chosen(self):
        """Выделенные элементы этого холста, без самого холста."""
        return [i for i in self.doc.selection["scene"] if i in self.boxes and i != self.canvas and i in self.scene]

    def _changed(self, ids):
        if self.canvas in ids or any(i in self.boxes or i in self.scene and rects.is_element(self.scene[i]) for i in ids):
            self.refresh()

    def _selected(self):
        """Выделили элемент другого холста — показываем тот холст."""
        for i in reversed(self.doc.selection["scene"]):
            canvas = rects.canvas_of(self.scene, i)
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
        names = [(i, self.scene[i]["name"]) for i in found]
        if names != self.known:
            self.known = names
            self.listed.emit()
        if self.canvas is None:
            return self.shown.emit()
        entities = rects.inside(self.scene, self.canvas)
        keys = {e["components"]["LocalizeText"]["Key"] for e in entities.values() if e and "LocalizeText" in e["components"]}
        self.wanted.emit({"canvas": self.canvas, "entities": entities, "words": {k: self.words[k] for k in keys if k in self.words}, "width": self.size[0], "height": self.size[1]})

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
        found = [i for i, (l, t, w, h) in self.boxes.items() if i != self.canvas and i in self.visible and i in self.scene and l <= x < l + w and t <= y < t + h][::-1]
        drawn = [i for i in found if any(g in self.scene[i]["components"] for g in GRAPHICS)]
        return drawn + [i for i in found if i not in drawn]

    def within(self, area):
        x, y, w, h = area
        return [i for i, (l, t, bw, bh) in self.boxes.items() if i != self.canvas and i in self.visible and l >= x and t >= y and l + bw <= x + w and t + bh <= y + h]

    def movable(self):
        """Кого двигать мышью: без детей выделенных и без тех, кого расставляет группа."""
        return [i for i in scene_ops.roots(self.doc, self.chosen) if i not in self.placed]

    # --- правки -----------------------------------------------------------------------------
    def put(self, boxes, merge=None):
        """Поставить элементы в эти рамки: {id: (x, y, w, h)}."""
        changes = {}
        for i, where in boxes.items():
            item = self.scene[i]
            rect = rects.placed(item["components"][rects.RECT], where, self.parent_box(i))
            changes[i] = {**item, "components": {**item["components"], rects.RECT: rect}}
        if changes:
            self.doc.edit("edit.move", "scene", changes, merge=merge)

    def align(self, side):
        """Прижать к краю или середине: одного — к родителю, нескольких — друг к другу."""
        ids = self.movable()
        if not ids:
            return
        around = self.parent_box(ids[0])
        if len(ids) > 1:
            all_ = [self.boxes[i] for i in ids]
            x = min(b[0] for b in all_)
            y = min(b[1] for b in all_)
            around = (x, y, max(b[0] + b[2] for b in all_) - x, max(b[1] + b[3] for b in all_) - y)
        result = {}
        for i in ids:
            x, y, w, h = self.boxes[i]
            ax, ay, aw, ah = around
            x = {"left": ax, "center_x": ax + (aw - w) / 2, "right": ax + aw - w}.get(side, x)
            y = {"top": ay, "center_y": ay + (ah - h) / 2, "bottom": ay + ah - h}.get(side, y)
            result[i] = (x, y, w, h)
        self.put(result)

    def reorder(self, item_id, x, y):
        """Перетащили внутри группы: новый порядок — по месту."""
        parent = self.scene[item_id]["parent"]
        group = self.scene[parent]["components"]
        others = [i for i, e in self.doc.ordered("scene") if e["parent"] == parent and i != item_id and i in self.placed]
        along = 1 if "VerticalLayoutGroup" in group else 0
        nearest = min(others, key=lambda i: abs(self.boxes[i][0] + self.boxes[i][2] / 2 - x) + abs(self.boxes[i][1] + self.boxes[i][3] / 2 - y), default=None)
        if nearest:
            middle = self.boxes[nearest][along] + self.boxes[nearest][2 + along] / 2
            scene_ops.reparent(self.doc, [item_id], nearest, "below" if (x, y)[along] > middle else "above")
