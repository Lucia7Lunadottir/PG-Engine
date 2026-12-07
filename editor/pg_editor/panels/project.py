"""Файлы проекта."""
from pathlib import Path

from PyQt6.QtCore import QUrl, pyqtSignal
from PyQt6.QtGui import QDesktopServices, QFileSystemModel
from PyQt6.QtWidgets import QLabel, QStackedLayout, QTreeView, QWidget

from ..kit import call, tr


class ProjectPanel(QWidget):
    open_scene = pyqtSignal(str)

    def __init__(self):
        super().__init__()
        self.stack = QStackedLayout(self)
        self.empty = QLabel()
        self.empty.setObjectName("hint")
        self.empty.setWordWrap(True)
        self.empty.setMargin(16)
        call(self.empty.setText, tr("project.none"))
        self.tree, self.model = QTreeView(), None
        self.tree.setHeaderHidden(True)
        self.tree.doubleClicked.connect(self._open)
        self.stack.addWidget(self.empty)
        self.stack.addWidget(self.tree)

    def set_root(self, folder):
        if self.model is None:
            self.model = QFileSystemModel(self)
            self.tree.setModel(self.model)
            for column in (1, 2, 3):
                self.tree.hideColumn(column)
        self.tree.setRootIndex(self.model.setRootPath(str(folder)))
        self.stack.setCurrentWidget(self.tree)

    def _open(self, index):
        path = Path(self.model.filePath(index))
        if path.suffix == ".pgscene":
            self.open_scene.emit(str(path))
        elif path.is_file():            # C#-файлы откроются в UniPy Studio, если она назначена в системе
            QDesktopServices.openUrl(QUrl.fromLocalFile(str(path)))
