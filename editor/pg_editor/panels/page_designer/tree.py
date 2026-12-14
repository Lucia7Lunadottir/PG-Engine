"""Список элементов страницы. Перетащить — вложить или переставить."""
from PyQt6.QtCore import QEvent, Qt
from PyQt6.QtWidgets import QAbstractItemView, QMenu, QTreeWidget, QTreeWidgetItem

from ...core import html_edit
from ...kit import tr

INDEX = Qt.ItemDataRole.UserRole
Drop = QAbstractItemView.DropIndicatorPosition
LONG = 24


def title(element):
    """Как назвать элемент в списке: имя, класс, надпись."""
    name = element["id"] and f"#{element['id']}" or "".join(f".{c}" for c in element["classes"] if not c.startswith("pg-"))
    text = element["text"][:LONG] + ("…" if len(element["text"]) > LONG else "")
    if html_edit.is_words(element["source"]):
        return f"«{text}»"
    return "  ".join(part for part in (element["tag"] + name, f"«{text}»" if text else "") if part)


class PageTree(QTreeWidget):
    def __init__(self, model):
        super().__init__()
        self.model_ = model
        self.busy = False
        self.rows = {}
        self.setHeaderHidden(True)
        self.setIndentation(16)
        self.setDragDropMode(QAbstractItemView.DragDropMode.InternalMove)
        self.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        self.customContextMenuRequested.connect(self._menu)
        self.itemSelectionChanged.connect(self._picked)
        model.shown.connect(self.refresh)
        model.picked.connect(self._show_selection)

    def refresh(self):
        self.busy = True
        closed = {self.model_path(row) for row in self.rows.values() if not row.isExpanded() and row.childCount()}
        self.clear()
        self.rows = {}
        for i, e in enumerate(self.model_.elements):
            if i == 0 or e["source"][0] < 0:
                continue
            parent = e["parent"]
            while parent > 0 and parent not in self.rows:
                parent = self.model_.elements[parent]["parent"]
            row = self.rows[i] = QTreeWidgetItem(self.rows.get(parent, self), [title(e)])
            row.setData(0, INDEX, i)
            if e["hidden"]:
                row.setDisabled(False)
                row.setForeground(0, self.palette().placeholderText())
        for row in self.rows.values():
            row.setExpanded(self.model_path(row) not in closed)
        self.busy = False
        self._show_selection()

    @staticmethod
    def model_path(row):
        path = []
        while row:
            parent = row.parent()
            path.append(parent.indexOfChild(row) if parent else row.treeWidget().indexOfTopLevelItem(row))
            row = parent
        return tuple(path)

    def _show_selection(self):
        self.busy = True
        self.clearSelection()
        row = self.rows.get(self.model_.selected)
        if row:
            row.setSelected(True)
            self.scrollToItem(row)
        self.busy = False

    def _picked(self):
        chosen = self.selectedItems()
        if not self.busy and chosen:
            self.model_.select(chosen[0].data(0, INDEX))

    def dropEvent(self, event):
        row = self.itemAt(event.position().toPoint())
        chosen = self.selectedItems()
        place = {Drop.AboveItem: "above", Drop.BelowItem: "below"}.get(self.dropIndicatorPosition(), "into")
        event.setDropAction(Qt.DropAction.IgnoreAction)
        event.accept()
        if chosen:
            self.model_.move(chosen[0].data(0, INDEX), row.data(0, INDEX) if row else 0, place)

    def event(self, e):
        if e.type() == QEvent.Type.ShortcutOverride and e.key() == Qt.Key.Key_Delete:
            e.accept()
            return True
        return super().event(e)

    def keyPressEvent(self, e):
        if e.key() == Qt.Key.Key_Delete:
            return self.model_.remove()
        super().keyPressEvent(e)

    def _menu(self, at):
        if not self.model_.element:
            return
        menu = QMenu(self)
        menu.addAction(str(tr("ui.wrap")), self.model_.wrap)
        menu.addAction(str(tr("edit.duplicate")), self.model_.duplicate)
        menu.addAction(str(tr("edit.delete")), self.model_.remove)
        menu.exec(self.viewport().mapToGlobal(at))
