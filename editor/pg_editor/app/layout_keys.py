"""Горячие клавиши в любой раскладке: Ctrl+Ы — это Ctrl+S, «Ц» — инструмент W.

Английская раскладка не нужна вообще: клавиша узнаётся по месту. До этого фильтра нажатие доходит, только
если Qt сам не нашёл для него команды.
"""
from PyQt6.QtCore import QCoreApplication, QEvent, QKeyCombination, QObject, Qt
from PyQt6.QtGui import QAction, QKeyEvent, QKeySequence
from PyQt6.QtWidgets import QAbstractSpinBox, QApplication, QComboBox, QLineEdit, QPlainTextEdit, QTextEdit, QWidget

from ..widgets.keys import latin_key

TEXT = (QLineEdit, QPlainTextEdit, QTextEdit, QAbstractSpinBox)
COMMAND = Qt.KeyboardModifier.ControlModifier | Qt.KeyboardModifier.AltModifier


class LayoutKeys(QObject):
    def eventFilter(self, watched, event):
        if event.type() == QEvent.Type.KeyPress and isinstance(watched, QWidget) and watched is QApplication.focusWidget():
            key = latin_key(event)
            if key is not None and not getattr(watched, "owns_keys", bool)():
                return self._handle(watched, event, key)
        return False

    # owns_keys() у окна — «клавиши сейчас мои»: полёт по сцене, идущая игра
    def _handle(self, widget, event, key):
        typing = isinstance(widget, TEXT) or (isinstance(widget, QComboBox) and widget.isEditable())
        if typing and not event.modifiers() & COMMAND:
            return False                        # просто печатают по-русски
        sequence = QKeySequence(QKeyCombination(event.modifiers() & ~Qt.KeyboardModifier.KeypadModifier, key))
        action = None if typing else find_action(widget, sequence)
        if action:
            action.trigger()
            return True
        if typing and (action := find_action(widget, sequence)) and not _edits_text(sequence):
            action.trigger()                    # Ctrl+Ы сохраняет, даже когда курсор в поле
            return True
        if typing:                              # Ctrl+С в поле — копировать: поле само знает, как
            QCoreApplication.sendEvent(widget, QKeyEvent(QEvent.Type.KeyPress, key, event.modifiers()))
            return True
        return False


def _edits_text(sequence):
    """Копировать, вставить, отменить… — в поле ввода это про текст, а не про сцену."""
    keys = QKeySequence.StandardKey
    return any(sequence in QKeySequence.keyBindings(standard_key) for standard_key in (keys.Copy, keys.Cut, keys.Paste, keys.SelectAll, keys.Undo, keys.Redo))


def find_action(widget, sequence):
    """Команда с этими клавишами: у самого виджета, его родителей или окна."""
    while widget is not None:
        for action in widget.actions() + (widget.findChildren(QAction, options=Qt.FindChildOption.FindDirectChildrenOnly) if widget.isWindow() else []):
            if action.isEnabled() and sequence in action.shortcuts():
                return action
        widget = None if widget.isWindow() else widget.parentWidget()
    return None
