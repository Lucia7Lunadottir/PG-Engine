"""Выпадающий список с поиском: печатаешь — остаются строки, где есть эти буквы (в любом месте названия).
Стрелка открывает окно со строкой «Поиск» сверху (search_popup.py), а не простой список.
Для длинных списков: типы, шейдеры, клипы, файлы. Выбор — сигнал picked(номер строки), как activated у обычного списка."""
from PyQt6.QtCore import QSortFilterProxyModel, Qt, pyqtSignal
from PyQt6.QtWidgets import QComboBox, QCompleter

from .search_popup import SearchPopup


class SearchCombo(QComboBox):
    picked = pyqtSignal(int)

    def __init__(self):
        super().__init__()
        self.setEditable(True)
        self.setInsertPolicy(QComboBox.InsertPolicy.NoInsert)       # напечатанное не становится новой строкой
        self.setMaxVisibleItems(20)
        finder = QCompleter(self.model(), self)
        finder.setFilterMode(Qt.MatchFlag.MatchContains)
        finder.setCaseSensitivity(Qt.CaseSensitivity.CaseInsensitive)
        finder.setCompletionMode(QCompleter.CompletionMode.PopupCompletion)
        finder.activated[str].connect(self._found)
        self.setCompleter(finder)
        self.activated.connect(self.picked)
        self.lineEdit().editingFinished.connect(self._back)

    def showPopup(self):
        """Вместо простого списка — окно с поиском."""
        names = [self.itemText(index) for index in range(self.count())]
        self.popup = SearchPopup(self, names, self.currentText())
        self.popup.chosen.connect(self._found)
        self.popup.show_under(self)

    def _found(self, text):
        index = self.findText(text)
        if index >= 0:
            self.setCurrentIndex(index)
            self.picked.emit(index)

    def _back(self):
        """Напечатали то, чего нет, и ушли: в поле снова выбранное."""
        if self.findText(self.lineEdit().text()) < 0:
            self.lineEdit().setText(self.itemText(self.currentIndex()))
