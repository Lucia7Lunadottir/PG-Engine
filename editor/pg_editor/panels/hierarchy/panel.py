"""Дерево объектов сцены с папками и поиском."""
from PyQt6 import sip
from PyQt6.QtCore import QItemSelectionModel, QSize, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QBrush, QColor, QDrag, QIcon, QMouseEvent, QPalette
from PyQt6.QtWidgets import (QAbstractItemView, QApplication, QHBoxLayout, QLineEdit, QMenu, QStyle, QStyledItemDelegate, QStyleOptionViewItem,
                             QToolButton, QTreeWidget,
                             QTreeWidgetItem, QVBoxLayout, QWidget)

from ... import commands
from ...core import presets, scene_ops
from ...core.mime import ENTITY, entity_ids
from ...kit import call, qt, tr
from ...widgets.create_menu import fill_create_menu
from ...widgets.component_icons import entity_icon
from ...widgets.icons import on_theme, set_icon
from .bones import BONE, BoneBranch

ID = Qt.ItemDataRole.UserRole
OFF = Qt.ItemDataRole.UserRole + 1          # объект не работает (выключен сам или его родитель)
LIT = 1500                          # мс: сколько светится объект, на который указали
Drop = QAbstractItemView.DropIndicatorPosition


OFF_ALPHA = .45                 # выключенный объект и всё внутри него — бледнее


class OffDelegate(QStyledItemDelegate):
    """Выключенный — бледный и когда выделен: цвет текста выделения не перекрывает бледность."""

    def paint(self, painter, option, index):
        if not index.data(OFF) or not option.state & QStyle.StateFlag.State_Selected:
            return super().paint(painter, option, index)
        own = QStyleOptionViewItem(option)
        self.initStyleOption(own, index)
        style = own.widget.style() if own.widget else QApplication.style()
        style.drawPrimitive(QStyle.PrimitiveElement.PE_PanelItemViewItem, own, painter, own.widget)     # фон выделения — как у всех
        own.state &= ~QStyle.StateFlag.State_Selected                                                  # текст и иконка — свои, бледные
        style.drawControl(QStyle.ControlElement.CE_ItemViewItem, own, painter, own.widget)


def working(scene, item_id):
    """Включён сам и все родители: только тогда объект есть в игре."""
    seen = set()
    while item_id in scene and item_id not in seen:
        seen.add(item_id)
        if not scene[item_id]["active"]:
            return False
        item_id = scene[item_id]["parent"]
    return True


class EntityTree(QTreeWidget):
    dropped = pyqtSignal(list, object, str)     # кого, на какой объект, куда именно

    def __init__(self):
        super().__init__()
        self.setItemDelegate(OffDelegate(self))
        self.setHeaderHidden(True)
        self.setSelectionMode(QAbstractItemView.SelectionMode.ExtendedSelection)
        self.setDragDropMode(QAbstractItemView.DragDropMode.InternalMove)
        self.setEditTriggers(QAbstractItemView.EditTrigger.EditKeyPressed)
        self.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        self.setExpandsOnDoubleClick(False)
        self.pressed_item = None

    def mimeData(self, items):
        data = super().mimeData(items)
        data.setData(ENTITY, ",".join(i.data(0, ID) for i in items).encode())
        return data

    def selectionCommand(self, index, event=None):
        """Нажали на невыделенный объект — выделим, только когда отпустят: иначе при перетаскивании в поле
        «Свойства» успели бы переключиться."""
        plain = event is not None and isinstance(event, QMouseEvent) and event.button() == Qt.MouseButton.LeftButton \
            and not event.modifiers() & (Qt.KeyboardModifier.ControlModifier | Qt.KeyboardModifier.ShiftModifier)
        if plain and event.type() == QMouseEvent.Type.MouseButtonPress and index.isValid():
            return QItemSelectionModel.SelectionFlag.NoUpdate
        if plain and event.type() == QMouseEvent.Type.MouseButtonRelease and index.isValid():
            return QItemSelectionModel.SelectionFlag.ClearAndSelect | QItemSelectionModel.SelectionFlag.Rows
        return super().selectionCommand(index, event)

    def mousePressEvent(self, event):
        self.pressed_item = self.itemAt(event.position().toPoint())
        super().mousePressEvent(event)

    def mouseReleaseEvent(self, event):
        item = self.itemAt(event.position().toPoint())
        super().mouseReleaseEvent(event)
        plain = event.button() == Qt.MouseButton.LeftButton and not event.modifiers()
        alive = item is not None and not sip.isdeleted(item)          # выделение могло перестроить дерево: строки той уже нет
        if plain and alive and item is self.pressed_item and self.selectedItems() != [item]:
            self.setCurrentItem(item, 0, QItemSelectionModel.SelectionFlag.ClearAndSelect | QItemSelectionModel.SelectionFlag.Rows)

    def startDrag(self, _actions):
        items = self.selectedItems()
        if self.pressed_item is not None and self.pressed_item not in items:
            items = [self.pressed_item]
        drag = QDrag(self)
        drag.setMimeData(self.mimeData(items))
        drag.exec(Qt.DropAction.CopyAction | Qt.DropAction.MoveAction, Qt.DropAction.MoveAction)

    def supportedDropActions(self):
        return Qt.DropAction.MoveAction | Qt.DropAction.CopyAction

    def dropEvent(self, event):
        target = self.itemAt(event.position().toPoint())
        place = {Drop.AboveItem: "above", Drop.BelowItem: "below"}.get(self.dropIndicatorPosition(), "into")
        event.setDropAction(Qt.DropAction.IgnoreAction)     # иначе Qt ещё и удалит строки сам
        event.accept()
        ids = entity_ids(event.mimeData()) if event.mimeData().hasFormat(ENTITY) else []
        self.dropped.emit(ids, target.data(0, ID) if target else None, place if target else "into")


class HierarchyPanel(QWidget):
    command = pyqtSignal(object)
    focus_requested = pyqtSignal()
    prefab_requested = pyqtSignal()
    bone_chosen = pyqtSignal(str)               # кость в ветке «Скелет»; "" — выбрали объект

    def __init__(self, doc):
        super().__init__()
        self.doc, self.busy, self.items, self.closed, self.bones = doc, False, {}, set(), BoneBranch()
        self.tree, self.search = EntityTree(), QLineEdit()
        self._layout()
        self.search.textChanged.connect(self._filter)
        self.tree.customContextMenuRequested.connect(self._menu)
        self.tree.itemSelectionChanged.connect(self._picked)
        self.tree.itemChanged.connect(self._renamed)
        self.tree.itemDoubleClicked.connect(lambda _item: self.focus_requested.emit())
        self.tree.dropped.connect(self._dropped)
        doc.changed.connect(lambda section, _ids: section == "scene" and self.refresh())
        doc.selected.connect(lambda section: section == "scene" and self._show_selection())
        doc.loaded.connect(self.rebuild)
        on_theme(self, lambda me: me.rebuild())
        self.rebuild()

    def _layout(self):
        self.search.setClearButtonEnabled(True)
        call(self.search.setPlaceholderText, tr("hierarchy.search"))
        self.tree.setIndentation(16)
        self.tree.setIconSize(QSize(16, 16))
        folder = QToolButton()
        set_icon(folder, "new_folder")
        call(folder.setToolTip, tr("folder.new"))
        folder.clicked.connect(lambda: self.command.emit(commands.ORGANIZE[0]))
        row = QHBoxLayout()
        row.setContentsMargins(8, 6, 8, 6)
        row.addWidget(self.search)
        row.addWidget(folder)
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.addLayout(row)
        column.addWidget(self.tree)

    # --- данные -> дерево -----------------------------------------------------
    def refresh(self):
        """Перетаскивание меняет сцену десятки раз в секунду, а дерево при этом то же."""
        shape = self._shape()
        if shape != self.shape:
            self.rebuild()

    def _shape(self):
        return [(i, e["name"], e["parent"], e["active"], e["folder"], "source" in e, tuple(e["components"])) for i, e in self.doc.ordered("scene")]

    def rebuild(self):
        self.busy, self.shape = True, self._shape()
        self.closed = {i for i, item in self.items.items() if item.childCount() and not item.isExpanded()}
        scroll = self.tree.verticalScrollBar().value()
        self.bones.remember()
        self.tree.clear()
        ordered = self.doc.ordered("scene")
        scene = self.doc.data["scene"]
        self.items = {item_id: self._make_item(item_id, entity, working(scene, item_id)) for item_id, entity in ordered}
        for item_id, entity in ordered:
            self.items.get(entity["parent"], self.tree.invisibleRootItem()).addChild(self.items[item_id])
        for item_id, item in self.items.items():
            item.setExpanded(item_id not in self.closed)
        self.bones.attach(self.items)
        self._filter(self.search.text())
        self.tree.verticalScrollBar().setValue(scroll)
        self.busy = False
        self._show_selection()

    def _make_item(self, item_id, entity, on=True):
        """on — объект работает: включён сам и все, в ком он лежит. Нет — серый вместе с иконкой."""
        item = QTreeWidgetItem([entity["name"]])
        item.setData(0, ID, item_id)
        item.setFlags(item.flags() | Qt.ItemFlag.ItemIsEditable)
        font = item.font(0)
        font.setBold(entity["folder"])
        item.setFont(0, font)
        color = qt.text_color("accent") if "source" in entity else None      # копия префаба
        icon = entity_icon(entity)
        item.setData(0, OFF, not on)
        if not on:
            color = QColor(color or self.tree.palette().color(QPalette.ColorRole.Text))
            color.setAlphaF(OFF_ALPHA)
            icon = QIcon(icon.pixmap(QSize(16, 16), QIcon.Mode.Disabled))
        if color is not None:
            item.setForeground(0, color)
        item.setIcon(0, icon)
        return item

    def _filter(self, text):
        """Показать подходящие и всех их родителей."""
        text, shown = text.strip().casefold(), set()
        for item in self.items.values():
            if text in item.text(0).casefold():
                while item is not None:
                    shown.add(item.data(0, ID))
                    item = item.parent()
        for item_id, item in self.items.items():
            item.setHidden(bool(text) and item_id not in shown)

    def _show_selection(self):
        if self.busy:
            return
        self.busy = True
        self.tree.clearSelection()
        for item_id in self.doc.selection["scene"]:
            if item_id in self.items:
                self.items[item_id].setSelected(True)
        self.bones.select()
        self.busy = False
        self._reveal()

    def show_bones(self, entity, bones, chosen):
        """Скелет выделенной модели (от движка). Дерево перестраивается, только если сменились кости, а не их поза."""
        names = [(b["name"], b.get("parent")) for b in bones]
        same = (entity, names) == (self.bones.entity, [(b["name"], b.get("parent")) for b in self.bones.bones])
        self.bones.show(entity, bones, chosen)
        self.rebuild() if not same else self._show_selection()

    def _reveal(self):
        """Выделили в сцене — в дереве раскрыть папки и прокрутить к объекту."""
        chosen = [i for i in self.doc.selection["scene"] if i in self.items]
        if chosen:
            self._scroll_to(self.items[chosen[-1]])

    def _scroll_to(self, item):
        parent = item.parent()
        while parent is not None:
            parent.setExpanded(True)
            parent = parent.parent()
        self.tree.scrollToItem(item)

    def point(self, item_id):
        """Подсветить объект на миг, не выделяя его."""
        if item_id not in self.items:
            return
        self.search.clear()
        self._scroll_to(self.items[item_id])
        self._light(item_id, qt.theme_color("accent", 120))
        QTimer.singleShot(LIT, lambda: self._light(item_id, None))

    def _light(self, item_id, color):
        if item_id in self.items:                # дерево могли перестроить
            self.tree.blockSignals(True)         # иначе дерево решит, что объект переименовали
            self.items[item_id].setBackground(0, color if color else QBrush())
            self.tree.blockSignals(False)
            self.tree.viewport().update()

    # --- действия человека -> данные ---------------------------------------------
    def _picked(self):
        if not self.busy:
            self.busy = True
            chosen = self.tree.selectedItems()
            bone = next((i.data(0, BONE) for i in chosen if i.data(0, BONE)), "")
            ids = [self.bones.entity] if bone else [i.data(0, ID) for i in chosen if i.data(0, ID)]
            self.doc.select("scene", ids)
            self.busy = False
            self.bone_chosen.emit(bone)

    def _renamed(self, item):
        if not self.busy:
            item_id, name = item.data(0, ID), item.text(0).strip()
            # чуть позже, когда Qt закроет поле ввода: правка перестраивает дерево
            QTimer.singleShot(0, lambda: self._rename(item_id, name))

    def _rename(self, item_id, name):
        if name and item_id in self.doc.data["scene"]:
            self.doc.patch("edit.rename", "scene", item_id, ["name"], name)
        self.rebuild()

    def _dropped(self, ids, target, place):
        ids = [i for i in ids if i in self.doc.data["scene"]]
        QTimer.singleShot(0, lambda: scene_ops.reparent(self.doc, ids, target, place))

    def _menu(self, pos):
        menu, picked = QMenu(self), self.tree.itemAt(pos)
        parent = picked.data(0, ID) if picked else None
        create = menu.addMenu(str(tr("menu.create")))
        keep = fill_create_menu(create, lambda p: presets.create(self.doc, p, parent))      # noqa: F841 — живёт до закрытия
        if picked:
            menu.addAction(str(tr("prefab.create")), self.prefab_requested.emit)
            menu.addAction(str(tr("edit.rename")), lambda: self.tree.editItem(picked, 0))
        for command in commands.ORGANIZE + commands.PREFAB + commands.EDIT:
            if picked or not command.needs_selection:
                menu.addAction(str(tr(command.key)), lambda c=command: self.command.emit(c))
        menu.exec(self.tree.viewport().mapToGlobal(pos))
