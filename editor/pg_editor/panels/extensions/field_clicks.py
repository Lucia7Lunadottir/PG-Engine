"""Правая кнопка на поле окна-виджетов («Свойства», «Настройки»): сказать окну на C#, на каком поле щёлкнули, — оно покажет
меню «Копировать, вставить, сбросить» (FieldMakers.Menu → команда field_menu). Поле — элемент с пометкой field."""
from PyQt6.QtCore import QEvent, QObject, pyqtSignal
from PyQt6.QtWidgets import QAbstractSpinBox, QLineEdit, QPlainTextEdit, QWidget

TYPING = (QLineEdit, QAbstractSpinBox, QPlainTextEdit)       # у них своё меню: копировать часть текста


class FieldClicks(QObject):
    asked = pyqtSignal(str)             # ключ элемента-поля

    def __init__(self, parent):
        super().__init__(parent)
        self.keys = {}                  # id виджета -> ключ его поля

    def watch(self, widget, key):
        """Следить за полем и всем, что у него внутри (подпись, кнопки): правая кнопка где угодно на нём — его меню."""
        for one in (widget, *widget.findChildren(QWidget)):
            if isinstance(one, TYPING) or isinstance(one.parent(), QAbstractSpinBox) or id(one) in self.keys:
                continue
            self.keys[id(one)] = key
            one.installEventFilter(self)
            one.destroyed.connect(lambda _=None, gone=id(one): self.keys.pop(gone, None))

    def eventFilter(self, watched, event):
        if event.type() != QEvent.Type.ContextMenu or id(watched) not in self.keys:
            return False
        self.asked.emit(self.keys[id(watched)])
        return True
