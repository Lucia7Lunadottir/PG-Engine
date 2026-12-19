"""Поля звука: файл с кнопкой ▶ и группа микшера."""
from pathlib import Path

from PyQt6.QtWidgets import QToolButton

from ..core import audio_mixer
from ..kit import call, tr
from .icons import set_icon
from .name_fields import NameListEditor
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


class GroupEditor(NameListEditor):
    """Группа микшера."""

    def names(self):
        return audio_mixer.names(self.context.doc.data["mixer"]) if self.context else []


