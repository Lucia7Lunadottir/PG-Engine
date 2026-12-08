"""Что расширения показывают на экране: меню, окна и дополнения к «Свойствам»."""
from PyQt6.QtCore import QObject, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QAction, QKeySequence
from PyQt6.QtWidgets import QDockWidget, QMenu, QScrollArea

from ..kit import tr
from ..panels.extensions.view import ExtensionView


class ExtensionWindows(QObject):
    said = pyqtSignal(dict)             # сообщение расширениям: нажали, закрыли
    menu_chosen = pyqtSignal(str)

    def __init__(self, window):
        super().__init__(window)
        self.window, self.doc, self.editors, self.menus, self.docks, self.views, self.number = window, window.doc, set(), [], {}, {}, 0
        window.inspector.extensions = self

    @property
    def project(self):
        return self.window.workspace.project

    def open(self, message):
        """Расширения запустились: показать их меню."""
        self.editors = set(message["editors"])
        for item in message["menus"]:
            self._add_menu(item["path"], item["shortcut"])
        self._refresh_inspector()

    def clear(self):
        self.editors = set()
        for name in list(self.docks):
            self.close_dock(name)
        for menu in self.menus:
            self.window.menuBar().removeAction(menu.menuAction())
            menu.deleteLater()
        self.menus, self.views = [], {}
        self._refresh_inspector()

    def _add_menu(self, path, shortcut):
        *parents, name = [part for part in path.split("/") if part] or ["?"]
        where, key = self.window.menuBar(), ""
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

    # --- окна ------------------------------------------------------------------------------------------
    def _new_view(self, name):
        view = ExtensionView(self)
        view.acted.connect(lambda element, value: self.said.emit({"type": "event", "view": name, "element": element, "value": value}))
        self.views[name] = view
        return view

    @property
    def item_id(self):
        return None

    def show(self, message):
        name = message["view"]
        if name not in self.docks:
            dock, area = QDockWidget(message["title"], self.window), QScrollArea()
            dock.setObjectName(name)
            area.setWidgetResizable(True)
            view = self._new_view(name)
            view.column.setContentsMargins(10, 10, 10, 10)
            area.setWidget(view)
            dock.setWidget(area)
            self.window.addDockWidget(Qt.DockWidgetArea.RightDockWidgetArea, dock)
            self.window.tabifyDockWidget(self.window.docks["inspector"], dock)
            dock.closed = lambda: self._closed(name)
            dock.installEventFilter(self)
            self.docks[name] = dock
        self.docks[name].show()
        self.docks[name].raise_()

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
        self.views.pop(name, None)
        dock = self.docks.pop(name, None)
        if dock:
            dock.removeEventFilter(self)
            self.window.removeDockWidget(dock)
            dock.deleteLater()

    def update(self, message):
        view = self.views.get(message["view"])
        if view is not None:
            view.show_tree(message["root"])
            if message["view"] in self.docks:
                self.docks[message["view"]].setWindowTitle(message["title"])

    # --- «Свойства» -----------------------------------------------------------------------------------------
    def inspector_view(self, component, item_id):
        """Дополнение к компоненту или None."""
        if component not in self.editors:
            return None
        self.number += 1
        name = f"inspector:{self.number}"
        view = self._new_view(name)
        view.destroyed.connect(lambda: self._forget(name))
        self.said.emit({"type": "inspect", "view": name, "component": component, "target": item_id})
        return view

    def _forget(self, name):
        if self.views.pop(name, None) is not None:
            self.said.emit({"type": "close", "view": name})

    def _refresh_inspector(self):
        self.window.inspector.signature = None
        self.window.inspector.refresh()
