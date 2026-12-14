"""Клавиши идущей игры не зависят от фокуса Qt (её 10.12: «камера крутится, ноги нет»).

Щёлкнули в «Игру» — клавиатура её, пока игра идёт, даже если фокус ушёл в другую панель: «Свойства» перестроились,
окно C# перезапустилось, Wayland отдал фокус не тому виджету. Щелчок в любое другое место возвращает клавиши редактору:
там печатают в поле, жмут горячие клавиши. Кто перехватил клавиши — один раз пишется в «Консоль», чтобы найти виновника.
"""
import logging

from PyQt6.QtCore import QEvent, QObject
from PyQt6.QtWidgets import QApplication, QWidget

from ..kit import tr

log = logging.getLogger("pg")     # та же «Консоль», что у всего редактора

KEYS = (QEvent.Type.KeyPress, QEvent.Type.KeyRelease, QEvent.Type.ShortcutOverride)


class GameKeys(QObject):
    # «Настройки проекта» → «Управление: настройки» → Play Mode Input Behavior: всё всегда игре — щелчок в другую панель
    # клавиши не забирает (как AllDeviceInputAlwaysGoesToGameView)
    always = False

    def __init__(self, view):
        super().__init__(view)
        self.view = view
        self.engaged = False
        self.told = set()
        QApplication.instance().installEventFilter(self)

    def _inside(self, widget):
        return isinstance(widget, QWidget) and (widget is self.view or self.view.isAncestorOf(widget))

    def eventFilter(self, watched, event):
        kind = event.type()
        if kind == QEvent.Type.MouseButtonPress and isinstance(watched, QWidget):
            self.engaged = self.view.playing and self._inside(watched)
            return False
        if kind not in KEYS or not (self.engaged or GameKeys.always) or not self.view.playing:
            return False
        focus = QApplication.focusWidget()
        if self._inside(focus) or (watched is not focus and focus is not None) or (focus is None and not watched.isWindowType()):
            return False                # клавиша и так идёт в игру или это не первый получатель
        return self._give(focus, event)

    def _give(self, thief, event):
        name = type(thief).__name__ if thief is not None else "—"
        if name not in self.told:
            self.told.add(name)
            log.info(str(tr("play.keys_taken")), name)
        if event.type() == QEvent.Type.ShortcutOverride:
            return self.view.event(event)
        (self.view.keyPressEvent if event.type() == QEvent.Type.KeyPress else self.view.keyReleaseEvent)(event)
        return True
