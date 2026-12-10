"""Сцены сборки: галочкой — какие едут, перетаскиванием — порядок. С верхней игра начинается."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QAbstractItemView, QListWidget, QListWidgetItem

from ...kit import tr
from ...widgets.framed import framed

SCENE = Qt.ItemDataRole.UserRole


class SceneList(QListWidget):
    edited = pyqtSignal()

    def __init__(self):
        super().__init__()
        framed(self)
        self.setDragDropMode(QAbstractItemView.DragDropMode.InternalMove)
        self.setMinimumHeight(120)
        self.itemChanged.connect(lambda _item: self._changed())
        self.model().rowsMoved.connect(lambda *_: self._changed())

    def show_scenes(self, chosen, known):
        self.blockSignals(True)
        self.clear()
        for name in [*chosen, *(n for n in known if n not in chosen)]:
            item = QListWidgetItem(name)
            item.setData(SCENE, name)
            item.setFlags(item.flags() | Qt.ItemFlag.ItemIsUserCheckable)
            item.setCheckState(Qt.CheckState.Checked if name in chosen else Qt.CheckState.Unchecked)
            self.addItem(item)
        self._mark()
        self.blockSignals(False)

    def chosen(self):
        items = (self.item(i) for i in range(self.count()))
        return [i.data(SCENE) for i in items if i.checkState() == Qt.CheckState.Checked]

    def _mark(self):
        first = next(iter(self.chosen()), None)
        for i in range(self.count()):
            name = self.item(i).data(SCENE)
            self.item(i).setText(f"{name}   ← {tr('build.first')}" if name == first else name)

    def _changed(self):
        self.blockSignals(True)
        self._mark()
        self.blockSignals(False)
        self.edited.emit()
