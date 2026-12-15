"""Вкладка «Интерфейс»: холст сцены (как UGUI) или страница HTML.

Холст и дизайнер страниц — окна на C# (engine/src/PG.Editor/UiCanvas и PageDesigner); здесь их места и строка «что открыто»."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QComboBox, QHBoxLayout, QMenu, QStackedWidget, QToolButton, QVBoxLayout, QWidget

from ...core import ui_presets
from ...kit import call, tr
from ...widgets.icons import set_icon

SCREENS = (("Full HD", 1920, 1080), ("Steam Deck", 1280, 800), ("Android", 2400, 1080), ("4:3", 1440, 1080))
CANVAS = "canvas:"
PAGE = "page:"


class InterfacePage(QWidget):
    section = "scene"
    page_wanted = pyqtSignal(str)       # файл страницы; «» — холст
    new_page = pyqtSignal()

    def __init__(self, doc, model, host, pages):
        """model — холст, открытый на вкладке (app/canvas_model.py); host — место его окна (оно на C#);
        pages — дизайнер страниц: открытая страница и место её окна (app/page_model.py, PageDesignerLink)."""
        super().__init__()
        self.doc = doc
        self.files = []
        self.current = ""
        self.model = model
        self.pages = pages
        self.host = host
        self.stack = QStackedWidget()
        self.stack.addWidget(self.host)
        self.stack.addWidget(self.pages.host)
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._top())
        column.addWidget(self.stack, 1)
        self.model.listed.connect(self._fill)
        self._fill()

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
        call(add.setToolTip, tr("menu.create"))
        add.setMenu(self._add_menu(add))            # «＋» — меню «что создать», а не сразу страница (её 16.12: «думала, он создаст холст»)
        add.setPopupMode(QToolButton.ToolButtonPopupMode.InstantPopup)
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

    def _add_menu(self, owner):
        """Что создаёт «＋»: новый холст сцены или новую страницу HTML."""
        self.add_menu = QMenu(owner)
        for key, act in (("preset.canvas", self.new_canvas), ("page.new_html", self.new_page.emit)):
            action = self.add_menu.addAction("")
            call(action.setText, tr(key))
            action.triggered.connect(lambda _=False, a=act: a())
        return self.add_menu

    def new_canvas(self):
        """Новый холст в сцене; вкладка показывает его."""
        self.page_wanted.emit("")
        self.model.open(ui_presets.create(self.doc, "canvas"))

    def set_screen(self, w, h):
        self.model.screen = (w, h)
        self.model.refresh()
        self.pages.model.look.set_screen(w, h)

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
