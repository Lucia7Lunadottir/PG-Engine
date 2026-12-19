"""Где стоит «Игра»: вкладкой рядом со «Сценой» или отдельно, справа от неё (меню «Вид → Игра рядом со сценой»).
Оба — один и тот же док середины (app/center_docks.py): его можно и самой утащить куда угодно."""
from PyQt6.QtCore import Qt

from .center_docks import AREA

KEY = "game_beside"
WIDTH = 480             # точек: «Игра» справа от «Сцены»


class GamePlace:
    def __init__(self, window):
        self.window = window
        self.view = window.game_view
        self.tabs = window.tabs
        self.dock = window.tabs.dock_of(self.view)
        self.scene = window.tabs.dock_of(window.scene_page)

    @property
    def beside(self):
        """«Игра» видна вместе со «Сценой», а не в одной стопке вкладок с ней."""
        return self.dock not in self.window.tabifiedDockWidgets(self.scene)

    def put(self, beside):
        self.window.settings.setValue(KEY, int(beside))
        if beside:
            self.window.removeDockWidget(self.dock)         # вынуть из стопки вкладок «Сцены»…
            self.window.addDockWidget(AREA, self.dock, Qt.Orientation.Horizontal)   # …и поставить справа от неё
            self.window.resizeDocks([self.dock], [WIDTH], Qt.Orientation.Horizontal)
        else:
            self.window.tabifyDockWidget(self.scene, self.dock)
        self.dock.show()

    def restore(self):
        """Как при прошлом запуске. Раскладка уже стоит — трогать, только если она с этим не согласна."""
        wanted = bool(int(self.window.settings.value(KEY, 0)))
        if wanted != self.beside:
            self.put(wanted)

    def bring(self):
        """Показать игру человеку. Рядом со «Сценой» — только поднять её док: «Сцена» остаётся на виду."""
        if self.beside:
            self.dock.show()
            self.dock.raise_()
        else:
            self.tabs.setCurrentWidget(self.view)
        self.view.setFocus()

    def leave(self):
        """Игра кончилась: если «Игра» лежала вкладкой поверх «Сцены», вернуть «Сцену»."""
        if not self.beside and self.tabs.currentWidget() is self.view:
            self.tabs.setCurrentWidget(self.window.scene_page)
