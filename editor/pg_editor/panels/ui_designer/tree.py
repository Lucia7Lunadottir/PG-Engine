"""Список элементов интерфейса: кто в ком лежит. Перетащить — вложить, галочка — видно или нет."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QAbstractItemView, QMenu, QTreeWidget, QTreeWidgetItem

from ...core import ui_layout, ui_ops
from ...kit import tr

ID = Qt.ItemDataRole.UserRole
Drop = QAbstractItemView.DropIndicatorPosition


class UiTree(QTreeWidget):
    touched = pyqtSignal()

    def __init__(self, view):
        super().__init__()
        self.view, self.doc, self.busy, self.rows, self.shape, self.closed = view, view.doc, False, {}, None, set()
        self.setHeaderHidden(True)
        self.setIndentation(16)
        self.setSelectionMode(QAbstractItemView.SelectionMode.ExtendedSelection)
        self.setEditTriggers(QAbstractItemView.EditTrigger.DoubleClicked | QAbstractItemView.EditTrigger.EditKeyPressed)
        self.setDragDropMode(QAbstractItemView.DragDropMode.InternalMove)
        self.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        self.customContextMenuRequested.connect(self._menu)
        self.itemSelectionChanged.connect(self._picked)
        self.itemChanged.connect(self._edited)
        self.itemCollapsed.connect(lambda row: self.closed.add(row.data(0, ID)))
        self.itemExpanded.connect(lambda row: self.closed.discard(row.data(0, ID)))
        self.doc.changed.connect(lambda section, _ids: section == "ui" and self.refresh())
        self.doc.selected.connect(lambda section: section == "ui" and self._show_selection())
        self.doc.loaded.connect(self.refresh)
        self.refresh()

    # --- данные -> список -----------------------------------------------------------
    def refresh(self):
        items = self.doc.data["ui"]
        shape = [(i, items[i]["name"], items[i].get("parent"), items[i].get("active", True)) for i in ui_layout.walk(items)]
        if shape == self.shape:
            return
        self.busy, self.shape, self.rows = True, shape, {}
        self.clear()
        for item_id, name, parent, active in shape:
            row = self.rows[item_id] = QTreeWidgetItem(self.rows.get(parent, self), [name])
            row.setData(0, ID, item_id)
            row.setFlags(row.flags() | Qt.ItemFlag.ItemIsEditable)
            row.setCheckState(0, Qt.CheckState.Checked if active else Qt.CheckState.Unchecked)
        for item_id, row in self.rows.items():
            row.setExpanded(item_id not in self.closed)
        self.busy = False
        self._show_selection()

    def _show_selection(self):
        self.busy = True
        chosen = self.doc.selection["ui"]
        for item_id, row in self.rows.items():
            row.setSelected(item_id in chosen)
        if chosen and chosen[-1] in self.rows:
            self.scrollToItem(self.rows[chosen[-1]])
        self.busy = False

    # --- список -> данные -------------------------------------------------------------
    def _picked(self):
        if not self.busy:
            self.doc.select("ui", [row.data(0, ID) for row in self.selectedItems()])
            self.touched.emit()

    def _edited(self, row):
        if self.busy:
            return
        item_id, active = row.data(0, ID), row.checkState(0) == Qt.CheckState.Checked
        old = self.doc.data["ui"][item_id]
        self.doc.edit("edit.rename", "ui", {item_id: {**old, "name": row.text(0).strip() or old["name"], "active": active}})

    def dropEvent(self, event):
        row = self.itemAt(event.position().toPoint())
        place = {Drop.AboveItem: "above", Drop.BelowItem: "below"}.get(self.dropIndicatorPosition(), "into")
        ids = [r.data(0, ID) for r in self.selectedItems()]
        event.setDropAction(Qt.DropAction.IgnoreAction)     # иначе Qt ещё и переставит строки сам
        event.accept()
        self.move(ids, row.data(0, ID) if row else None, place)

    def move(self, ids, target, place="into"):
        """Вложить ids в target или поставить рядом с ним. target None — в корень, в конец."""
        items = self.doc.data["ui"]
        inside = {j for i in ids for j in ui_layout.below(items, i)}
        ids = [i for i in ui_layout.walk(items) if i in ids and i not in inside]
        if not ids or target in ids or target in inside:
            return
        line = [i for i in ui_layout.walk(items) if i not in ids]
        if target is None:
            parent, at = None, len(line)
        elif place == "into":
            parent, at = target, len(line)
        else:
            parent = items[target].get("parent")
            at = line.index(target) + (place == "below")
        ui_ops.move_into(self.doc, ids, parent, self.view.rects, self.view.screen_size, line[:at] + ids + line[at:])

    def _menu(self, at):
        menu, ids = QMenu(self), list(self.doc.selection["ui"])
        if not ids:
            return
        menu.addAction(str(tr("ui.wrap")), self.view.wrap)
        menu.addAction(str(tr("ui.toggle")), lambda: ui_ops.toggle(self.doc, ids))
        menu.addSeparator()
        menu.addAction(str(tr("edit.duplicate")), lambda: self.doc.duplicate("edit.duplicate", "ui", ids))
        menu.addAction(str(tr("edit.delete")), lambda: self.doc.delete("edit.delete", "ui", ids))
        menu.exec(self.viewport().mapToGlobal(at))
