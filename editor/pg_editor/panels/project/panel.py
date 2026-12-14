"""«Проект» (Project): файлы плиткой или списком, с сортировкой и поиском.

Как собраны виды и полоска сверху — panel_parts.py; копировать, вставить, удалить — file_ops.py;
перетаскивание — drops.py; «Создать…» — new_menu.py. Здесь — открыть, переименовать, перейти в папку.
Что делает двойной щелчок по файлу, решает OPENS: сигнал панели, а кто его обработает — app/window_wiring.py.
"""
from pathlib import Path

from PyQt6 import sip
from PyQt6.QtCore import QSize, Qt, QTimer, QUrl, pyqtSignal
from PyQt6.QtGui import QDesktopServices
from PyQt6.QtWidgets import QLabel, QMenu, QSplitter, QStackedWidget, QTreeView, QVBoxLayout, QWidget

from ...kit import call, tr
from ...widgets.file_icons import FileIcons
from ...widgets.icons import on_theme
from ...widgets.thumbnails import Thumbnails
from .file_ops import free_path
from .new_menu import fill_new
from .tree import FolderTree, ProjectModel
from .panel_parts import SORTS, build_bar, setup_views
from .views import TileView

SERVICE = (".meta", ".pgmodel")
CONVERTIBLE = (".blend", ".fbx", ".obj", ".pony")       # превращает в .glb Blender, а .pony — Pony Creator
# двойной щелчок по файлу: какой сигнал ProjectPanel сработает
OPENS = {
    ".pgscene": "open_scene",
    ".pgtimeline": "open_timeline",
    ".pgprefab": "place_prefab",
    ".pgshader": "open_shader",
    ".pgvfx": "open_vfx",
    ".pglogic": "open_logic",
    ".prefab": "open_unity",
    ".cs": "open_script",
    ".pgsl": "open_script",
    ".pgmat": "picked",
    ".pgdata": "picked",
    ".glb": "place_model",
    ".gltf": "place_model",
    **dict.fromkeys(CONVERTIBLE, "convert_requested"),
    ".pony": "pony_requested",             # не запекать молча, а открыть в Pony Creator
    ".pgcontroller": "open_controller",
    ".controller": "open_controller",
    ".html": "open_page",
    ".htm": "open_page",
}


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
    # «Логика» (Blueprint): app/logic.py
    logic_requested = pyqtSignal(str)
    open_logic = pyqtSignal(str)
    picked = pyqtSignal(str)                    # щёлкнули по файлу
    deleted = pyqtSignal(str)                   # удалили файл (полный путь): app/logic.py убирает собранный C# графа
    picked_many = pyqtSignal(list)              # выделили несколько файлов (Ctrl, Shift): править вместе
    files_dropped = pyqtSignal(list, str)       # файлы снаружи, в какую папку
    # .pony — в окне Pony Creator: app/pony_watch.py
    place_model = pyqtSignal(str)
    pony_requested = pyqtSignal(str)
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
        self.tree = QTreeView()
        self.tiles = TileView()
        self.empty = QLabel()
        self.views = QStackedWidget()
        self.stack = QStackedWidget()
        self.empty.setObjectName("hint")
        self.empty.setWordWrap(True)
        self.empty.setMargin(16)
        call(self.empty.setText, tr("project.none"))
        setup_views(self)
        self._assemble()
        self.tiles_action.setChecked(True)

    def _assemble(self):
        """Сложить окно: полоска сверху, слева папки, справа файлы; без проекта — подсказка вместо всего."""
        page = QWidget()
        column = QVBoxLayout(page)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(build_bar(self))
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
        self.fresh = str(Path(path).resolve())
        view = self.views.currentWidget()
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
        index = view.indexAt(pos)
        folder = self._folder_at(view, pos)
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
