"""Консоль: список сообщений со значками, счётчики-фильтры, подробности внизу."""
from collections import Counter
import logging
import re
import time

from PyQt6.QtCore import QObject, QSize, Qt, pyqtSignal
from PyQt6.QtWidgets import QHBoxLayout, QLineEdit, QListWidget, QListWidgetItem, QPlainTextEdit, QSplitter, QToolButton, QVBoxLayout, QWidget

from ...kit import call, tr
from ...widgets.icons import picture as icon

log = logging.getLogger("pg")
LIMIT = 3000
KINDS = {"info": ("info", "subtext"), "warning": ("warning", "yellow"), "error": ("error", "red")}
TEXT, KIND, COUNT = (Qt.ItemDataRole.UserRole + n for n in range(3))
PLACE = re.compile(r"((?:[\w./ -]+/)?[\w.-]+\.cs):(?:line )?(\d+)")       # файл и строка в тексте ошибки


def kind_of(level):
    return "error" if level >= logging.ERROR else "warning" if level >= logging.WARNING else "info"


class _Bridge(QObject):
    message = pyqtSignal(str, int)      # сигнал безопасно доставит сообщение из любого потока


class _Handler(logging.Handler):
    def __init__(self, bridge):
        super().__init__()
        self.bridge = bridge

    def emit(self, record):
        try:
            self.bridge.message.emit(record.getMessage(), record.levelno)
        except RuntimeError:            # окно уже закрыто
            pass


class ConsolePanel(QWidget):
    written = pyqtSignal(str, str)      # уровень, текст
    open_code = pyqtSignal(str, int)    # файл, строка

    def __init__(self):
        super().__init__()
        self.list = QListWidget()
        self.details = QPlainTextEdit()
        self.search = QLineEdit()
        self.details.setReadOnly(True)
        self.list.setIconSize(QSize(18, 18))
        self.list.setUniformItemSizes(True)
        self.list.setAlternatingRowColors(True)
        self.list.currentItemChanged.connect(lambda item, _old: self.details.setPlainText(item.data(TEXT) if item else ""))
        self.list.itemDoubleClicked.connect(self._open)
        self.counts = Counter()
        self.filters = {}
        split = QSplitter(Qt.Orientation.Vertical)
        split.addWidget(self.list)
        split.addWidget(self.details)
        split.setStretchFactor(0, 1)
        split.setSizes([300, 46])
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._bar())
        column.addWidget(split)
        self.bridge = _Bridge(self)
        self.bridge.message.connect(self._append)
        self.handler = _Handler(self.bridge)
        log.addHandler(self.handler)
        log.setLevel(logging.INFO)

    def _bar(self):
        row = QHBoxLayout()
        row.setContentsMargins(8, 5, 8, 5)
        clear = QToolButton()
        self.collapse = QToolButton()
        call(clear.setText, tr("console.clear"))
        clear.clicked.connect(self.clear)
        call(self.collapse.setText, tr("console.collapse"))
        self.collapse.setCheckable(True)
        self.search.setClearButtonEnabled(True)
        call(self.search.setPlaceholderText, tr("hierarchy.search"))
        self.search.textChanged.connect(lambda _t: self._filter())
        for widget in (clear, self.collapse):
            row.addWidget(widget)
        row.addWidget(self.search, 1)
        for name, look in KINDS.items():
            button = self.filters[name] = QToolButton()
            button.setObjectName("filter")
            button.setIcon(icon(*look))
            button.setToolButtonStyle(Qt.ToolButtonStyle.ToolButtonTextBesideIcon)
            button.setCheckable(True)
            button.setChecked(True)
            button.setText("0")
            button.toggled.connect(lambda _on: self._filter())
            row.addWidget(button)
        return row

    def clear(self):
        self.list.clear()
        self.counts.clear()
        self._count()

    def texts(self):
        return [self.list.item(i).data(TEXT) for i in range(self.list.count())]

    def _append(self, message, level):
        kind = kind_of(level)
        self.counts[kind] += 1
        last = self.list.item(self.list.count() - 1)
        if self.collapse.isChecked() and last and last.data(TEXT) == message:
            last.setData(COUNT, last.data(COUNT) + 1)
            last.setText(f"{self._line(message)}    ×{last.data(COUNT)}")
        else:
            item = QListWidgetItem(icon(*KINDS[kind]), self._line(message))
            for role, value in ((TEXT, message), (KIND, kind), (COUNT, 1)):
                item.setData(role, value)
            self.list.addItem(item)
            item.setHidden(not self._fits(item))
            if self.list.count() > LIMIT:
                self.list.takeItem(0)
            self.list.scrollToBottom()          # новое сообщение всегда видно
        self._count()
        self.written.emit(logging.getLevelName(level).lower(), message)

    @staticmethod
    def _line(message):
        return f"{time.strftime('%H:%M:%S')}   {message.splitlines()[0] if message else ''}"

    def _fits(self, item):
        return self.filters[item.data(KIND)].isChecked() and self.search.text().strip().casefold() in item.data(TEXT).casefold()

    def _filter(self):
        for i in range(self.list.count()):
            self.list.item(i).setHidden(not self._fits(self.list.item(i)))

    def _count(self):
        for name, button in self.filters.items():
            button.setText(str(self.counts[name]))

    def _open(self, item):
        if found := PLACE.search(item.data(TEXT)):
            self.open_code.emit(found[1].strip(), int(found[2]))
