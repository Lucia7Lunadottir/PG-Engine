"""Кнопка «без звука» в окне «Игра». Помнит выбор между запусками."""
from PyQt6.QtCore import QSettings, Qt, QTimer
from PyQt6.QtWidgets import QToolButton

from ..kit import call, tr

KEY = "game/muted"


class MuteButton(QToolButton):
    def __init__(self, view):
        super().__init__(view)
        self.session = None
        self.settings = QSettings("PG Engine", "Editor")
        self.setCheckable(True)
        self.setFocusPolicy(Qt.FocusPolicy.NoFocus)
        call(self.setToolTip, tr("play.mute"))
        self.setChecked(self.settings.value(KEY, False, type=bool))
        self.toggled.connect(self._toggled)
        self._show()

    def use(self, session):
        self.session = session
        if session and self.isChecked():
            session.ready.connect(lambda _device: QTimer.singleShot(0, self._send))

    def _toggled(self, on):
        self.settings.setValue(KEY, on)
        self._show()
        self._send()

    def _show(self):
        self.setText("🔇" if self.isChecked() else "🔊")

    def _send(self):
        if self.session:
            self.session.send(type="sound", muted=self.isChecked())
