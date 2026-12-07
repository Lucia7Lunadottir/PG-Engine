"""Дерево объектов сцены."""
from PyQt6.QtCore import Qt, QTimer
from PyQt6.QtWidgets import QAbstractItemView, QMenu, QTreeWidget, QTreeWidgetItem

from ..kit import tr
from ..presets import PRESETS, create

ID = Qt.ItemDataRole.UserRole


class HierarchyPanel(QTreeWidget):
    def __init__(self, doc):
        super().__init__()
        self.doc, self.busy, self.items = doc, False, {}
        self.setHeaderHidden(True)
        self.setSelectionMode(QAbstractItemView.SelectionMode.ExtendedSelection)
        self.setDragDropMode(QAbstractItemView.DragDropMode.InternalMove)
        self.setEditTriggers(QAbstractItemView.EditTrigger.EditKeyPressed)
        self.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        self.customContextMenuRequested.connect(self._menu)
        self.itemSelectionChanged.connect(self._picked)
        self.itemChanged.connect(self._renamed)
        doc.changed.connect(lambda section, _ids: section == "scene" and self.rebuild())
        doc.loaded.connect(self.rebuild)
        doc.selected.connect(lambda section: section == "scene" and self._show_selection())
        self.rebuild()

    def rebuild(self):
        self.busy = True
        closed = {i for i, item in self.items.items() if not item.isExpanded() and item.childCount()}
        scroll = self.verticalScrollBar().value()
        self.clear()
        self.items = {}
        ordered = self.doc.ordered("scene")
        for item_id, entity in ordered:
            item = QTreeWidgetItem([entity["name"]])
            item.setData(0, ID, item_id)
            item.setFlags(item.flags() | Qt.ItemFlag.ItemIsEditable)
            if not entity["active"]:
                font = item.font(0)
                font.setItalic(True)
                item.setFont(0, font)
            self.items[item_id] = item
        for item_id, entity in ordered:
            parent = self.items.get(entity["parent"], self.invisibleRootItem())
            parent.addChild(self.items[item_id])
        for item_id, item in self.items.items():
            item.setExpanded(item_id not in closed)
        self.verticalScrollBar().setValue(scroll)
        self.busy = False
        self._show_selection()

    def _show_selection(self):
        if self.busy:
            return
        self.busy = True
        self.clearSelection()
        for item_id in self.doc.selection["scene"]:
            if item_id in self.items:
                self.items[item_id].setSelected(True)
        self.busy = False

    def _picked(self):
        if not self.busy:
            self.busy = True
            self.doc.select("scene", [i.data(0, ID) for i in self.selectedItems()])
            self.busy = False

    def _renamed(self, item):
        if self.busy:
            return
        name = item.text(0).strip()
        item_id = item.data(0, ID)
        # после того как Qt закроет поле ввода: правка перестраивает дерево
        if name:
            QTimer.singleShot(0, lambda: item_id in self.doc.data["scene"] and self.doc.patch(
                tr("edit.rename"), "scene", item_id, ["name"], name))
        else:
            QTimer.singleShot(0, self.rebuild)

    def _menu(self, pos):
        menu = QMenu(self)
        picked = self.itemAt(pos)
        parent = picked.data(0, ID) if picked else None
        for preset in PRESETS:
            menu.addAction(str(tr(f"preset.{preset}")),
                           lambda p=preset: create(self.doc, p, parent))
        if picked:
            menu.addSeparator()
            menu.addAction(str(tr("edit.rename")), lambda: self.editItem(picked, 0))
            menu.addAction(str(tr("edit.duplicate")), lambda: self.doc.duplicate(
                tr("edit.duplicate"), "scene", self.doc.selection["scene"]))
            menu.addAction(str(tr("edit.delete")), lambda: self.doc.delete(
                tr("edit.delete"), "scene", self.doc.selection["scene"]))
        menu.exec(self.viewport().mapToGlobal(pos))

    # --- перетаскивание: сами меняем данные, дерево перестроится следом ----
    def dropEvent(self, event):
        target = self.itemAt(event.position().toPoint())
        where = self.dropIndicatorPosition()
        event.setDropAction(Qt.DropAction.IgnoreAction)   # иначе Qt ещё и удалит строки сам
        event.accept()
        place = {QAbstractItemView.DropIndicatorPosition.AboveItem: "above",
                 QAbstractItemView.DropIndicatorPosition.BelowItem: "below"}.get(where, "into")
        ids, target_id = list(self.doc.selection["scene"]), target.data(0, ID) if target else None
        QTimer.singleShot(0, lambda: self.move(ids, target_id, place))

    def move(self, ids, target, where):
        scene = self.doc.data["scene"]
        ids = [i for i, _ in self.doc.ordered("scene") if i in ids
               and not any(i in self.doc.descendants([o]) for o in ids if o != i)]
        if not ids or (target and target in self.doc.descendants(ids)):
            return      # объект нельзя положить в самого себя
        parent = target if where == "into" else scene[target]["parent"]
        siblings = [i for i, e in self.doc.ordered("scene") if e["parent"] == parent and i not in ids]
        index = len(siblings)
        if where != "into":
            index = siblings.index(target) + (where == "below")
        siblings[index:index] = ids
        changes = {}
        for order, item_id in enumerate(siblings):
            item = self.doc.copy("scene", item_id)
            item["order"] = order
            if item_id in ids:
                item["parent"] = parent
            changes[item_id] = item
        self.doc.edit(tr("edit.move"), "scene", changes)
