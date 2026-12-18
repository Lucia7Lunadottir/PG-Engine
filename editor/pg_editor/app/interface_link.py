"""Вкладка «Интерфейс»: холст сцены (как UGUI) или страница HTML.

Оба окна — на C#: холст (engine/src/PG.Editor/UiCanvas) и дизайнер страниц (PageDesigner). Над каждым — полоса
«что открыто / ＋ / экран» (InterfaceBar.cs); здесь то, что она показывает и что делают её кнопки, и место окон во вкладке.
Раньше это была панель на Qt (panels/interface) — её нет с 16.12.2026; имена, за которые держится остальной редактор
(stack, page_wanted, new_page, show_pages, set_screen, model, pages), прежние. Команды — app/remote_interface.py."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QStackedWidget

from ..core import ui_presets
from ..kit import tr

SCREENS = (("Full HD", 1920, 1080), ("Steam Deck", 1280, 800), ("Android", 2400, 1080), ("4:3", 1440, 1080))
CANVAS = "canvas:"
PAGE = "page:"
NEW = ("canvas", "page")                # что создаёт «＋»: холст сцены или страницу HTML
NO_CANVAS = "canvas"                    # холстов в сцене нет: строка «Холст сцены» (пустое значение список не показывает)


class InterfaceLink(QStackedWidget):
    """Место вкладки: страница 0 — окно холста, 1 — окно страницы HTML. Плюс то, что показывает полоса над ними."""
    section = "scene"
    page_wanted = pyqtSignal(str)       # файл страницы; «» — холст
    new_page = pyqtSignal()
    changed = pyqtSignal()              # полосе — перечитать

    def __init__(self, doc, model, host, pages):
        """model — холст, открытый на вкладке (app/canvas_model.py); host — место его окна;
        pages — дизайнер страниц: открытая страница и место её окна (app/page_model.py, PageDesignerLink)."""
        super().__init__()
        self.doc = doc
        self.files = []                 # страницы HTML проекта
        self.current = ""               # открытая страница; пусто — холст
        self.screen = 0                 # номер экрана в SCREENS
        self.model = model
        self.pages = pages
        self.host = host
        self.stack = self               # прежнее имя: вкладка и есть стопка из двух окон
        self.addWidget(self.host)
        self.addWidget(self.pages.host)
        self.model.listed.connect(self.changed)

    # --- что показывает полоса ---------------------------------------------------------------
    def items(self):
        """Что можно открыть: [(ключ, подпись)] — холсты сцены, потом страницы проекта."""
        found = [(CANVAS + canvas_key, f"▭  {name}") for canvas_key, name in self.model.known or ()]
        if not found:
            found.append((NO_CANVAS, str(tr("page.canvas"))))
        found += [(PAGE + file, f"<>  {file}") for file in self.files]
        return found

    def chosen(self):
        """Ключ открытого: страница или холст."""
        if self.current:
            return PAGE + self.current
        return CANVAS + self.model.canvas if self.model.canvas else NO_CANVAS

    def state(self):
        return {"items": [list(item) for item in self.items()], "chosen": self.chosen(),
                "screens": [[str(index), f"{name} — {w}×{h}"] for index, (name, w, h) in enumerate(SCREENS)], "screen": str(self.screen),
                "new": [["canvas", str(tr("preset.canvas"))], ["page", str(tr("page.new_html"))]], "hint": str(tr("page.what"))}

    # --- что делают её кнопки ----------------------------------------------------------------
    def choose(self, key):
        """Открыть холст или страницу по ключу из items()."""
        if key.startswith(PAGE):
            return self.page_wanted.emit(key.removeprefix(PAGE))
        self.page_wanted.emit("")
        if key.startswith(CANVAS) and key != NO_CANVAS:
            self.model.open(key.removeprefix(CANVAS))
        self.changed.emit()

    def create(self, kind):
        """«＋»: новый холст сцены или новая страница HTML — вкладка показывает его."""
        if kind == "page":
            return self.new_page.emit()
        self.page_wanted.emit("")
        self.model.open(ui_presets.create(self.doc, "canvas"))
        self.changed.emit()

    def choose_screen(self, number):
        """Экран для проверки: Full HD, Steam Deck…"""
        self.screen = number
        _name, width, height = SCREENS[number]
        self.set_screen(width, height)

    def set_screen(self, width, height):
        self.model.screen = (width, height)
        self.model.refresh()
        self.pages.model.look.set_screen(width, height)
        self.changed.emit()

    def show_pages(self, files, current):
        """Какие страницы есть в проекте и какая открыта."""
        self.files = files
        self.current = current
        self.setCurrentIndex(1 if current else 0)
        self.changed.emit()
