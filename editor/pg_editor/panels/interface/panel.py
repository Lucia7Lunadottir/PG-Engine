"""Вкладка «Интерфейс»: холст сцены (как UGUI) или страница HTML."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QComboBox, QHBoxLayout, QPushButton, QStackedWidget, QToolButton, QVBoxLayout, QWidget

from ...core import ui_presets
from ...kit import call, tr
from ...widgets.add_menu import AddMenu
from ...widgets.icons import set_icon
from ..page_designer.panel import PageDesigner
from .model import CanvasModel
from .view import InterfaceView

SCREENS = (("Full HD", 1920, 1080), ("Steam Deck", 1280, 800), ("Android", 2400, 1080), ("4:3", 1440, 1080))
SIDES = (("left", "⇤"), ("center_x", "↔"), ("right", "⇥"), ("top", "⤒"), ("center_y", "↕"), ("bottom", "⤓"))
CANVAS = "canvas:"
PAGE = "page:"


class InterfacePage(QWidget):
    section = "scene"
    page_wanted = pyqtSignal(str)       # файл страницы; «» — холст
    new_page = pyqtSignal()

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.files = []
        self.current = ""
        self.model = CanvasModel(doc)
        self.pages = PageDesigner(doc)
        self.view = InterfaceView(self.model)
        self.stack = QStackedWidget()
        self.stack.addWidget(self._canvas())
        self.stack.addWidget(self.pages)
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._top())
        column.addWidget(self.stack, 1)
        self.model.listed.connect(self._fill)
        self.model.shown.connect(self._show_hint)
        self._fill()
        self._show_hint()

    # --- что открыто ------------------------------------------------------------------
    def _top(self):
        row = QHBoxLayout()
        add = QToolButton()
        row.setContentsMargins(12, 10, 12, 6)
        row.setSpacing(8)
        self.what = QComboBox()
        self.what.setMinimumWidth(240)
        call(self.what.setToolTip, tr("page.what"))
        self.what.activated.connect(self._chosen)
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
        return row

    def set_screen(self, w, h):
        self.model.screen = (w, h)
        self.model.refresh()
        self.pages.view.set_screen(w, h)

    def _chosen(self, index):
        key = self.what.itemData(index)
        if key.startswith(PAGE):
            return self.page_wanted.emit(key.removeprefix(PAGE))
        self.page_wanted.emit("")
        if key.startswith(CANVAS):
            self.model.open(key.removeprefix(CANVAS))

    def show_pages(self, files, current):
        """Какие страницы есть в проекте и какая открыта."""
        self.files = files
        self.current = current
        self._fill()
        self.stack.setCurrentIndex(1 if current else 0)

    def _fill(self):
        self.what.clear()
        for i, name in self.model.known or ():
            self.what.addItem(f"▭  {name}", CANVAS + i)
        if not self.model.known:
            self.what.addItem(str(tr("page.canvas")), "")
        for file in self.files:
            self.what.addItem(f"<>  {file}", PAGE + file)
        self.what.setCurrentIndex(max(0, self.what.findData(PAGE + self.current if self.current else CANVAS + (self.model.canvas or ""))))

    # --- холст --------------------------------------------------------------------------
    def _canvas(self):
        page = QWidget()
        column = QVBoxLayout(page)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._bar())
        self.start = QPushButton()
        call(self.start.setText, tr("ui.start"))
        self.start.clicked.connect(lambda: ui_presets.create(self.doc, "canvas"))
        column.addWidget(self.start, 0, Qt.AlignmentFlag.AlignHCenter)
        column.addWidget(self.view, 1)
        return page

    def _bar(self):
        bar = QHBoxLayout()
        bar.setContentsMargins(12, 4, 12, 10)
        bar.setSpacing(6)
        bar.addWidget(AddMenu([(p, f"preset.{p}") for p in ui_presets.ELEMENTS], lambda p: ui_presets.create(self.doc, p)))
        bar.addStretch()
        for side, mark in SIDES:
            button = QToolButton()
            button.setText(mark)
            call(button.setToolTip, tr(f"ui.align_{side}"))
            button.clicked.connect(lambda _=False, s=side: self.model.align(s))
            bar.addWidget(button)
        return bar

    def _show_hint(self):
        self.start.setVisible(self.model.canvas is None)
