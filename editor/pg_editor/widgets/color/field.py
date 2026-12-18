"""Кнопка с цветом: щелчок открывает окошко, правая кнопка — скопировать и вставить."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtGui import QColor, QGuiApplication
from PyQt6.QtWidgets import QMenu, QPushButton

from ...kit import tr
from .picker import ColorPicker


class ColorButton(QPushButton):
    edited = pyqtSignal(str)

    def __init__(self):
        super().__init__()
        self.value = "#ffffff"
        self.picker = None
        self.clicked.connect(lambda: self.open())

    def open(self):
        if self.picker is None:
            self.picker = ColorPicker(self.value, self)
            self.picker.changed.connect(self.edited)
            self.picker.finished.connect(self._closed)
        self.picker.show()
        self.picker.raise_()
        return self.picker

    def _closed(self):
        old, self.picker = self.picker, None
        if old:
            old.deleteLater()

    def show_color(self, value):
        self.value = value
        color = QColor(value)
        self.setText(value)
        # с именем класса: иначе в этот цвет красятся и окошко, и меню, открытые от кнопки
        self.setStyleSheet(f"ColorButton {{ background: {color.name()}; color: {'white' if color.lightnessF() < .55 else 'black'}; }}")
        if self.picker:
            self.picker.show_color(value)

    def contextMenuEvent(self, event):
        menu = QMenu(self)
        clipboard = QGuiApplication.clipboard()
        menu.addAction(str(tr("color.copy")), lambda: clipboard.setText(self.value))
        paste = menu.addAction(str(tr("color.paste")), lambda: self.paste(clipboard.text()))
        paste.setEnabled(QColor(clipboard.text().strip()).isValid())
        menu.exec(event.globalPos())

    def paste(self, text):
        if QColor(text.strip()).isValid():
            self.edited.emit(QColor(text.strip()).name())
