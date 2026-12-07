"""Журнал редактора. Сюда же позже придут сообщения движка и ошибки C#."""
import logging

from PyQt6.QtCore import QObject, pyqtSignal
from PyQt6.QtWidgets import QHBoxLayout, QPlainTextEdit, QPushButton, QVBoxLayout, QWidget

from ..kit import call, qt, tr

log = logging.getLogger("pg")


class _Bridge(QObject):
    message = pyqtSignal(str, int)      # сигнал безопасно доставит сообщение из любого потока


class _Handler(logging.Handler):
    def __init__(self, bridge):
        super().__init__()
        self.bridge = bridge
        self.setFormatter(logging.Formatter("%(asctime)s  %(message)s", "%H:%M:%S"))

    def emit(self, record):
        try:
            self.bridge.message.emit(self.format(record), record.levelno)
        except RuntimeError:            # окно уже закрыто
            pass


class ConsolePanel(QWidget):
    written = pyqtSignal(str, str)      # уровень, текст

    def __init__(self):
        super().__init__()
        self.text = QPlainTextEdit()
        self.text.setReadOnly(True)
        self.text.setMaximumBlockCount(5000)
        clear = QPushButton()
        call(clear.setText, tr("console.clear"))
        clear.clicked.connect(self.text.clear)
        column = QVBoxLayout(self)
        column.setContentsMargins(10, 10, 10, 10)
        bar = QHBoxLayout()
        bar.addWidget(clear)
        bar.addStretch()
        column.addLayout(bar)
        column.addWidget(self.text)
        self.bridge = _Bridge(self)
        self.bridge.message.connect(self._append)
        self.handler = _Handler(self.bridge)
        log.addHandler(self.handler)
        log.setLevel(logging.INFO)

    def _append(self, message, level):
        role = "red" if level >= logging.ERROR else "yellow" if level >= logging.WARNING else "text"
        form = self.text.currentCharFormat()
        form.setForeground(qt.text_color(role))
        self.text.setCurrentCharFormat(form)
        self.text.appendPlainText(message)
        self.written.emit(logging.getLevelName(level).lower(), message)
        bar = self.text.verticalScrollBar()
        bar.setValue(bar.maximum())             # новое сообщение всегда видно
