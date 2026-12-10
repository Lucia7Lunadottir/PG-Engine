"""Список с «＋» справа, как Interactions и Processors: у каждого пункта свои числа и ✕. Сам ничего не хранит —
показывает, что дали, и говорит, что человек сделал."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QFormLayout, QFrame, QHBoxLayout, QLabel, QMenu, QToolButton, QVBoxLayout, QWidget

from ...kit import call, tr
from ...widgets.number_box import FloatBox


class StackList(QWidget):
    added = pyqtSignal(str)             # имя пункта из меню «＋»
    removed = pyqtSignal(str)
    changed = pyqtSignal(str, object)   # ключ в записи, новое значение

    def __init__(self, title, choices, prefix):
        """choices — что можно добавить; prefix — начало ключей перевода: input.processor_Scale."""
        super().__init__()
        self.choices, self.prefix = choices, prefix
        column, head = QVBoxLayout(self), QHBoxLayout()
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(6)
        caption, self.add = QLabel(), QToolButton()
        caption.setObjectName("cardTitle")
        call(caption.setText, tr(title))
        self.add.setText("＋")
        self.add.clicked.connect(lambda _=False: self._menu())
        head.addWidget(caption, 1)
        head.addWidget(self.add)
        column.addLayout(head)
        self.items = QVBoxLayout()
        self.items.setSpacing(6)
        column.addLayout(self.items)
        self.empty = QLabel()
        self.empty.setObjectName("hint")
        call(self.empty.setText, tr(f"{prefix}none"))
        column.addWidget(self.empty)

    def show_items(self, entries, record):
        """entries — [(имя, {ключ: обычное значение})]; record — запись, откуда брать сами значения."""
        while self.items.count():
            widget = self.items.takeAt(0).widget()
            widget.hide()
            widget.deleteLater()
        for name, keys in entries:
            self.items.addWidget(self._card(name, keys, record))
        self.empty.setVisible(not entries)

    def _card(self, name, keys, record):
        card, column, head = QFrame(), QVBoxLayout(), QHBoxLayout()
        card.setObjectName("bindingRow")
        card.setLayout(column)
        title, remove = QLabel(), QToolButton()
        call(title.setText, tr(f"{self.prefix}{name}"))
        remove.setText("✕")
        remove.clicked.connect(lambda _=False: self.removed.emit(name))
        head.addWidget(title, 1)
        head.addWidget(remove)
        column.addLayout(head)
        form = QFormLayout()
        for key, usual in keys.items():
            label = QLabel()
            call(label.setText, tr(f"input.value_{key}"))
            form.addRow(label, self._editor(key, record.get(key, usual)))
        column.addLayout(form)
        return card

    def _editor(self, key, value):
        if isinstance(value, bool):
            box = QCheckBox()
            box.setChecked(value)
            box.toggled.connect(lambda on: self.changed.emit(key, on))
            return box
        box = FloatBox(-1000, 1000)                 # колесо его меняет только после щелчка в поле
        box.setSingleStep(.05)
        box.setKeyboardTracking(False)
        box.setValue(float(value))
        box.valueChanged.connect(lambda v: self.changed.emit(key, round(v, 3)))
        return box

    def _menu(self):
        menu = QMenu(self)
        for name in self.choices:
            menu.addAction(str(tr(f"{self.prefix}{name}")), lambda n=name: self.added.emit(n))
        menu.exec(self.add.mapToGlobal(self.add.rect().bottomLeft()))
