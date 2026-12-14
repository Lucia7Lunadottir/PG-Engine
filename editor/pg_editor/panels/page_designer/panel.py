"""Дизайнер страницы HTML: список элементов и экран. Свойства (styles) стоят в общей панели «Свойства»."""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QHBoxLayout, QSplitter, QVBoxLayout, QWidget

from ...widgets.add_menu import AddMenu
from .model import SNIPPETS, PageModel
from .styles import StyleForm
from .tree import PageTree
from .view import PageView


class PageDesigner(QWidget):
    def __init__(self, doc):
        super().__init__()
        self.model = PageModel(doc)
        self.view = PageView(self.model)
        self.tree = PageTree(self.model)
        self.styles = StyleForm(self.model)
        split = QSplitter(Qt.Orientation.Horizontal)
        for widget in (self.tree, self.view):
            split.addWidget(widget)
        split.setStretchFactor(1, 1)
        split.setSizes([220, 900])
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._bar())
        column.addWidget(split, 1)

    def _bar(self):
        bar = QHBoxLayout()
        bar.setContentsMargins(12, 4, 12, 10)
        bar.setSpacing(6)
        bar.addWidget(AddMenu([(k, f"page.add_{k}") for k in SNIPPETS], self.model.add))
        bar.addStretch()
        return bar
