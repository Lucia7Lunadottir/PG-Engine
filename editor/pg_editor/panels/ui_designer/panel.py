"""Вкладка «Интерфейс»: холст сцены или страница HTML."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QComboBox, QHBoxLayout, QPushButton, QSplitter, QStackedWidget, QToolButton, QVBoxLayout, QWidget

from ...core import schema
from ...kit import call, qt, tr
from ...widgets.icons import set_icon
from ..page_designer.panel import PageDesigner
from .anchors import AnchorButton
from .tree import UiTree
from .view import SCREENS, UiView


class UiDesigner(QWidget):
    section = "ui"
    page_wanted = pyqtSignal(str)       # файл страницы; «» — холст сцены
    new_page = pyqtSignal()

    def __init__(self, doc):
        super().__init__()
        self.view, self.pages = UiView(doc), PageDesigner(doc)
        self.tree = UiTree(self.view)
        self.tree.touched.connect(self.view.touched)
        self.stack = QStackedWidget()
        self.stack.addWidget(self._canvas())
        self.stack.addWidget(self.pages)
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._top())
        column.addWidget(self.stack, 1)
        qt.on_theme_change(self.view.recolor)

    # --- что открыто ------------------------------------------------------------------
    def _top(self):
        row, add = QHBoxLayout(), QToolButton()
        row.setContentsMargins(12, 10, 12, 6)
        row.setSpacing(8)
        self.what = QComboBox()
        self.what.setMinimumWidth(240)
        call(self.what.setToolTip, tr("page.what"))
        self.what.activated.connect(lambda i: self.page_wanted.emit(self.what.itemData(i)))
        set_icon(add, "plus")
        call(add.setToolTip, tr("page.new"))
        add.clicked.connect(lambda: self.new_page.emit())
        self.screens = QComboBox()
        for name, w, h in SCREENS:
            self.screens.addItem(f"{name} — {w}×{h}", (w, h))
        call(self.screens.setToolTip, tr("ui.screen"))
        self.screens.activated.connect(lambda i: self.set_screen(*self.screens.itemData(i)))
        row.addWidget(self.what)
        row.addWidget(add)
        row.addStretch()
        row.addWidget(self.screens)
        self.show_pages([], "")
        return row

    def set_screen(self, w, h):
        self.view.set_screen(w, h)
        self.pages.view.set_screen(w, h)

    def show_pages(self, files, current):
        """Какие страницы есть в проекте и какая открыта."""
        self.what.clear()
        self.what.addItem(str(tr("page.canvas")), "")
        for file in files:
            self.what.addItem(file, file)
        self.what.setCurrentIndex(max(0, self.what.findData(current)))
        self.stack.setCurrentIndex(1 if current else 0)

    # --- холст сцены --------------------------------------------------------------------
    def _canvas(self):
        page, split = QWidget(), QSplitter(Qt.Orientation.Horizontal)
        split.addWidget(self.tree)
        split.addWidget(self.view)
        split.setStretchFactor(1, 1)
        split.setSizes([220, 900])
        column = QVBoxLayout(page)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._bar())
        column.addWidget(split, 1)
        return page

    def _bar(self):
        bar = QHBoxLayout()
        bar.setContentsMargins(12, 4, 12, 10)
        bar.setSpacing(8)
        for kind in schema.UI_TYPES:
            button = QPushButton()
            call(button.setText, tr(f"ui.{kind}"))
            button.clicked.connect(lambda _=False, k=kind: self.view.add(k))
            bar.addWidget(button)
        bar.addSpacing(16)
        wrap = QPushButton()
        call(wrap.setText, tr("ui.wrap"))
        wrap.clicked.connect(self.view.wrap)
        self.anchors = AnchorButton(self.view)
        bar.addWidget(wrap)
        bar.addWidget(self.anchors)
        bar.addStretch()
        return bar
