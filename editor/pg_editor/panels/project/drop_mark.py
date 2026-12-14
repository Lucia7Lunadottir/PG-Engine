"""Подсветка папки, на которую сейчас бросят файлы (её просьба 10.12: «направить файл на папку не вызывает Hover у неё»).

ProjectDrops говорит, над какой папкой мышь, — DropMark помнит её, а делегат вида (MarkingDelegate) обводит эту строку
цветом темы. Мышь ушла с папки, файлы бросили или передумали — обводка пропадает."""
from PyQt6.QtCore import QObject, QPersistentModelIndex, QRectF, Qt
from PyQt6.QtGui import QPainter, QPen
from PyQt6.QtWidgets import QStyledItemDelegate

from ...kit import qt


class DropMark(QObject):
    def __init__(self, parent=None):
        super().__init__(parent)
        self.view = None
        self.index = QPersistentModelIndex()

    def show(self, view, index):
        """Мышь над этой строкой вида; не папка — ничего не обводим."""
        target = QPersistentModelIndex(index) if index.isValid() and view.model().isDir(index) else QPersistentModelIndex()
        if (view, target) != (self.view, self.index):
            self.clear()
            self.view = view
            self.index = target
            view.viewport().update()

    def clear(self):
        if self.view is not None:
            self.view.viewport().update()
        self.view = None
        self.index = QPersistentModelIndex()

    def marks(self, view, index):
        return view is self.view and self.index.isValid() and QPersistentModelIndex(index) == self.index


class MarkingDelegate(QStyledItemDelegate):
    """Обычная строка, а папка под перетаскиваемыми файлами — в рамке цвета темы."""

    def __init__(self, view, mark):
        super().__init__(view)
        self.view = view
        self.mark = mark

    def paint(self, painter, option, index):
        super().paint(painter, option, index)
        if not self.mark.marks(self.view, index):
            return
        painter.save()
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        painter.setBrush(qt.theme_color("accent", 50))
        painter.setPen(QPen(qt.theme_color("accent"), 2))
        painter.drawRoundedRect(QRectF(option.rect).adjusted(1, 1, -1, -1), 6, 6)
        painter.restore()
