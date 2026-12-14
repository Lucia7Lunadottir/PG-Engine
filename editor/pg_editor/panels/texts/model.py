"""Строки таблицы переводов: поиск, фильтр, правка на месте."""
from PyQt6.QtCore import QAbstractTableModel, Qt
from PyQt6.QtGui import QColor

from ...core import texts
from ...kit import tr

ALL = "all"
MISSING = "missing"
REPEATED = "repeated"
UNTRANSLATED = QColor(255, 150, 30, 55)
TWICE = QColor(240, 80, 80, 90)


class TextsModel(QAbstractTableModel):
    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.file = ""
        self.filter = ALL
        self.search = ""
        self.shown = []
        self.twice = set()

    @property
    def tables(self):
        return self.doc.data["texts"]

    @property
    def table(self):
        return self.tables.get(self.file) or texts.empty(())

    def refresh(self):
        self.beginResetModel()
        self.twice = texts.repeated(self.tables)
        wanted = self.search.lower()
        self.shown = [n for n, row in enumerate(self.table["rows"]) if self._fits(row) and (not wanted or any(wanted in v.lower() for v in row))]
        self.endResetModel()

    def _fits(self, row):
        return self.filter == ALL or self.filter == MISSING and not all(row[1:]) or self.filter == REPEATED and row[0] in self.twice

    # --- для Qt ------------------------------------------------------------------------
    def rowCount(self, parent=None):
        return 0 if parent and parent.isValid() else len(self.shown)

    def columnCount(self, parent=None):
        return 0 if parent and parent.isValid() else len(self.table["languages"]) + 1

    def headerData(self, section, orientation, role=Qt.ItemDataRole.DisplayRole):
        if role != Qt.ItemDataRole.DisplayRole or orientation != Qt.Orientation.Horizontal:
            return None
        return str(tr("texts.key")) if section == 0 else self.table["languages"][section - 1]

    def data(self, index, role=Qt.ItemDataRole.DisplayRole):
        row = self.table["rows"][self.shown[index.row()]]
        value = row[index.column()]
        if role == Qt.ItemDataRole.DisplayRole:
            return value.replace("\n", " ⏎ ")
        if role == Qt.ItemDataRole.EditRole:
            return value
        if role == Qt.ItemDataRole.BackgroundRole:
            return UNTRANSLATED if not value else TWICE if index.column() == 0 and value in self.twice else None
        return None

    def flags(self, index):
        usual = super().flags(index)
        # в строке с переносами Enter закончил бы правку: длинное правят справа
        return usual if "\n" in self.table["rows"][self.shown[index.row()]][index.column()] else usual | Qt.ItemFlag.ItemIsEditable

    def setData(self, index, value, role=Qt.ItemDataRole.EditRole):
        return role == Qt.ItemDataRole.EditRole and self.put(self.shown[index.row()], index.column(), value)

    def put(self, row, column, value, merge=None):
        value = value.strip() if column == 0 else value
        if column == 0 and not value or value == self.table["rows"][row][column]:
            return False
        self.doc.edit("texts.change", "texts", {self.file: texts.with_cell(self.table, row, column, value)}, merge=merge)
        return True
