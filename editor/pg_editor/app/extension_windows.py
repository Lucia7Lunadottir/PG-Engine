"""Что расширения показывают на экране: меню, окна и дополнения к «Свойствам»."""
from PyQt6.QtCore import QObject, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QAction, QKeySequence
from PyQt6.QtWidgets import QDialog, QDockWidget, QMenu, QVBoxLayout

from ..kit import tr
from .embedded_views import EmbeddedViews
from ..panels.extensions.view import ExtensionView
from ..panels.extensions.widget_view import WidgetView


BUILTIN = "builtin:"
# встроенное окно на C# -> (название, рядом с какой панелью встать, показывать виджетами Qt или картинкой, которую разложил PG UI)
BUILTINS = {"inspector": ("inspector.new", "inspector", True), "timeline": ("panel.timeline", "animation", False)}
INSIDE = {"hierarchy": "hierarchy", "console": "console", "animation": "animation", "profiler": "profiler", "mixer": "mixer", "texts": "texts", "input": "input", "project": "files"}
# встроенное окно на C#, которое открывается отдельным окном по просьбе (меню «Сборка»): имя -> (название, ширина, высота)
DIALOGS = {"build": ("build.title", 900, 720), "layers": ("layers.title", 980, 560), "settings": ("settings.title", 1040, 620)}
WIDGET_DIALOGS = {"settings"}           # из них — настоящими виджетами Qt, как «Свойства»: там те же поля (цвет, файл, список с поиском)
# клавиши, которые в окне значат своё и редактору не идут: иначе Delete на ключе удалял бы объект сцены (буквы — и в русской раскладке)
WANTED = {"timeline": ("Delete", "Backspace", "s", "ы"), "animation": ("Delete", "Backspace", "Home", "f", "а", "a", "ф"),
          "project": ("Delete", "Enter", "F2", "ctrl+c", "ctrl+x", "ctrl+v", "ctrl+a")}     # встроенное окно на C#, которое встаёт внутрь готовой панели редактора (картинкой PG UI)


class ExtensionWindows(QObject):
    said = pyqtSignal(dict)             # сообщение расширениям: нажали, закрыли
    menu_chosen = pyqtSignal(str)

    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.doc = window.doc
        self.editors = set()
        self.menus = []
        self.docks = {}
        self.dialogs = {}                   # отдельные окна на C#: имя -> QDialog
        self.embedded = EmbeddedViews(self)  # ещё один вид встроенного окна на чужой странице: «Управление» в «Настройках»
        self.views = {}
        self.number = 0
        self.pins = {}                      # «Ещё одни „Свойства“»: вид -> (раздел, id записей), на чём закреплено; None — идёт за выделением
        window.inspector.extensions = self
        self.front_new = True               # новые «Свойства» — впереди (14.12: кривые, якоря, волна, стили — уже в них); старые — соседней вкладкой
        self.widgets = True                 # встроенные окна — настоящими виджетами Qt; False — картинкой, как окна расширений

    @property
    def project(self):
        return self.window.workspace.project

    def open(self, message):
        """Расширения запустились: показать их меню."""
        editors, self.editors = self.editors, set(message["editors"])
        for item in message["menus"]:
            self._add_menu(item["path"], item["shortcut"])
        if editors != self.editors:         # «Свойства» перестраиваются, только если дополнения к ним правда другие:
            self._refresh_inspector()       # иначе сбросили бы то, что в них сейчас открыто (звук, скрипт)

    def clear(self):
        had, self.editors = self.editors, set()
        for name in list(self.docks):
            if not name.startswith(BUILTIN):
                self.close_dock(name)
        for menu in self.menus:
            self.window.menuBar().removeAction(menu.menuAction())
            menu.deleteLater()
        self.menus, self.views = [], {name: view for name, view in self.views.items() if name.startswith(BUILTIN)}
        if had:
            self._refresh_inspector()

    def _add_menu(self, path, shortcut):
        *parents, name = [part for part in path.split("/") if part] or ["?"]
        where = self.window.menuBar()
        key = ""
        for title in parents or [str(tr("ext.menu"))]:
            key += f"/{title}"
            menu = next((m for m in self.menus if m.key == key), None)
            if menu is None:
                menu = QMenu(title, self.window)
                menu.key = key
                where.addMenu(menu)
                self.menus.append(menu)
            where = menu
        action = QAction(name, where)
        action.setShortcut(QKeySequence(shortcut))
        action.triggered.connect(lambda _=False: self.menu_chosen.emit(path))
        where.addAction(action)

    # --- встроенные окна на новом интерфейсе ---------------------------------------------------------------
    def open_builtins(self):
        """«Свойства (новые)»: вкладка рядом со старыми. Живёт, пока открыт редактор; процесс окон перезапустился — окно то же."""
        for name, (title, beside, as_widgets) in BUILTINS.items():
            view = f"{BUILTIN}{name}"
            if view not in self.docks and beside in self.window.docks:
                old = self.window.docks[beside]
                dock = QDockWidget(str(tr(title)), self.window)
                dock.setObjectName(view)
                dock.setWidget(self._new_widget_view(view) if as_widgets and self.widgets else self._new_view(view))
                if name == "timeline":                      # у Timeline своя отмена: Ctrl+Z — ему
                    self.views[view].keys.own = True
                if name in WANTED:
                    self.views[view].keys.wanted = frozenset(WANTED[name])
                self.window.addDockWidget(self.window.dockWidgetArea(old), dock)
                self.window.tabifyDockWidget(old, dock)
                if name == "inspector":
                    (dock if self.front_new else old).raise_()      # новые «Свойства» — главные; старые позади, на всякий случай
                self.docks[view] = dock
                if name == "timeline":                      # окно Timeline — только это, на C#
                    self.window.docks["timeline"] = dock
                    # вернулись на вкладку — показать Timeline выделенного объекта с Director
                    dock.visibilityChanged.connect(lambda shown: shown and self.window.links.timelines.follow_selection())
            if view not in self.docks:
                continue
            self.said.emit({"type": "open", "name": name, "view": view})
            self.views[view].start()
        for name, panel in INSIDE.items():
            view = f"{BUILTIN}{name}"
            if view not in self.views:
                getattr(self.window, panel).host.take(self.new_view(view, name))
            self.said.emit({"type": "open", "name": name, "view": view})
            self.views[view].start()
        self._reopen_extra()

    def _reopen_extra(self):
        """Процесс окон перезапустился: открыть заново и то, что открывали по просьбе."""
        extra = {f"{BUILTIN}{name}": name for name in self.dialogs}         # отдельные окна («Сборка игры»)
        extra |= self.embedded.names                                        # виды на чужих страницах («Управление» в «Настройках»)
        extra |= {view: "inspector" for view in self.pins}                  # «Ещё одни „Свойства“»: замок тот же
        for view, name in extra.items():
            self.said.emit({"type": "open", "name": name, "view": view})
            self.views[view].start()

    def open_dialog(self, name):
        """Показать встроенное окно на C# отдельным окном (DIALOGS): «Сборка игры». Второй раз — поднять уже открытое."""
        view = f"{BUILTIN}{name}"
        if name not in self.dialogs:
            title, width, height = DIALOGS[name]
            dialog = QDialog(self.window)
            dialog.setWindowTitle(str(tr(title)))
            dialog.resize(width, height)
            box = QVBoxLayout(dialog)
            box.setContentsMargins(0, 0, 0, 0)
            box.addWidget(self._new_widget_view(view) if name in WIDGET_DIALOGS else self._new_view(view))
            self.dialogs[name] = dialog
            self.said.emit({"type": "open", "name": name, "view": view})
            self.views[view].start()
        self.dialogs[name].show()
        self.dialogs[name].raise_()
        return self.views[view]

    def new_view(self, view, name):
        """Вид картинкой для встроенного окна name — со своими клавишами, если они у окна есть (WANTED)."""
        made = self._new_view(view)
        if name in WANTED:
            made.keys.wanted = frozenset(WANTED[name])
        return made

    def another_inspector(self):
        """«Ещё одни „Свойства“» на новом интерфейсе: сразу закреплены на выделенном — удобно перетаскивать объекты в ссылки.
        Возвращает имя вида или None, если новых «Свойств» нет (процесс окон не запущен)."""
        if f"{BUILTIN}inspector" not in self.docks:
            return None
        self.number += 1
        view = f"{BUILTIN}inspector#{self.number}"
        dock = QDockWidget(str(tr("panel.inspector")), self.window)
        dock.setObjectName(view)
        dock.setWidget(self._new_widget_view(view))
        dock.closed = lambda: self._closed(view)
        dock.installEventFilter(self)
        self.window.addDockWidget(Qt.DockWidgetArea.RightDockWidgetArea, dock)
        self.docks[view] = dock
        self.pins[view] = None
        self.pin(view, True)
        self.said.emit({"type": "open", "name": "inspector", "view": view})
        self.views[view].start()
        return view

    def pin(self, view, on):
        """Замок своего окна «Свойств»: закрепить на том, что выделено сейчас, или отпустить."""
        section = self.window.inspector.section
        ids = list(self.doc.selection[section])
        self.pins[view] = (section, ids) if on and ids else None
        self.window.extensions.note_selection()

    def inspector_dock(self):
        """Вкладка «Свойств», которую показывать: новые, если процесс окон их открыл, иначе старые."""
        return self.docks.get(f"{BUILTIN}inspector") or self.window.docks["inspector"]

    def show_properties(self, page):
        """Стили элемента страницы есть только у старой вкладки: на это время она — впереди."""
        self.window.properties.setCurrentIndex(page)
        if page == 1 and not self.docks.get(f"{BUILTIN}inspector"):     # новых «Свойств» нет — стили в старых
            self.window.docks["inspector"].raise_()

    # --- окна ------------------------------------------------------------------------------------------
    def _new_view(self, name, fit=False):
        view = ExtensionView(fit)
        view.said.connect(lambda message: self.said.emit({**message, "view": name}))
        self.views[name] = view
        return view

    def _new_widget_view(self, name):
        view = WidgetView()
        view.context = self.window.inspector        # ссылки и превью — как в старых «Свойствах»
        view.embed = self.embedded.page             # страница «Настроек» с окном внутри («Управление», «Слои»)
        view.said.connect(lambda message: self.said.emit({**message, "view": name}))
        view.drawn_wanted.connect(lambda: self.window.docks["inspector"].raise_())        # кривые, градиенты — в старых «Свойствах»
        self.views[name] = view
        return view

    def update_widgets(self, message):
        view = self.views.get(message["view"])
        if isinstance(view, WidgetView):
            view.show_tree(message["tree"])

    @property
    def item_id(self):
        return None

    def show(self, message):
        name = message["view"]
        if name not in self.docks:
            dock = QDockWidget(message["title"], self.window)
            dock.setObjectName(name)
            view = self._new_view(name)
            dock.setWidget(view)
            self.window.addDockWidget(Qt.DockWidgetArea.RightDockWidgetArea, dock)
            self.window.tabifyDockWidget(self.window.docks["inspector"], dock)
            dock.closed = lambda: self._closed(name)
            dock.installEventFilter(self)
            self.docks[name] = dock
        self.docks[name].show()
        self.docks[name].raise_()
        self.views[name].start()

    def eventFilter(self, watched, event):
        if event.type() == event.Type.Close and hasattr(watched, "closed"):
            QTimer.singleShot(0, watched.closed)
        return super().eventFilter(watched, event)

    def _closed(self, name):
        """Окно закрыл человек."""
        if name in self.docks:
            self.close_dock(name)
            self.said.emit({"type": "close", "view": name})

    def close_dock(self, name):
        self.pins.pop(name, None)
        self.views.pop(name, None)
        dock = self.docks.pop(name, None)
        if dock:
            dock.removeEventFilter(self)
            self.window.removeDockWidget(dock)
            dock.deleteLater()

    def update(self, message):
        view = self.views.get(message["view"])
        if isinstance(view, ExtensionView):
            view.keys.typing = bool(message.get("typing"))        # в окне печатают: буквы — ему, а не клавишам редактора
            view.show_draws(message["draws"])
            if message["view"] in self.docks:
                self.docks[message["view"]].setWindowTitle(message["title"])

    # --- «Свойства» -----------------------------------------------------------------------------------------
    def inspector_view(self, component, item_id):
        """Дополнение к компоненту или None."""
        if component not in self.editors:
            return None
        self.number += 1
        name = f"inspector:{self.number}"
        view = self._new_view(name, fit=True)
        view.destroyed.connect(lambda: self._forget(name))
        self.said.emit({"type": "inspect", "view": name, "component": component, "target": item_id})
        view.start()
        return view

    def _forget(self, name):
        if self.views.pop(name, None) is not None:
            self.said.emit({"type": "close", "view": name})

    def _refresh_inspector(self):
        self.window.inspector.signature = None
        self.window.inspector.refresh()
