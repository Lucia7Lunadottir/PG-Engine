"""Поиск по всему (Ctrl+K) и дополнительные окна «Свойства»."""
from pathlib import Path

from PyQt6.QtCore import QObject, Qt
from PyQt6.QtWidgets import QDockWidget

from ..core import search
from ..kit import call, tr
from ..panels.inspector import InspectorPanel
from ..widgets.picker import ObjectPicker


class SearchActions(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window, self.doc, self.picker, self.extra = window, window.doc, None, []

    @property
    def project(self):
        return self.window.workspace.project

    def everywhere(self):
        self.picker = ObjectPicker(self.window, self, empty=False)
        self.picker.chosen.connect(self.go)
        self.picker.show()
        return self.picker

    def go(self, found):
        """Показать найденное: объект выделить, файл открыть в «Проекте»."""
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
        """Ещё одни «Свойства», сразу закреплённые на выделенном: удобно перетаскивать объекты в ссылки."""
        panel, dock = InspectorPanel(self.doc), QDockWidget()
        panel.project = self.project
        panel.show_section(self.window.section)
        panel.lock(True)
        self.window.workspace.project_opened.connect(lambda folder: setattr(panel, "project", folder))
        call(dock.setWindowTitle, tr("panel.inspector"))
        dock.setWidget(panel)
        self.window.addDockWidget(Qt.DockWidgetArea.RightDockWidgetArea, dock)
        self.extra.append(dock)
        return panel
