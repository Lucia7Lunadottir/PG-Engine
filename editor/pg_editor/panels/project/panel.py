"""Файлы проекта: плиткой или списком, с сортировкой."""
from pathlib import Path

from PyQt6 import sip
from PyQt6.QtCore import QSize, Qt, QTimer, QUrl, pyqtSignal
from PyQt6.QtGui import QAction, QDesktopServices
from PyQt6.QtWidgets import (QAbstractItemView, QComboBox, QHBoxLayout, QLabel, QLineEdit, QMenu, QSlider, QSplitter, QStackedWidget,
                             QToolButton, QTreeView, QVBoxLayout, QWidget)

from ...kit import call, tr
from ...widgets.file_icons import FileIcons
from ...widgets.icons import on_theme, set_icon
from ...widgets.thumbnails import Thumbnails
from .drop_mark import DropMark, MarkingDelegate
from .drops import ProjectDrops
from .file_ops import FileOps, free_path
from .new_menu import fill_new
from .selection import FileSelection
from .tree import FolderTree, ProjectModel
from .views import RenameDelegate, TileView

SORTS = {"name": (0, Qt.SortOrder.AscendingOrder), "type": (2, Qt.SortOrder.AscendingOrder),
         "date": (3, Qt.SortOrder.DescendingOrder)}


SERVICE = (".meta", ".pgmodel")
CONVERTIBLE = (".blend", ".fbx", ".obj", ".pony")       # превращает в .glb Blender, а .pony — Pony Creator
# двойной щелчок по файлу: какой сигнал ProjectPanel сработает
OPENS = {".pgscene": "open_scene", ".pgtimeline": "open_timeline", ".pgprefab": "place_prefab", ".pgshader": "open_shader", ".pgvfx": "open_vfx", ".pglogic": "open_logic", ".prefab": "open_unity", ".cs": "open_script", ".pgsl": "open_script", **dict.fromkeys((".pgmat", ".pgdata"), "picked"),
         **dict.fromkeys((".glb", ".gltf"), "place_model"), **dict.fromkeys(CONVERTIBLE, "convert_requested"), ".pony": "pony_requested", **dict.fromkeys((".pgcontroller", ".controller"), "open_controller"),
         **dict.fromkeys((".html", ".htm"), "open_page")}


class ProjectPanel(QWidget):
    open_scene = pyqtSignal(str)
    place_prefab = pyqtSignal(str)
    script_requested = pyqtSignal(str)
    open_script = pyqtSignal(str)
    open_controller = pyqtSignal(str)
    open_shader = pyqtSignal(str)
    open_vfx = pyqtSignal(str)
    open_timeline = pyqtSignal(str)
    timeline_requested = pyqtSignal(str)
    open_unity = pyqtSignal(str)
    open_page = pyqtSignal(str)
    shader_requested = pyqtSignal(str)
    vfx_requested = pyqtSignal(str)
    logic_requested, open_logic = pyqtSignal(str), pyqtSignal(str)        # «Логика» (Blueprint): app/logic.py
    picked = pyqtSignal(str)                    # щёлкнули по файлу
    deleted = pyqtSignal(str)                   # удалили файл (полный путь): app/logic.py убирает собранный C# графа
    picked_many = pyqtSignal(list)              # выделили несколько файлов (Ctrl, Shift): править вместе
    files_dropped = pyqtSignal(list, str)       # файлы снаружи, в какую папку
    place_model, pony_requested = pyqtSignal(str), pyqtSignal(str)       # .pony — в окне Pony Creator: app/pony_watch.py
    convert_requested = pyqtSignal(str)
    material_requested = pyqtSignal(str)
    data_requested = pyqtSignal(str, str)       # в какой папке, какого класса
    entity_dropped = pyqtSignal(list)           # объекты сцены: сделать префаб
    failed = pyqtSignal(str)

    def __init__(self):
        super().__init__()
        self.root = self.folder = None
        self.fresh = None                       # только что созданный файл, которому дают имя
        self.model = ProjectModel(self)
        self.thumbnails = Thumbnails(self)
        self.model.rowsInserted.connect(self._hide_service)
        self.model.fileRenamed.connect(self._renamed)
        self.thumbnails.ready.connect(self._thumbnail)
        self.folders = FolderTree()
        self.folders.entered.connect(self.enter)
        self._icons()
        on_theme(self, lambda me: me._icons())
        self.model.setReadOnly(False)           # переименование по F2
        self.tree, self.tiles, self.empty = QTreeView(), TileView(), QLabel()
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
        self.split = QSplitter()
        self.split.addWidget(self.folders)
        self.split.addWidget(self.views)
        self.split.setSizes([190, 700])
        self.split.setStretchFactor(1, 1)
        column.addWidget(self.split)
        self.stack.addWidget(self.empty)
        self.stack.addWidget(page)
        outer = QVBoxLayout(self)
        outer.setContentsMargins(0, 0, 0, 0)
        outer.addWidget(self.stack)
        self.tiles_action.setChecked(True)

    def folder_of(self, view):
        """Куда вставлять: в плитках — открытая папка, в дереве — выделенная папка или папка выделенного файла."""
        chosen = self.ops.selected(view) if view is self.tree else []
        return (chosen[0] if chosen[0].is_dir() else chosen[0].parent) if chosen else (self.folder or self.root)

    def _folder_at(self, view, pos):
        index = view.indexAt(pos)
        path = Path(view.model().filePath(index)) if index.isValid() else (self.folder if view is self.tiles else self.root)
        return path if path.is_dir() else path.parent

    def _hide_service(self, parent, first, last):
        """Паспорта файлов нужны движку, а не глазам."""
        for row in range(first, last + 1):
            if self.model.fileName(self.model.index(row, 0, parent)).endswith(SERVICE):
                self.tree.setRowHidden(row, parent, True)
                if self.model.filePath(parent) == str(self.folder):
                    self.tiles.setRowHidden(row, True)

    def _thumbnail(self, path):
        index = self.model.index(path)
        if index.isValid():
            self.model.refresh_icon(index)

    def _icons(self):
        self.icons = FileIcons(self.thumbnails)                # храним сами: модель её не держит
        self.model.setIconProvider(self.icons)

    def _setup_views(self):
        self.tree.setHeaderHidden(True)
        self.tree.setModel(self.model)
        for column in (1, 2, 3):
            self.tree.hideColumn(column)
        self.tiles.setModel(self.model)
        self.resize_tiles(56)
        mark = DropMark(self)
        self.drops, self.selection = ProjectDrops(self, mark), FileSelection(self)
        self.drops.watch(self.folders)          # и на папку слева можно бросить
        self.folders.setItemDelegate(MarkingDelegate(self.folders, mark))
        self.drops.files.connect(lambda paths, place: self.files_dropped.emit(paths, str(self._folder_at(*place))))
        self.drops.entities.connect(self.entity_dropped)
        self.ops = FileOps(self)                # копировать, вырезать, вставить, удалить, переложить мышью
        self.ops.failed.connect(self.failed)
        self.ops.deleted.connect(self.deleted)
        self.drops.inside.connect(lambda paths, place: self.ops.move(paths, self._folder_at(*place)))
        for view in (self.tree, self.tiles):
            view.setEditTriggers(QAbstractItemView.EditTrigger.EditKeyPressed)
            view.setDragEnabled(True)           # префаб можно перетащить в сцену
            view.setDragDropMode(QAbstractItemView.DragDropMode.DragOnly)
            view.setDefaultDropAction(Qt.DropAction.CopyAction)
            self.drops.watch(view)              # а объект из дерева сцены — сюда: станет префабом
            self.ops.attach(view)
            view.setItemDelegate(RenameDelegate(view, mark))
            self.selection.attach(view)
            view.itemDelegate().finished.connect(self._named)
            view.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
            view.customContextMenuRequested.connect(lambda pos, v=view: self._menu(v, pos))
            view.doubleClicked.connect(lambda index, v=view: self._open(v, index))
            self.views.addWidget(view)

    def _bar(self):
        row = QHBoxLayout()
        row.setContentsMargins(8, 4, 8, 4)
        row.setSpacing(8)
        self.up, self.where, self.sort, self.search, size = QToolButton(), QLabel(), QComboBox(), QLineEdit(), QSlider(Qt.Orientation.Horizontal)
        self.search.setClearButtonEnabled(True)
        self.search.setMaximumWidth(240)
        call(self.search.setPlaceholderText, tr("hierarchy.search"))
        self.search.textChanged.connect(self._find)
        size.setRange(32, 96)
        size.setValue(56)
        size.setFixedWidth(90)
        size.valueChanged.connect(self.resize_tiles)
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
        row.addWidget(self.search)
        row.addWidget(self.sort)
        row.addWidget(tiles)
        row.addWidget(size)
        return row

    def resize_tiles(self, size):
        self.tiles.setIconSize(QSize(size, size))
        self.tiles.setGridSize(QSize(size + 56, size + 50))
        self.tiles.doItemsLayout()              # размер плитки берётся из сетки (RenameDelegate.sizeHint): пересчитать сейчас

    def _find(self, text):
        """Поиск по всему проекту: показывает список."""
        text = text.strip()
        self.model.setNameFilters([f"*{text}*"] if text else [])
        self.model.setNameFilterDisables(False)
        self.views.setCurrentWidget(self.tree if text else self.tiles if self.tiles_action.isChecked() else self.tree)
        if text:
            self.tree.expandAll()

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
        self.folders.set_root(self.root)
        self._sort("name")
        self.enter(self.root)
        self.stack.setCurrentIndex(1)

    def enter(self, folder):
        """Открыть папку плиткой; выше папки проекта не поднимаемся."""
        folder = Path(folder)
        if folder != self.root and self.root not in folder.parents:
            return
        self.folder = folder
        self.folders.show_folder(folder)
        self.tiles.setRootIndex(self.model.index(str(folder)))
        index = self.model.index(str(folder))
        if rows := self.model.rowCount(index):
            self._hide_service(index, 0, rows - 1)
        self.where.setText(" / ".join((self.root.name, *folder.relative_to(self.root).parts)))
        self.up.setEnabled(folder != self.root)

    def reveal(self, path):
        """Показать файл: открыть его папку и выделить."""
        path = Path(path).resolve()
        self.enter(path.parent)
        index = self.model.index(str(path))
        for view in (self.tiles, self.tree):
            view.setCurrentIndex(index)
            view.scrollTo(index)

    def point(self, path):
        """Показать файл, где бы он ни был."""
        self.search.clear()
        self.reveal(path)

    def rename(self, path):
        """Файл только что создан: показать его и сразу дать назвать."""
        self.point(path)
        self.fresh, view = str(Path(path).resolve()), self.views.currentWidget()
        view.setFocus()
        QTimer.singleShot(0, lambda: sip.isdeleted(self) or view.edit(self.model.index(self.fresh or "")))     # панель могли закрыть

    def _named(self):
        """Имя дали или нажали Esc: теперь можно показать настройки файла."""
        if self.fresh:
            path, self.fresh = self.fresh, None
            QTimer.singleShot(0, lambda: sip.isdeleted(self) or (self.reveal(path), self.picked.emit(path)))

    def _renamed(self, folder, old, new):
        if self.fresh == str(Path(folder) / old):
            self.fresh = str(Path(folder) / new)

    def new_folder(self, where):
        path = free_path(where, str(tr("folder.name")))
        try:
            path.mkdir()
        except OSError as error:
            self.failed.emit(str(error))
            return None
        self.rename(path)
        return path

    def _open(self, view, index):
        path = Path(self.model.filePath(index))
        if path.is_dir():
            if view is self.tiles:
                self.enter(path)
        elif signal := OPENS.get(path.suffix.lower()):
            getattr(self, signal).emit(str(path))
        else:
            QDesktopServices.openUrl(QUrl.fromLocalFile(str(path)))

    def _menu(self, view, pos):
        index, folder = view.indexAt(pos), self._folder_at(view, pos)
        path = Path(self.model.filePath(index)) if index.isValid() else folder
        menu = QMenu(self)
        fill_new(menu, self, folder)
        if path.suffix.lower() in CONVERTIBLE:
            menu.addAction(str(tr("model.convert_pony" if path.suffix.lower() == ".pony" else "model.convert")), lambda: self.convert_requested.emit(str(path)))
        if index.isValid():
            menu.addAction(str(tr("edit.rename")), lambda: view.edit(index))
        self.ops.fill_menu(menu, view, folder)
        menu.addAction(str(tr("project.show")), lambda: QDesktopServices.openUrl(QUrl.fromLocalFile(str(folder))))
        menu.exec(view.viewport().mapToGlobal(pos))
