"""Справа от таблицы: выбранный ключ на всех языках, с переносами строк."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QLabel, QPlainTextEdit, QScrollArea, QVBoxLayout, QWidget

LINES = 78


class RowEditor(QScrollArea):
    edited = pyqtSignal(int, str)           # столбец, новый текст

    def __init__(self):
        super().__init__()
        self.setWidgetResizable(True)
        self.setMinimumWidth(260)
        self.boxes = []
        self.languages = None

    def show_row(self, languages, row):
        """row — (ключ, переводы…) или None."""
        wanted = [row[0] if row else "", *(languages if row else ())]
        if wanted != self.languages:
            self.languages = wanted
            self._build(wanted)
        for box, value in zip(self.boxes, row[1:] if row else ()):
            if box.toPlainText() != value:
                box.blockSignals(True)
                box.setPlainText(value)
                box.blockSignals(False)

    def _build(self, names):
        page = QWidget()
        self.boxes = []
        column = QVBoxLayout(page)
        column.setContentsMargins(14, 10, 14, 10)
        column.setSpacing(6)
        title = QLabel(names[0])
        title.setObjectName("title")
        title.setWordWrap(True)
        column.addWidget(title)
        for n, name in enumerate(names[1:], 1):
            box = QPlainTextEdit()
            box.setObjectName("words")
            box.setFixedHeight(LINES)
            box.setTabChangesFocus(True)
            box.textChanged.connect(lambda b=box, at=n: self.edited.emit(at, b.toPlainText()))
            column.addSpacing(8)
            column.addWidget(QLabel(name))
            column.addWidget(box)
            self.boxes.append(box)
        column.addStretch()
        self.setWidget(page)
