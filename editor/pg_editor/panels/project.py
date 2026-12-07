"""Файлы проекта: плиткой или списком, с сортировкой."""
from pathlib import Path

from PyQt6.QtCore import QEvent, QSize, Qt, QTimer, QUrl, pyqtSignal
from PyQt6.QtGui import QAction, QDesktopServices, QFileSystemModel
from PyQt6.QtWidgets import (QAbstractItemView, QComboBox, QHBoxLayout, QLabel, QListView, QMenu, QStackedWidget,
                             QToolButton, QTreeView, QVBoxLayout, QWidget)

from ..core.mime import ENTITY
from ..kit import call, qt, tr
from ..widgets.file_icons import FileIcons
from ..widgets.icons import set_icon

SORTS = {"name": (0, Qt.SortOrder.AscendingOrder), "type": (2, Qt.SortOrder.AscendingOrder),
         "date": (3, Qt.SortOrder.DescendingOrder)}


CONVERTIBLE = (".blend", ".fbx", ".obj")       # превращает в .glb Blender


def free_path(folder, name, suffix=""):
    """Имя, которого ещё нет: «Папка», «Папка 2», «Папка 3»…"""
    path, number = Path(folder) / f"{name}{suffix}", 2
    while path.exists():
        path, number = Path(folder) / f"{name} {number}{suffix}", number + 1
    return path


class ProjectPanel(QWidget):
    open_scene = pyqtSignal(str)
    place_prefab = pyqtSignal(str)
    script_requested = pyqtSignal(str)
    open_script = pyqtSignal(str)
    picked = pyqtSignal(str)                    # щёлкнули по файлу
    files_dropped = pyqtSignal(list, str)       # файлы снаружи, в какую папку
    place_model = pyqtSignal(str)
    convert_requested = pyqtSignal(str)
    material_requested = pyqtSignal(str)
    entity_dropped = pyqtSignal()
    failed = pyqtSignal(str)

    def __init__(self):
        super().__init__()
        self.root = self.folder = None
        self.model = QFileSystemModel(self)
        self._icons()
        qt.on_theme_change(lambda _theme: self._icons())
        self.model.setReadOnly(False)           # переименование по F2
        self.tree, self.tiles, self.empty = QTreeView(), QListView(), QLabel()
        self.views, self.stack = QStackedWidget(), QStackedWidget()
        self.empty.setObjectName("hint")
        self.empty.setWordWrap(True)
        self.empty.setMargin(16)
        call(self.empty.setText, tr("project.none"))
        self._setup_views()
        page = QWidget()
        column = QVBoxLayout(page)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._bar())
        column.addWidget(self.views)
        self.stack.addWidget(self.empty)
        self.stack.addWidget(page)
        outer = QVBoxLayout(self)
        outer.setContentsMargins(0, 0, 0, 0)
        outer.addWidget(self.stack)
        self.tiles_action.setChecked(True)

    def eventFilter(self, watched, event):
        kinds = QEvent.Type
        if event.type() in (kinds.DragEnter, kinds.DragMove, kinds.Drop) and self._is_foreign(event):
            event.setDropAction(Qt.DropAction.CopyAction)
            event.accept()
            if event.type() == kinds.Drop:
                view = self.tiles if watched is self.tiles.viewport() else self.tree
                self.files_dropped.emit([u.toLocalFile() for u in event.mimeData().urls()], str(self._folder_at(view, event.position().toPoint())))
            return True
        if event.type() in (kinds.DragEnter, kinds.DragMove, kinds.Drop) and event.mimeData().hasFormat(ENTITY):
            event.setDropAction(Qt.DropAction.CopyAction)       # не Move: иначе дерево сцены удалит строку
            event.accept()
            if event.type() == kinds.Drop:
                QTimer.singleShot(0, self.entity_dropped.emit)  # когда перетаскивание совсем закончится
            return True
        return super().eventFilter(watched, event)

    def _is_foreign(self, event):
        """Файлы из проводника, а не из самой этой панели."""
        paths = [Path(u.toLocalFile()) for u in event.mimeData().urls() if u.isLocalFile()]
        return bool(self.root and paths) and not any(p.is_relative_to(self.root) for p in paths)

    def _folder_at(self, view, pos):
        index = view.indexAt(pos)
        path = Path(self.model.filePath(index)) if index.isValid() else (self.folder if view is self.tiles else self.root)
        return path if path.is_dir() else path.parent

    def _icons(self):
        self.icons = FileIcons()                # храним сами: модель её не держит
        self.model.setIconProvider(self.icons)

    def _setup_views(self):
        self.tree.setHeaderHidden(True)
        self.tree.setModel(self.model)
        for column in (1, 2, 3):
            self.tree.hideColumn(column)
        self.tiles.setModel(self.model)
        self.tiles.setViewMode(QListView.ViewMode.IconMode)
        self.tiles.setResizeMode(QListView.ResizeMode.Adjust)
        self.tiles.setMovement(QListView.Movement.Static)
        self.tiles.setUniformItemSizes(True)
        self.tiles.setWordWrap(True)
        self.tiles.setIconSize(QSize(48, 48))
        self.tiles.setGridSize(QSize(116, 100))
        for view in (self.tree, self.tiles):
            view.setEditTriggers(QAbstractItemView.EditTrigger.EditKeyPressed)
            view.setDragEnabled(True)           # префаб можно перетащить в сцену
            view.setDragDropMode(QAbstractItemView.DragDropMode.DragOnly)
            view.setDefaultDropAction(Qt.DropAction.CopyAction)
            view.viewport().setAcceptDrops(True)        # а объект из дерева сцены — сюда: станет префабом
            view.viewport().installEventFilter(self)
            view.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
            view.customContextMenuRequested.connect(lambda pos, v=view: self._menu(v, pos))
            view.clicked.connect(lambda index: self.picked.emit(self.model.filePath(index)))
            view.doubleClicked.connect(lambda index, v=view: self._open(v, index))
            self.views.addWidget(view)

    def _bar(self):
        row = QHBoxLayout()
        row.setContentsMargins(10, 8, 10, 8)
        row.setSpacing(10)
        self.up, self.where, self.sort = QToolButton(), QLabel(), QComboBox()
        set_icon(self.up, "up")
        call(self.up.setToolTip, tr("project.up"))
        self.up.clicked.connect(lambda: self.enter(self.folder.parent))
        for name in SORTS:
            call(self.sort.addItem, tr(f"project.sort_{name}"), name)
        call(self.sort.setToolTip, tr("project.sort"))
        self.sort.activated.connect(lambda i: self._sort(self.sort.itemData(i)))
        self.tiles_action = QAction(self, checkable=True)
        set_icon(self.tiles_action, "grid")
        call(self.tiles_action.setToolTip, tr("project.tiles"))
        self.tiles_action.toggled.connect(self._show_tiles)
        tiles = QToolButton()
        tiles.setObjectName("tool")
        tiles.setDefaultAction(self.tiles_action)
        row.addWidget(self.up)
        row.addWidget(self.where, 1)
        row.addWidget(self.sort)
        row.addWidget(tiles)
        return row

    def _sort(self, name):
        self.model.sort(*SORTS[name])

    def _show_tiles(self, on):
        self.views.setCurrentWidget(self.tiles if on else self.tree)
        self.up.setVisible(on)
        self.where.setVisible(on)

    # --- папки ----------------------------------------------------------------
    def set_root(self, folder):
        self.root = Path(folder).resolve()
        self.tree.setRootIndex(self.model.setRootPath(str(self.root)))
        self._sort("name")
        self.enter(self.root)
        self.stack.setCurrentIndex(1)

    def enter(self, folder):
        """Открыть папку плиткой; выше папки проекта не поднимаемся."""
        folder = Path(folder)
        if folder != self.root and self.root not in folder.parents:
            return
        self.folder = folder
        self.tiles.setRootIndex(self.model.index(str(folder)))
        self.where.setText(" / ".join((self.root.name, *folder.relative_to(self.root).parts)))
        self.up.setEnabled(folder != self.root)

    def new_folder(self, where):
        path = free_path(where, str(tr("folder.name")))
        try:
            path.mkdir()
        except OSError as error:
            self.failed.emit(str(error))
            return None
        return path

    def _open(self, view, index):
        path = Path(self.model.filePath(index))
        if path.is_dir():
            if view is self.tiles:
                self.enter(path)
        elif path.suffix == ".pgscene":
            self.open_scene.emit(str(path))
        elif path.suffix == ".pgprefab":
            self.place_prefab.emit(str(path))
        elif path.suffix == ".pgmat":
            self.picked.emit(str(path))
        elif path.suffix.lower() in (".glb", ".gltf"):
            self.place_model.emit(str(path))
        elif path.suffix.lower() in CONVERTIBLE:
            self.convert_requested.emit(str(path))
        elif path.suffix == ".cs":
            self.open_script.emit(str(path))
        else:
            QDesktopServices.openUrl(QUrl.fromLocalFile(str(path)))

    def _menu(self, view, pos):
        index, folder = view.indexAt(pos), self._folder_at(view, pos)
        path = Path(self.model.filePath(index)) if index.isValid() else folder
        menu = QMenu(self)
        menu.addAction(str(tr("folder.new")), lambda: self.new_folder(folder))
        menu.addAction(str(tr("material.new")), lambda: self.material_requested.emit(str(folder)))
        if path.suffix.lower() in CONVERTIBLE:
            menu.addAction(str(tr("model.convert")), lambda: self.convert_requested.emit(str(path)))
        menu.addAction(str(tr("scripts.new")), lambda: self.script_requested.emit(str(folder)))
        if index.isValid():
            menu.addAction(str(tr("edit.rename")), lambda: view.edit(index))
        menu.addAction(str(tr("project.show")), lambda: QDesktopServices.openUrl(QUrl.fromLocalFile(str(folder))))
        menu.exec(view.viewport().mapToGlobal(pos))
