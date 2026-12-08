"""Ключ анимации прямо из «Свойств», как в Blender: мышь над полем, клавиша I."""
from PyQt6.QtCore import QEvent, QObject, Qt, pyqtSignal
from PyQt6.QtGui import QCursor
from PyQt6.QtWidgets import QAbstractSpinBox, QApplication, QLineEdit, QPlainTextEdit, QTextEdit


class FieldKeys(QObject):
    wanted = pyqtSignal(str, tuple, object)     # раздел, путь поля, его значение

    def __init__(self, inspector):
        super().__init__(inspector)
        self.inspector = inspector
        QApplication.instance().installEventFilter(self)

    @staticmethod
    def _typing():
        """Печатают текст: буква нужна ему. В поле с числом буквы не бывает."""
        focus = QApplication.focusWidget()
        return isinstance(focus, (QLineEdit, QPlainTextEdit, QTextEdit)) and not isinstance(focus.parent(), QAbstractSpinBox)

    def eventFilter(self, _target, event):
        # по клавише, а не по букве: в русской раскладке это та же кнопка
        if event.type() != QEvent.Type.KeyPress or event.isAutoRepeat() or event.modifiers() != Qt.KeyboardModifier.NoModifier:
            return False
        if event.key() not in (Qt.Key.Key_I, 0x0428) or self._typing() or not self.inspector.isVisible():
            return False
        return self.press(QCursor.pos())

    def press(self, at):
        """at — место на экране. true — там было поле."""
        for card in self.inspector.cards:
            for path, editor in card.editors:
                label = card.form.labelForField(editor)
                if any(w and w.isVisible() and w.rect().contains(w.mapFromGlobal(at)) for w in (editor, label)):
                    self.wanted.emit(self.inspector.section, tuple(path), card.values.get(path[-1]))
                    return True
        return False
