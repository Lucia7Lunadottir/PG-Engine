"""Щёлкнули по ссылке в «Свойствах»: показать, на что она указывает. Выделение и «Свойства» остаются прежними."""
from pathlib import Path

from PyQt6.QtCore import QObject

from ..core import search


class References(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.shows = {search.ASSET: self._file, search.SCENE: self._entity}
        window.inspector.point_at = self.point_at

    def point_at(self, scope, key):
        self.shows[scope](key)

    def _file(self, key):
        path = Path(self.window.workspace.project or "") / key.partition("#")[0]
        if key and path.is_file():
            self._dock("project")
            self.window.files.point(path)

    def _entity(self, key):
        self._dock("hierarchy")
        self.window.hierarchy.point(key)

    def _dock(self, name):
        self.window.docks[name].show()
        self.window.docks[name].raise_()
