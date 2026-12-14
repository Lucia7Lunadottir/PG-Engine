"""Где стоит «Игра»: вкладкой или отдельной панелью рядом со сценой."""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QDockWidget

from ..kit import call, tr

KEY = "game_beside"
SIZE = (480, 280)


class GamePlace:
    def __init__(self, window):
        self.window = window
        self.view = window.game_view
        self.tabs = window.tabs
        self.dock = QDockWidget()
        self.dock.setObjectName("game")
        self.dock.setFeatures(QDockWidget.DockWidgetFeature.DockWidgetMovable | QDockWidget.DockWidgetFeature.DockWidgetFloatable)
        call(self.dock.setWindowTitle, tr("tab.game"))
        window.addDockWidget(Qt.DockWidgetArea.BottomDockWidgetArea, self.dock)
        self.dock.hide()

    @property
    def beside(self):
        return self.tabs.indexOf(self.view) < 0

    def put(self, beside):
        self.window.settings.setValue(KEY, int(beside))
        self.dock.setVisible(beside)
        if beside and not self.beside:
            self.tabs.removeTab(self.tabs.indexOf(self.view))
            self.dock.setWidget(self.view)
            self.view.show()
            self.window.resizeDocks([self.dock], [SIZE[0]], Qt.Orientation.Horizontal)
            self.window.resizeDocks([self.dock], [SIZE[1]], Qt.Orientation.Vertical)
        elif not beside and self.beside:
            self.tabs.insertTab(1, self.view, "")
            call(self.tabs.setTabText, 1, tr("tab.game"))

    def restore(self):
        self.put(bool(int(self.window.settings.value(KEY, 0))))

    def bring(self):
        """Показать игру человеку."""
        if self.beside:
            self.dock.show()
            self.dock.raise_()
        else:
            self.tabs.setCurrentWidget(self.view)
        self.view.setFocus()

    def leave(self):
        if not self.beside and self.tabs.currentWidget() is self.view:
            self.tabs.setCurrentWidget(self.window.scene_page)
