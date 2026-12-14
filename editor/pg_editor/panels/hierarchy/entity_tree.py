"""Дерево «Иерархии»: строки объектов, бледные выключенные, выделение по отпусканию, перетаскивание.

Что показывать и что делать по щелчку — panel.py (HierarchyPanel); здесь только само дерево.
"""
from PyQt6 import sip
from PyQt6.QtCore import QItemSelectionModel, Qt, pyqtSignal
from PyQt6.QtGui import QDrag, QMouseEvent
from PyQt6.QtWidgets import QAbstractItemView, QApplication, QStyle, QStyledItemDelegate, QStyleOptionViewItem, QTreeWidget

from ...core.mime import ENTITY, entity_ids

ID = Qt.ItemDataRole.UserRole
OFF = Qt.ItemDataRole.UserRole + 1          # объект не работает (выключен сам или его родитель)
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
    """
    Само дерево «Иерархии». QTreeWidget — дерево строк (как TreeView). Свои у него: выделение по отпусканию
    кнопки (чтобы перетаскивание не переключало «Свойства»), перетаскивание объектов — сигналом dropped,
    а не силами Qt (порядок и родителей меняет документ, с Ctrl+Z).
    """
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
        """Что уносит перетаскивание: id объектов (их понимают «Проект» — префаб — и поля-ссылки)."""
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
        """Запомнить, на какой строке нажали (выделим её, когда отпустят)."""
        self.pressed_item = self.itemAt(event.position().toPoint())
        super().mousePressEvent(event)

    def mouseReleaseEvent(self, event):
        """Отпустили на той же строке без Ctrl и Shift — выделить только её."""
        item = self.itemAt(event.position().toPoint())
        super().mouseReleaseEvent(event)
        plain = event.button() == Qt.MouseButton.LeftButton and not event.modifiers()
        alive = item is not None and not sip.isdeleted(item)          # выделение могло перестроить дерево: строки той уже нет
        if plain and alive and item is self.pressed_item and self.selectedItems() != [item]:
            self.setCurrentItem(item, 0, QItemSelectionModel.SelectionFlag.ClearAndSelect | QItemSelectionModel.SelectionFlag.Rows)

    def startDrag(self, _actions):
        """Начали тащить: выделенные, а если тащат невыделенную строку — только её."""
        items = self.selectedItems()
        if self.pressed_item is not None and self.pressed_item not in items:
            items = [self.pressed_item]
        drag = QDrag(self)
        drag.setMimeData(self.mimeData(items))
        drag.exec(Qt.DropAction.CopyAction | Qt.DropAction.MoveAction, Qt.DropAction.MoveAction)

    def supportedDropActions(self):
        """Внутри дерева — перенос, в другие окна — копия (объект остаётся в сцене)."""
        return Qt.DropAction.MoveAction | Qt.DropAction.CopyAction

    def dropEvent(self, event):
        """Бросили: на объект (into), выше или ниже его. Сами строки не двигаем — говорим панели, она правит документ."""
        target = self.itemAt(event.position().toPoint())
        place = {Drop.AboveItem: "above", Drop.BelowItem: "below"}.get(self.dropIndicatorPosition(), "into")
        event.setDropAction(Qt.DropAction.IgnoreAction)     # иначе Qt ещё и удалит строки сам
        event.accept()
        ids = entity_ids(event.mimeData()) if event.mimeData().hasFormat(ENTITY) else []
        self.dropped.emit(ids, target.data(0, ID) if target else None, place if target else "into")
