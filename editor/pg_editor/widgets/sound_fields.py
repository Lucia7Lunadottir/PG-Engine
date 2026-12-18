"""Поля звука: файл с кнопкой ▶ и группа микшера."""
from pathlib import Path

from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QComboBox, QHBoxLayout, QLabel, QToolButton, QWidget

from ..core import audio_mixer, schema
from ..kit import call, tr
from .icons import set_icon
from .reference_fields import FileEditor


class SoundEditor(FileEditor):
    """Файл звука. ▶ — послушать; ещё раз — хватит."""

    def __init__(self, field):
        super().__init__(field)
        self.listen = QToolButton()
        set_icon(self.listen, "play")
        call(self.listen.setToolTip, tr("sound.listen"))
        self.listen.clicked.connect(self._listen)
        self.layout().addWidget(self.listen)

    def _listen(self):
        play = getattr(self.context, "listen", None)
        if play and self.value and self.context.project:
            play(str(Path(self.context.project) / self.value))


class GroupEditor(QWidget):
    """Группа микшера."""
    edited = pyqtSignal(object)

    def __init__(self, field):
        super().__init__()
        self.field = field
        self.context = None
        self.box = _Box()
        row = QHBoxLayout(self)
        row.setContentsMargins(0, 0, 0, 0)
        row.addWidget(self.box)
        self.box.activated.connect(lambda row: self.edited.emit(self.box.itemText(row)))

    def attach(self, context):
        self.context = context

    def label(self):
        return QLabel(schema.label(self.field.name))

    def set_value(self, value):
        groups = audio_mixer.names(self.context.doc.data["mixer"]) if self.context else []
        self.box.clear()
        self.box.addItems(groups if value in groups else [*groups, value])      # группу могли удалить
        self.box.setCurrentText(value)


class _Box(QComboBox):
    def wheelEvent(self, event):
        event.ignore()
