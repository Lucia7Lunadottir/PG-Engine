"""Наборы действий — первая колонка вкладки «Управление»."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QHBoxLayout, QInputDialog, QLabel, QListWidget, QToolButton, QVBoxLayout, QWidget

from ...core.input import input_model as model
from ...kit import call, tr


class MapList(QWidget):
    """Первая колонка: наборы действий (Игра, Меню…). Щелчок — показать набор, двойной — переименовать, ＋ — новый."""
    chosen = pyqtSignal(str)
    added = pyqtSignal(str)
    renamed = pyqtSignal(str, str)

    def __init__(self):
        super().__init__()
        column, head, self.list = QVBoxLayout(self), QHBoxLayout(), QListWidget()
        column.setContentsMargins(0, 0, 0, 0)
        title = QLabel()
        title.setObjectName("cardTitle")
        call(title.setText, tr("input.maps"))
        add = QToolButton()
        add.setText("＋")
        call(add.setToolTip, tr("input.map_add"))
        add.clicked.connect(lambda _=False: self._add())
        head.addWidget(title, 1)
        head.addWidget(add)
        column.addLayout(head)
        column.addWidget(self.list, 1)
        call(self.list.setToolTip, tr("input.map_hint"))
        self.list.itemClicked.connect(lambda item: self.chosen.emit(item.text()))
        self.list.itemDoubleClicked.connect(lambda _item: self._rename())

    def show_maps(self, names, current):
        self.list.blockSignals(True)
        self.list.clear()
        self.list.addItems(names)
        found = self.list.findItems(current, Qt.MatchFlag.MatchExactly)
        if found:
            self.list.setCurrentItem(found[0])
        self.list.blockSignals(False)

    def names(self):
        return [self.list.item(i).text() for i in range(self.list.count())]

    def _ask(self, key, text):
        """Имя набора или None: оно станет словом в C#."""
        name, ok = QInputDialog.getText(self, str(tr(key)), str(tr("input.bad_name")), text=text)
        return name if ok and model.valid_name(name, set(self.names())) else None

    def _add(self):
        if name := self._ask("input.map_add", "Menu"):
            self.added.emit(name)

    def _rename(self):
        if self.list.currentItem() and (name := self._ask("input.map_rename", self.list.currentItem().text())):
            self.renamed.emit(self.list.currentItem().text(), name)

