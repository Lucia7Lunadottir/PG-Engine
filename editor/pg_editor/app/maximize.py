"""Развернуть панель на всё окно: двойной щелчок по заголовку или Shift+Space над панелью."""
from PyQt6.QtCore import QEvent, QObject, Qt
from PyQt6.QtGui import QCursor, QKeySequence, QShortcut
from PyQt6.QtWidgets import QApplication, QDockWidget, QTabBar


class Maximizer(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.center = window.tabs
        self.saved = None
        self.shown = None
        QShortcut(QKeySequence("Shift+Space"), window, self.toggle_under_mouse)
        window.installEventFilter(self)         # панели и полоски вкладок появляются на ходу
        for widget in (*window.children(), self.center.tabBar()):
            self._listen(widget)

    def _listen(self, widget):
        if isinstance(widget, (QDockWidget, QTabBar)):
            widget.installEventFilter(self)

    def eventFilter(self, watched, event):
        if watched is self.window:
            if event.type() in (QEvent.Type.ChildAdded, QEvent.Type.ChildPolished):
                self._listen(event.child())
            return False
        if event.type() == QEvent.Type.MouseButtonDblClick and event.button() == Qt.MouseButton.LeftButton and (panel := self._titled(watched, event)):
            self.toggle(panel)
            return True
        return super().eventFilter(watched, event)

    def _titled(self, watched, event):
        """Панель, по заголовку которой щёлкнули."""
        if isinstance(watched, QDockWidget) and watched.window() is self.window:
            return watched if watched.widget() is None or event.position().y() < watched.widget().y() else None
        if not isinstance(watched, QTabBar):
            return None
        index = watched.tabAt(event.position().toPoint())
        if watched is self.center.tabBar():
            return self.center if index >= 0 else None
        if watched.parent() is self.window and index >= 0:      # панели, сложенные вкладками
            return next((dock for dock in self._docks() if dock.windowTitle() == watched.tabText(index)), None)
        return None

    def _docks(self):
        return self.window.findChildren(QDockWidget, options=Qt.FindChildOption.FindDirectChildrenOnly)

    def toggle_under_mouse(self):
        widget = QApplication.widgetAt(QCursor.pos())
        while widget is not None and widget is not self.center and not isinstance(widget, QDockWidget):
            widget = widget.parentWidget()
        if widget is not None or self.saved is not None:
            self.toggle(widget)

    def toggle(self, panel):
        if self.saved is not None:
            return self.restore()
        if isinstance(panel, QDockWidget) and panel.isFloating():
            return None
        self.saved = self.window.saveState()
        self.shown = panel
        for dock in self._docks():
            if dock is not panel and not dock.isFloating():
                dock.hide()
        self.center.setVisible(panel is self.center)

    def restore(self):
        """Всё как было. Можно звать в любой момент."""
        if self.saved is None:
            return
        saved, self.saved, self.shown = self.saved, None, None
        self.center.show()
        self.window.restoreState(saved)
