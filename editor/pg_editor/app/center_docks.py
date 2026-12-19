"""Окна середины — Сцена, Игра, Интерфейс, Шейдеры, Граф, «Логика»… — доками, как «Свойства» и «Консоль» (её 19.12:
«Unity классный именно из-за этого»). Любое можно утащить за заголовок, поставить рядом с другим, сложить вкладками
или вынести отдельным окном; раскладка запоминается вместе с остальными панелями.

Остальной редактор по-прежнему говорит с ними, как с вкладками: window.tabs.setCurrentWidget(страница) — показать,
window.tabs.currentWidget() — с каким окном середины работали последним (его раздел показывают «Свойства»)."""
from PyQt6.QtCore import QObject, Qt, pyqtSignal
from PyQt6.QtWidgets import QApplication, QDockWidget, QTabWidget, QWidget

from ..kit import call, tr

# все доки окна живут в одной области и делят её колонками и рядами (window_parts._arrange), как в Unity.
# Разные области Qt делит поровну и размеры (resizeDocks) не слушает — потому одна
AREA = Qt.DockWidgetArea.LeftDockWidgetArea
PREFIX = "center:"                              # имена доков середины: по ним Qt запоминает, где они стоят


class CenterDocks(QObject):
    currentChanged = pyqtSignal(int)            # с другим окном середины начали работать: его номер

    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.pages = []                         # страницы по порядку, в каком их добавили
        self.docks = {}                         # страница -> её док
        self.current = None
        self.gathered = False                   # окна середины уже сложены вкладками к первому (gather)
        window.setDockNestingEnabled(True)      # доки ставятся рядом и друг под другом в любом месте, а не только по краям
        window.setTabPosition(Qt.DockWidgetArea.AllDockWidgetAreas, QTabWidget.TabPosition.North)    # вкладки доков — сверху
        self._leave_middle_empty()
        QApplication.instance().focusChanged.connect(self._focused)

    def _leave_middle_empty(self):
        """Без середины QMainWindow не работает (так в документации Qt). Пустая и спрятанная — доки делят всё окно сами."""
        placeholder = QWidget()
        placeholder.hide()
        self.window.setCentralWidget(placeholder)

    # --- добавить ------------------------------------------------------------------------------------
    def addTab(self, page, key):
        """Новое окно середины: страница и ключ её названия в locales (tab.scene). Встаёт вкладкой к первому,
        если окна середины уже собраны (gather); до того — просто в окно, его место назначит раскладка."""
        dock = QDockWidget(self.window)
        dock.setObjectName(PREFIX + key)
        call(dock.setWindowTitle, tr(key))
        policy = page.sizePolicy()
        policy.setRetainSizeWhenHidden(True)    # спрятанная позади страница всё равно держит размер дока: иначе Qt сжимает
        page.setSizePolicy(policy)              # всю стопку вкладок до ширины заголовка
        dock.setWidget(page)
        dock.visibilityChanged.connect(lambda shown, page=page: self._seen(page, shown))
        self.window.addDockWidget(AREA, dock)
        self.pages.append(page)
        self.docks[page] = dock
        if self.current is None:
            self.current = page
        if self.gathered:
            self.gather()
        return len(self.pages) - 1

    def gather(self):
        """Все окна середины — вкладками к первому («Сцене»), «Сцена» на виду. Звать, когда первое уже на своём месте.
        Складывать надо отдельно стоящие доки: стопку, из которой первое вынули, Qt к нему не переносит."""
        first = self.docks[self.pages[0]]
        stacked = self.window.tabifiedDockWidgets(first)
        for page in self.pages[1:]:
            dock = self.docks[page]
            if dock not in stacked:
                self.window.tabifyDockWidget(first, dock)
        first.raise_()                          # новые вкладки встают позади: на виду остаётся «Сцена»
        self.gathered = True

    # --- что открыто --------------------------------------------------------------------------------
    def setCurrentWidget(self, page):
        """Показать окно середины: открыть его вкладку (или само окно, если его закрыли) и начать работать с ним."""
        dock = self.docks[page]
        dock.show()
        dock.raise_()
        self._chosen(page)

    def setCurrentIndex(self, index):
        self.setCurrentWidget(self.pages[index])

    def currentWidget(self):
        return self.current

    def indexOf(self, page):
        return self.pages.index(page) if page in self.docks else -1

    def count(self):
        return len(self.pages)

    def widget(self, index):
        return self.pages[index]

    def tabText(self, index):
        return self.docks[self.pages[index]].windowTitle()

    def dock_of(self, page):
        return self.docks[page]

    def current_name(self):
        """Имя окна, с которым работают, — для следующего запуска."""
        return self.docks[self.current].objectName() if self.current is not None else ""

    def choose_named(self, name):
        """Снова работать с окном, которое было при закрытии. Его вкладку раскладка уже подняла."""
        for page, dock in self.docks.items():
            if dock.objectName() == name:
                return self._chosen(page)
        return None

    def isVisible(self):
        """Видно ли хоть одно окно середины."""
        return any(dock.isVisible() for dock in self.docks.values())

    def _seen(self, page, shown):
        """Док открыли или закрыли другим доком поверх. Qt позади лежащий док не прячет — прячем страницу сами,
        как прятала вкладка: «Игра» и окна на C# за другой вкладкой не рисуют зря (у них hideEvent)."""
        page.setVisible(shown)
        if shown:
            self._chosen(page)

    # --- с чем работают --------------------------------------------------------------------------------
    def _chosen(self, page):
        if page is not self.current:
            self.current = page
            self.currentChanged.emit(self.pages.index(page))

    def _focused(self, _old, new):
        """Щёлкнули внутрь окна середины — теперь работают с ним, даже если рядом видны другие."""
        widget = new
        while widget is not None:
            if widget in self.docks:
                return self._chosen(widget)
            widget = widget.parentWidget()
