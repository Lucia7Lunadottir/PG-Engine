"""Поле «ключ перевода»: выбрать в поиске, под ним — сам перевод."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QDialog, QHBoxLayout, QLabel, QLineEdit, QListWidget, QListWidgetItem, QPushButton, QVBoxLayout, QWidget

from ..core import schema, texts
from ..kit import call, tr

SHOWN = 300
ROLE = Qt.ItemDataRole.UserRole


class KeyPicker(QDialog):
    chosen = pyqtSignal(str)
    create = pyqtSignal(str)

    def __init__(self, parent, words, current):
        super().__init__(parent)
        self.words = words
        self.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        call(self.setWindowTitle, tr("texts.pick"))
        self.resize(520, 480)
        self.search = QLineEdit()
        self.list = QListWidget()
        call(self.search.setPlaceholderText, tr("texts.search"))
        self.search.setClearButtonEnabled(True)
        self.search.textChanged.connect(lambda _t: self._fill(""))
        self.search.returnPressed.connect(lambda: self._choose(self.list.currentItem()))
        self.list.setSpacing(2)
        self.list.itemActivated.connect(self._choose)
        column = QVBoxLayout(self)
        column.addWidget(self.search)
        column.addWidget(self.list, 1)
        self._fill(current)
        self.search.setFocus()

    def _fill(self, current):
        wanted = self.search.text().strip().lower()
        text = self.search.text().strip()
        self.list.clear()
        found = [(key, value) for key, value in self.words.items() if wanted in key.lower() or wanted in value.lower()]
        for key, value in found[:SHOWN]:
            item = QListWidgetItem(f"{key}\n{value[:90]}".replace("\n", "\n    ", 1))
            item.setData(ROLE, (key, False))
            self.list.addItem(item)
            if key == current:
                self.list.setCurrentItem(item)
        if text and text not in self.words:
            item = QListWidgetItem(f"＋ {tr('texts.create')} «{text}»")
            item.setData(ROLE, (text, True))
            self.list.addItem(item)
        if not self.list.currentItem():
            self.list.setCurrentRow(0)

    def _choose(self, item):
        if item:
            key, new = item.data(ROLE)
            self.accept()
            if new:
                self.create.emit(key)
            self.chosen.emit(key)


class TextKeyEditor(QWidget):
    edited = pyqtSignal(object)

    def __init__(self, field):
        super().__init__()
        self.field = field
        self.context = None
        self.value = ""
        self.picker = None
        self.button = QPushButton()
        self.about = QLabel()
        self.button.setObjectName("reference")
        self.button.clicked.connect(lambda _=False: self.pick())
        self.about.setObjectName("hint")
        self.about.setWordWrap(True)
        row = QHBoxLayout()
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        row.addWidget(self.button, 1)
        column.addLayout(row)
        column.addWidget(self.about)

    def attach(self, context):
        self.context = context

    def label(self):
        return QLabel(schema.label(self.field.name))

    def _words(self):
        tables = self.context.doc.data["texts"] if self.context else {}
        return {row[0]: "" for table in tables.values() for row in table["rows"]} | texts.words(tables, self.context.doc.language if self.context else "")

    def set_value(self, value):
        self.value = value
        words = self._words()
        self.button.setText(value or str(tr("texts.pick")))
        self.about.setText(words.get(value, "") or str(tr("texts.lost" if value not in words else "texts.untranslated")) if value else "")
        self.about.setVisible(bool(value))

    def pick(self):
        if self.context:
            self.picker = KeyPicker(self.window(), self._words(), self.value)
            self.picker.create.connect(lambda key: getattr(self.context, "create_text", lambda _k: None)(key))
            self.picker.chosen.connect(self.edited.emit)
            self.picker.show()
