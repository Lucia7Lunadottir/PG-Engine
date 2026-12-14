"""
Окно выбора с поиском у длинного списка (её 14.12: «для типов нужен поиск»), как окно выбора типа в Unity:
сверху строка «Поиск», под ней строки списка. Печатаешь — остаются строки с этими буквами в любом месте.
Стрелки ↑↓ ходят по строкам, Enter или щелчок — выбрать, Escape — закрыть без выбора.

Открывает его SearchCombo (search_combo.py) вместо обычного выпадающего списка.
"""
from PyQt6.QtCore import QEvent, Qt, pyqtSignal
from PyQt6.QtWidgets import QFrame, QLineEdit, QListWidget, QVBoxLayout

from ..kit import tr

ROWS = 16                   # сколько строк видно без прокрутки


class SearchPopup(QFrame):
    """Строка поиска и список. chosen(текст) — что выбрали."""
    chosen = pyqtSignal(str)

    def __init__(self, parent, names, current):
        super().__init__(parent, Qt.WindowType.Popup)
        self.names = list(names)
        self.search = QLineEdit()
        self.search.setPlaceholderText(str(tr("search_popup.placeholder")))
        self.search.setClearButtonEnabled(True)
        self.list = QListWidget()
        layout = QVBoxLayout(self)
        layout.setContentsMargins(4, 4, 4, 4)
        layout.addWidget(self.search)
        layout.addWidget(self.list)
        self.search.textChanged.connect(self._filter)
        self.search.installEventFilter(self)            # ↑↓ и Enter из строки поиска — списку
        self.list.itemClicked.connect(lambda item: self._choose(item.text()))
        self._filter("")
        self._select(current)

    def show_under(self, widget):
        """Показать под полем, шириной не уже поля."""
        row = self.list.sizeHintForRow(0) if self.names else 20
        height = row * min(ROWS, max(len(self.names), 1)) + self.search.sizeHint().height() + 16
        self.resize(max(widget.width(), 260), height)
        self.move(widget.mapToGlobal(widget.rect().bottomLeft()))
        self.show()
        self.search.setFocus()

    def _filter(self, text):
        """Оставить строки, где есть напечатанное (без разницы, большие буквы или маленькие); первую — выделить."""
        wanted = text.strip().lower()
        self.list.clear()
        self.list.addItems([name for name in self.names if wanted in name.lower()])
        self.list.setCurrentRow(0)

    def _select(self, current):
        """Выделить то, что уже выбрано в поле, и прокрутить к нему."""
        found = self.list.findItems(current, Qt.MatchFlag.MatchExactly)
        if found:
            self.list.setCurrentItem(found[0])
            self.list.scrollToItem(found[0])

    def eventFilter(self, watched, event):
        """В строке поиска: ↑↓ двигают выделение в списке, Enter выбирает выделенное."""
        if watched is self.search and event.type() == QEvent.Type.KeyPress:
            key = event.key()
            if key in (Qt.Key.Key_Up, Qt.Key.Key_Down):
                step = -1 if key == Qt.Key.Key_Up else 1
                row = max(0, min(self.list.count() - 1, self.list.currentRow() + step))
                self.list.setCurrentRow(row)
                return True
            if key in (Qt.Key.Key_Return, Qt.Key.Key_Enter):
                item = self.list.currentItem()
                if item is not None:
                    self._choose(item.text())
                return True
        return super().eventFilter(watched, event)

    def _choose(self, text):
        self.chosen.emit(text)
        self.close()
