"""Список профилей сборки слева: добавить, убрать, переименовать."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QAbstractItemView, QHBoxLayout, QListWidget, QListWidgetItem, QPushButton, QVBoxLayout, QWidget

from ...widgets.framed import framed

from ...kit import call, tr


class ProfileList(QWidget):
    chosen = pyqtSignal(int)
    added = pyqtSignal()                # копия выбранного
    removed = pyqtSignal()
    renamed = pyqtSignal(int, str)

    def __init__(self):
        super().__init__()
        self.list = framed(QListWidget())
        self.add = QPushButton()
        self.remove = QPushButton()
        self.list.setEditTriggers(QAbstractItemView.EditTrigger.DoubleClicked | QAbstractItemView.EditTrigger.EditKeyPressed)
        self.list.currentRowChanged.connect(lambda row: row >= 0 and self.chosen.emit(row))
        self.list.itemChanged.connect(lambda item: self.renamed.emit(self.list.row(item), item.text().strip()))
        for button, key in ((self.add, "build.profile_add"), (self.remove, "build.profile_remove")):
            call(button.setText, tr(key))
        self.add.clicked.connect(lambda: self.added.emit())
        self.remove.clicked.connect(lambda: self.removed.emit())
        column = QVBoxLayout(self)
        row = QHBoxLayout()
        column.setContentsMargins(0, 0, 0, 0)
        column.addWidget(self.list, 1)
        row.addWidget(self.add)
        row.addWidget(self.remove)
        column.addLayout(row)

    def show_profiles(self, titles, active):
        self.list.blockSignals(True)
        self.list.clear()
        for title in titles:
            item = QListWidgetItem(title)
            item.setFlags(item.flags() | Qt.ItemFlag.ItemIsEditable)
            self.list.addItem(item)
        self.list.setCurrentRow(active)
        self.list.blockSignals(False)
        self.remove.setEnabled(len(titles) > 1)

    def edit(self, row):
        self.list.editItem(self.list.item(row))
