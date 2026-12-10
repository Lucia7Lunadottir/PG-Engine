"""Средняя колонка «Управления»: действия, под ними назначения, у составных — их части (Up: W [Клавиатура]).
У каждого действия «＋» справа: обычное назначение, ось из двух кнопок, четыре кнопки, с модификаторами."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtGui import QFont
from PyQt6.QtWidgets import QHeaderView, QMenu, QToolButton, QTreeWidget, QTreeWidgetItem

from ...core.input import input_bindings as kinds
from ...kit import tr
from .picker import label

WHERE = Qt.ItemDataRole.UserRole        # (id действия, номер назначения или None, ключ части или None)


def path_title(path):
    """«W [Клавиатура]»; пусто — «<нет назначения>»."""
    return f"{label(path)} [{tr(kinds.device(path))}]" if path else str(tr("input.no_binding"))


def binding_title(binding):
    kind = kinds.kind_of(binding)
    if kind == kinds.PLAIN:
        return path_title(binding.get("path", ""))
    paths = [p for _, p in kinds.parts(binding)]
    if kind == kinds.VECTOR and paths == ["Key/W", "Key/S", "Key/A", "Key/D"]:
        return "WASD"
    if kind == kinds.VECTOR and paths == ["Key/Up", "Key/Down", "Key/Left", "Key/Right"]:
        return str(tr("input.arrows"))
    return str(tr(f"input.composite_{kind}"))


class ActionTree(QTreeWidget):
    chosen = pyqtSignal(object)         # (действие, назначение, часть)
    add_wanted = pyqtSignal(str, str)   # действие, вид назначения
    remove_wanted = pyqtSignal(object)

    def __init__(self):
        super().__init__()
        self.items = {}
        self.setHeaderHidden(True)
        self.setColumnCount(2)
        self.header().setStretchLastSection(False)
        self.header().setSectionResizeMode(0, QHeaderView.ResizeMode.Stretch)
        self.header().setSectionResizeMode(1, QHeaderView.ResizeMode.ResizeToContents)
        self.setIndentation(18)
        self.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        self.customContextMenuRequested.connect(self._menu)
        self.currentItemChanged.connect(lambda item, _old: item and self.chosen.emit(item.data(0, WHERE)))

    def show_actions(self, items, shown, current):
        """shown — id действий набора по порядку; current — что выделить."""
        self.items = items
        self.blockSignals(True)
        self.clear()
        bold = QFont(self.font())
        bold.setBold(True)
        for action_id in shown:
            top = self._row(None, items[action_id]["name"], (action_id, None, None), current)
            top.setFont(0, bold)
            self._plus(top, action_id)
            for number, binding in enumerate(items[action_id]["bindings"]):
                row = self._row(top, binding_title(binding), (action_id, number, None), current)
                kind = kinds.kind_of(binding)
                if kind != kinds.PLAIN:
                    for key, path in kinds.parts(binding):
                        self._row(row, f"{tr(kinds.part_title(kind, key))}: {path_title(path)}", (action_id, number, key), current)
                    row.setExpanded(True)
            top.setExpanded(True)
        self.blockSignals(False)

    def _row(self, parent, text, where, current):
        row = QTreeWidgetItem(self if parent is None else parent, [text])
        row.setData(0, WHERE, where)
        if where == current:
            self.setCurrentItem(row)
        return row

    def _plus(self, row, action_id):
        button = QToolButton()
        button.setText("＋")
        button.setAutoRaise(True)
        button.setToolTip(str(tr("input.bind")))
        button.clicked.connect(lambda _=False: self._add_menu(action_id, button))
        self.setItemWidget(row, 1, button)

    def kinds_for(self, action_id):
        """Какие назначения подходят действию: у Vector2 — четыре кнопки, у оси — две, у кнопки — модификаторы."""
        return kinds.FOR_TYPE[self.items[action_id]["type"]]

    def _add_menu(self, action_id, button):
        menu = QMenu(self)
        for kind in self.kinds_for(action_id):
            menu.addAction(str(tr(f"input.add_{kind}")), lambda k=kind: self.add_wanted.emit(action_id, k))
        menu.exec(button.mapToGlobal(button.rect().bottomLeft()))

    def _menu(self, at):
        item = self.itemAt(at)
        if item is None:
            return
        where = item.data(0, WHERE)
        menu = QMenu(self)
        if where[1] is None:
            add = menu.addMenu(str(tr("input.bind")))
            for kind in self.kinds_for(where[0]):
                add.addAction(str(tr(f"input.add_{kind}")), lambda k=kind: self.add_wanted.emit(where[0], k))
        if where[2] is None:
            menu.addAction(str(tr("edit.delete")), lambda: self.remove_wanted.emit(where))
        menu.exec(self.viewport().mapToGlobal(at))

