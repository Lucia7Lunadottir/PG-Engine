"""Что можно бросить в панель «Проект»: файлы снаружи, свои файлы и папки (переложить) и объекты сцены."""
from pathlib import Path

from PyQt6.QtCore import QEvent, QObject, Qt, QTimer, pyqtSignal

from ...core.mime import ENTITY, entity_ids


class ProjectDrops(QObject):
    files = pyqtSignal(list, object)        # файлы снаружи, куда на экране: (список, место)
    entities = pyqtSignal(list)
    inside = pyqtSignal(list, object)       # свои файлы и папки — переложить: (полные пути, место)

    KINDS = (QEvent.Type.DragEnter, QEvent.Type.DragMove, QEvent.Type.Drop)

    def __init__(self, panel, mark):
        super().__init__(panel)
        # mark — рамка папки под мышью (drop_mark.py)
        self.panel = panel
        self.mark = mark

    def watch(self, view):
        view.viewport().setAcceptDrops(True)
        view.viewport().installEventFilter(self)

    def eventFilter(self, watched, event):
        if event.type() == QEvent.Type.DragLeave:
            self.mark.clear()
            return False
        if event.type() not in self.KINDS:
            return False
        dropped = event.type() == QEvent.Type.Drop
        view = watched.parent()
        if dropped or not (self._is_foreign(event) or self._is_own(event)):
            self.mark.clear()
        else:
            self.mark.show(view, view.indexAt(event.position().toPoint()))
        if self._is_foreign(event):
            self._accept(event)
            if dropped:
                self.files.emit([u.toLocalFile() for u in event.mimeData().urls()], (view, event.position().toPoint()))
        elif event.mimeData().hasFormat(ENTITY):
            self._accept(event)
            if dropped:
                ids = entity_ids(event.mimeData())
                QTimer.singleShot(0, lambda: self.entities.emit(ids))       # когда перетаскивание совсем закончится
        elif self._is_own(event):
            event.setDropAction(Qt.DropAction.MoveAction)
            event.accept()
            if dropped:
                paths = [u.toLocalFile() for u in event.mimeData().urls()]
                place = (view, event.position().toPoint())
                QTimer.singleShot(0, lambda: self.inside.emit(paths, place))     # когда перетаскивание совсем закончится
        else:
            event.ignore()
        return True

    def _is_own(self, event):
        """Файлы и папки из самой этой панели."""
        root = self.panel.root
        paths = [Path(u.toLocalFile()) for u in event.mimeData().urls() if u.isLocalFile()]
        return bool(root and paths) and all(p.is_relative_to(root) for p in paths)

    @staticmethod
    def _accept(event):
        event.setDropAction(Qt.DropAction.CopyAction)       # не Move: иначе дерево сцены удалит строку
        event.accept()

    def _is_foreign(self, event):
        """Файлы из проводника, а не из самой этой панели."""
        root = self.panel.root
        paths = [Path(u.toLocalFile()) for u in event.mimeData().urls() if u.isLocalFile()]
        return bool(root and paths) and not any(p.is_relative_to(root) for p in paths)
