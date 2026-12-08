"""Холст дизайнера: экран игры и элементы на нём."""
from pathlib import Path

from PyQt6.QtCore import Qt
from PyQt6.QtGui import QPen, QPixmap
from PyQt6.QtWidgets import QGraphicsRectItem

from ...core import schema, ui_layout, ui_ops
from ...core.document import new_id
from ...kit import qt
from ..shared.canvas import SectionView
from .item import UiItem, snapped

SCREENS = (("Steam Deck", 1280, 800), ("Full HD", 1920, 1080), ("Android", 2400, 1080))


class UiView(SectionView):
    def __init__(self, doc):
        super().__init__(doc, "ui")
        self.rects, self.depth, self.pictures, self.folder = {}, {}, {}, ""
        self.frame = QGraphicsRectItem()
        self.frame.setZValue(-1e9)
        self.scene().addItem(self.frame)
        self.set_screen(*SCREENS[0][1:])

    # --- показ --------------------------------------------------------------------
    def make_item(self, item_id, data):
        return UiItem(self, item_id, data)

    def sync(self):
        items = self.doc.data["ui"]
        self.rects = ui_layout.rects(items, self.screen_size)
        self.depth = {i: n for n, i in enumerate(ui_layout.walk(items))}
        super().sync()

    def is_shown(self, item_id):
        """Спрятан сам или кто-то из родителей — не видно."""
        items = self.doc.data["ui"]
        while item_id is not None:
            if not items[item_id].get("active", True):
                return False
            item_id = items[item_id].get("parent")
        return True

    def picture(self, name):
        """Картинка проекта; None — её нет."""
        if not name or not self.folder:
            return None
        if name not in self.pictures:
            found = QPixmap(str(Path(self.folder) / name))
            self.pictures[name] = None if found.isNull() else found
        return self.pictures[name]

    def open_project(self, folder):
        self.folder = str(folder)
        self.pictures.clear()

    def set_screen(self, w, h):
        self.screen_size = (w, h)
        self.frame.setRect(0, 0, w, h)
        self.recolor()
        self.setSceneRect(-w, -h, 3 * w, 3 * h)
        self.sync()
        self.fit()

    def recolor(self, _theme=None):
        self.frame.setBrush(qt.theme_color("base"))
        self.frame.setPen(QPen(qt.theme_color("surface2"), 2))

    def fit(self):
        self.fitInView(self.frame.rect().adjusted(-40, -40, 40, 40), Qt.AspectRatioMode.KeepAspectRatio)

    def showEvent(self, e):
        super().showEvent(e)
        self.fit()

    # --- правка мышью ---------------------------------------------------------------
    def parent_box(self, item_id):
        parent = self.doc.data["ui"][item_id].get("parent")
        return self.items_by_id[parent].box() if parent is not None else (0, 0, *self.screen_size)

    def follow(self, item_id, way):
        """Двигают родителя — дети едут с ним. Выделенные дети едут сами."""
        for child in ui_layout.children(self.doc.data["ui"]).get(item_id, ()):
            item = self.items_by_id[child]
            if not item.isSelected():
                item.setPos(item.pos() + way)
                self.follow(child, way)

    def commit(self, items, resized):
        """Записать в документ то, что изменили мышью."""
        changes, data = {}, self.doc.data["ui"]
        for item in items:
            if item.box() == self.rects[item.item_id]:
                continue
            old = data[item.item_id]
            parent = old.get("parent")
            if parent is None or not ui_layout.flow(data[parent]):
                changes[item.item_id] = {**old, **ui_ops.local(old, item.box(), self.parent_box(item.item_id))}
            elif resized:                       # в ряду место выбирает родитель, а размер — свой
                new = ui_ops.local(old, item.box(), self.parent_box(item.item_id))
                changes[item.item_id] = {**old, **{k: v for k, v in new.items() if k in ("w", "h")}}
            else:
                changes |= self._reordered(parent)
        self.doc.edit("edit.move", "ui", changes)
        self.sync()

    def _reordered(self, parent):
        """Перетащили внутри ряда: новый порядок — по местам."""
        data = self.doc.data["ui"]
        ids = ui_layout.children(data)[parent]
        along = 0 if ui_layout.flow(data[parent]) == "Row" else 1

        def middle(i):
            box = self.items_by_id[i].box()
            return box[along] + box[2 + along] / 2
        orders = sorted(data[i]["order"] for i in ids)
        return {i: {**data[i], "order": order} for i, order in zip(sorted(ids, key=middle), orders)}

    # --- создать и вложить ------------------------------------------------------------
    def add(self, kind):
        """Новый элемент — внутрь выделенной пустышки или панели, иначе рядом с выделенным."""
        data, chosen = self.doc.data["ui"], self.doc.selection["ui"]
        parent = None
        if len(chosen) == 1:
            parent = chosen[0] if data[chosen[0]]["type"] in ui_layout.CONTAINERS else data[chosen[0]].get("parent")
        room = self.rects[parent][2:] if parent is not None else self.screen_size
        record = {"type": kind, "order": self.doc.next_order("ui"), "parent": parent, "active": True, **schema.defaults(schema.UI_TYPES[kind])}
        for size, n in (("w", 0), ("h", 1)):
            record[size] = min(record[size], max(8, room[n]))
        record |= {"x": snapped((room[0] - record["w"]) / 2), "y": snapped((room[1] - record["h"]) / 2)}
        item_id = new_id()
        self.doc.edit("edit.create", "ui", {item_id: record})
        self.doc.select("ui", [item_id])
        return item_id

    def wrap(self):
        """Вложить выделенное в новую пустышку по его границам."""
        data = self.doc.data["ui"]
        inside = {j for i in self.doc.selection["ui"] for j in ui_layout.below(data, i)}
        ids = [i for i in ui_layout.walk(data) if i in self.doc.selection["ui"] and i not in inside]
        if not ids or len({data[i].get("parent") for i in ids}) != 1:
            return None
        boxes = [self.rects[i] for i in ids]
        left, top = min(b[0] for b in boxes), min(b[1] for b in boxes)
        box = (left, top, max(b[0] + b[2] for b in boxes) - left, max(b[1] + b[3] for b in boxes) - top)
        parent, empty = data[ids[0]].get("parent"), new_id()
        record = {"type": "Empty", "order": data[ids[0]]["order"], "parent": parent, "active": True, **schema.defaults(schema.UI_TYPES["Empty"])}
        record |= ui_ops.local(record, box, self.parent_box(ids[0]))
        changes = {i: {**data[i], "parent": empty, **ui_ops.local(data[i], self.rects[i], box)} for i in ids}
        self.doc.edit("ui.wrap", "ui", {empty: record, **changes})
        self.doc.select("ui", [empty])
        return empty
