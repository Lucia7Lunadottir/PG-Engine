"""Файлы проекта."""
from pathlib import Path

from PyQt6.QtCore import Qt, QUrl, pyqtSignal
from PyQt6.QtGui import QDesktopServices, QFileSystemModel
from PyQt6.QtWidgets import QAbstractItemView, QLabel, QMenu, QStackedLayout, QTreeView, QWidget

from ..kit import call, tr


def free_path(folder, name):
    """Имя, которого ещё нет: «Папка», «Папка 2», «Папка 3»…"""
    path, number = Path(folder) / name, 2
    while path.exists():
        path, number = Path(folder) / f"{name} {number}", number + 1
    return path


class ProjectPanel(QWidget):
    open_scene = pyqtSignal(str)
    place_prefab = pyqtSignal(str)
    failed = pyqtSignal(str)

    def __init__(self):
        super().__init__()
        self.root, self.model = None, None
        self.empty, self.tree = QLabel(), QTreeView()
        self.empty.setObjectName("hint")
        self.empty.setWordWrap(True)
        self.empty.setMargin(16)
        call(self.empty.setText, tr("project.none"))
        self.tree.setHeaderHidden(True)
        self.tree.setDragEnabled(True)          # префаб можно перетащить в сцену
        self.tree.setDragDropMode(QAbstractItemView.DragDropMode.DragOnly)
        self.tree.setDefaultDropAction(Qt.DropAction.CopyAction)
        self.tree.setEditTriggers(QAbstractItemView.EditTrigger.EditKeyPressed)     # F2
        self.tree.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        self.tree.customContextMenuRequested.connect(self._menu)
        self.tree.doubleClicked.connect(self._open)
        self.stack = QStackedLayout(self)
        self.stack.addWidget(self.empty)
        self.stack.addWidget(self.tree)

    def set_root(self, folder):
        self.root = Path(folder)
        if self.model is None:
            self.model = QFileSystemModel(self)
            self.model.setReadOnly(False)       # переименование по F2
            self.tree.setModel(self.model)
            for column in (1, 2, 3):
                self.tree.hideColumn(column)
        self.tree.setRootIndex(self.model.setRootPath(str(folder)))
        self.stack.setCurrentWidget(self.tree)

    def _open(self, index):
        path = Path(self.model.filePath(index))
        if path.suffix == ".pgscene":
            self.open_scene.emit(str(path))
        elif path.suffix == ".pgprefab":
            self.place_prefab.emit(str(path))
        elif path.is_file():            # C#-файлы откроются в UniPy Studio, если она назначена в системе
            QDesktopServices.openUrl(QUrl.fromLocalFile(str(path)))

    def new_folder(self, where):
        path = free_path(where, str(tr("folder.name")))
        try:
            path.mkdir()
        except OSError as error:
            self.failed.emit(str(error))
            return None
        return path

    def _menu(self, pos):
        index = self.tree.indexAt(pos)
        path = Path(self.model.filePath(index)) if index.isValid() else self.root
        menu = QMenu(self)
        menu.addAction(str(tr("folder.new")), lambda: self.new_folder(path if path.is_dir() else path.parent))
        if index.isValid():
            menu.addAction(str(tr("edit.rename")), lambda: self.tree.edit(index))
        menu.addAction(str(tr("project.show")), lambda: QDesktopServices.openUrl(
            QUrl.fromLocalFile(str(path if path.is_dir() else path.parent))))
        menu.exec(self.tree.viewport().mapToGlobal(pos))
