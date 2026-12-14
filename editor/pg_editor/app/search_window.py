"""Поиск по всему (Ctrl+K) и дополнительные окна «Свойства»."""
from pathlib import Path

from PyQt6.QtCore import QObject, Qt
from PyQt6.QtWidgets import QDockWidget

from ..core import search
from ..kit import call, tr
from ..panels.inspector.panel import InspectorPanel
from ..widgets.picker import ObjectPicker


class SearchActions(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.doc = window.doc
        self.picker = None
        self.extra = []
        self.actions = {}

    @property
    def project(self):
        return self.window.workspace.project

    def everywhere(self):
        self.picker = ObjectPicker(self.window, self, (search.ALL, search.SCENE, search.ASSET, search.COMMAND), empty=False)
        self.picker.chosen.connect(self.go)
        self.picker.show()
        return self.picker

    def command_items(self):
        """Вкладки, панели и все пункты меню."""
        self.actions = {}
        items = []
        window = self.window

        def put(name, place, run):
            key = f"{place}/{name}"
            self.actions[key] = run
            items.append(search.Found(search.COMMAND, key, name, place, ("command",)))
        for i in range(window.tabs.count()):
            put(window.tabs.tabText(i), str(tr("picker.windows")), lambda n=i: window.tabs.setCurrentIndex(n))
        for dock in window.docks.values():
            put(dock.windowTitle(), str(tr("picker.windows")), lambda d=dock: (d.show(), d.raise_()))

        def walk(menu, place):
            for action in menu.actions():
                if action.menu():
                    walk(action.menu(), f"{place} / {action.text()}".strip(" /"))
                elif action.text() and action.isEnabled():
                    put(action.text(), place, action.trigger)
        walk(window.menuBar(), "")
        return items

    def go(self, found):
        """Показать найденное: объект выделить, файл открыть в «Проекте», команду выполнить."""
        if found.where == search.COMMAND:
            return self.actions[found.key]()
        if found.where == search.SCENE:
            self.window.tabs.setCurrentWidget(self.window.scene_page)
            self.doc.select("scene", [found.key])
            self.window.viewport.focus_selection()
            return
        path = Path(self.project) / found.key.partition("#")[0]
        self.window.docks["project"].raise_()
        self.window.files.reveal(path)
        self.window.assets.open_settings(path)

    def new_inspector(self):
        """Ещё одни «Свойства», сразу закреплённые на выделенном: удобно перетаскивать объекты в ссылки.
        Новые «Свойства» (на C#), если они открыты; иначе — старые."""
        if self.window.extensions.windows.another_inspector():
            return None
        panel = InspectorPanel(self.doc)
        dock = QDockWidget()
        panel.project = self.project
        panel.point_at = self.window.references.point_at
        panel.assets = self.window.assets
        panel.show_section(self.window.section)
        panel.lock(True)
        self.window.workspace.project_opened.connect(lambda folder: setattr(panel, "project", folder))
        call(dock.setWindowTitle, tr("panel.inspector"))
        dock.setWidget(panel)
        self.window.addDockWidget(Qt.DockWidgetArea.RightDockWidgetArea, dock)
        self.extra.append(dock)
        return panel
