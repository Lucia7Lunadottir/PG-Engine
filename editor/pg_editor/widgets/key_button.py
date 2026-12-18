"""Кнопка «нажми клавишу»: щёлкнуть и нажать то, что назначаем."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QPushButton

from ..kit import tr
from .keys import button_name, key_name


class KeyButton(QPushButton):
    picked = pyqtSignal(str)

    def __init__(self, value="", escape_cancels=False):
        """escape_cancels — Escape отменяет выбор, а не назначается (для «вместе с»: держать Escape как модификатор незачем)."""
        super().__init__()
        self.value = value
        self.listening = False
        self.escape_cancels = escape_cancels
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self._show()

    def _show(self):
        self.setText(str(tr("input.press")) if self.listening else self.value.split("/")[-1] or "…")

    def _listen(self, on):
        self.listening = on
        self._show()

    def _pick(self, name):
        if name:
            self._listen(False)
            self.value = name
            self._show()
            self.picked.emit(name)

    def event(self, qt_event):
        # пока слушаем, клавиши не должны срабатывать как команды редактора
        if self.listening and qt_event.type() == qt_event.Type.ShortcutOverride:
            qt_event.accept()
            return True
        if self.listening and qt_event.type() == qt_event.Type.KeyPress:      # раньше, чем Qt заберёт Tab на смену фокуса
            if qt_event.key() == Qt.Key.Key_Escape and self.escape_cancels:
                self._listen(False)     # передумали (10.12 так у её WASD модификатором стал Escape, и Move перестал работать)
            else:
                self._pick(key_name(qt_event))
            return True
        return super().event(qt_event)

    def mousePressEvent(self, event):
        if self.listening:
            self._pick(button_name(event))
        else:
            self.setFocus()
            self._listen(True)

    def mouseReleaseEvent(self, _e):
        pass

    def focusOutEvent(self, event):
        self._listen(False)
        super().focusOutEvent(event)
