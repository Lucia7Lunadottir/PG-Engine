"""Правая кнопка на поле: копировать, вставить, сбросить. Одно на «Свойства» и «Настройки»."""
from copy import deepcopy

from PyQt6.QtCore import QEvent, QObject
from PyQt6.QtGui import QGuiApplication
from PyQt6.QtWidgets import QAbstractSpinBox, QLineEdit, QMenu, QPlainTextEdit, QWidget

from ..core import field_text
from ..kit import tr

TYPING = (QLineEdit, QAbstractSpinBox, QPlainTextEdit)       # у них своё меню: копировать часть текста


class FieldMenu(QObject):
    def __init__(self, editor, label, read):
        """read() — нынешнее значение поля."""
        super().__init__(editor)
        self.editor = editor
        self.read = read
        for widget in (label, editor, *editor.findChildren(QWidget)):
            if not isinstance(widget, TYPING) and not isinstance(widget.parent(), QAbstractSpinBox):
                widget.installEventFilter(self)

    def eventFilter(self, _watched, event):
        if event.type() != QEvent.Type.ContextMenu:
            return False
        self.menu().popup(event.globalPos())
        return True

    def menu(self):
        menu = QMenu(self.editor)
        field = self.editor.field
        value = field_text.from_text(QGuiApplication.clipboard().text(), field)
        menu.addAction(str(tr("field.copy")), lambda: QGuiApplication.clipboard().setText(field_text.to_text(self.read())))
        menu.addAction(str(tr("field.paste")), lambda: self.editor.edited.emit(value)).setEnabled(value is not None)
        menu.addSeparator()
        menu.addAction(str(tr("field.reset")), lambda: self.editor.edited.emit(deepcopy(field.default))).setEnabled(self.read() != field.default)
        return menu
