"""Связывает окно «Проект» (оно на C#: engine/src/PG.Editor/ProjectFiles) с редактором: какая папка открыта, что выделено, поиск,
сортировка — и что окну показать. Файлы лежат на диске: связка следит за открытыми папками и сама говорит окну, что они
поменялись. Что делает двойной щелчок по файлу, решает OPENS: сигнал связки, а кто его обработает — app/window_wiring.py.

Соседи: копировать, вставить, удалить — app/project_ops.py; переименование — app/project_names.py; меню правой кнопки и
«Создать…» — app/project_menu.py; строки и картинки для окна — app/project_shown.py; команды окна — app/remote_project.py."""
from pathlib import Path

from PyQt6.QtCore import QFileSystemWatcher, QObject, QTimer, QUrl, pyqtSignal
from PyQt6.QtGui import QDesktopServices

from ..core import graph_kinds
from . import project_shown
from .project_names import ProjectNames
from .project_ops import FileOps
from .window_place import WindowPlace

CONVERTIBLE = (".blend", ".fbx", ".obj", ".pony")       # превращает в .glb Blender, а .pony — Pony Creator
# двойной щелчок по файлу: какой сигнал ProjectLink сработает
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
SETTLE = 120            # мс: файлы меняются пачкой (копирование папки) — окну говорим один раз, когда затихло


class ProjectLink(QObject):
    open_scene = pyqtSignal(str)
    place_prefab = pyqtSignal(str)
    script_requested = pyqtSignal(str)
    open_script = pyqtSignal(str)
    open_controller = pyqtSignal(str)
    open_shader = pyqtSignal(str)
    open_vfx = pyqtSignal(str)
    open_graph = pyqtSignal(str)                # свой вид графа ([GraphKind]): app/graphs.py KindGraphActions
    graph_requested = pyqtSignal(str, str)      # «Создать → Граф → вид»: папка, имя вида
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
    renamed = pyqtSignal(str, str, str)         # папка, прежнее имя, новое: app/renames.py везёт паспорт и чинит ссылки
    changed = pyqtSignal()                      # окну — перечитать

    def __init__(self):
        super().__init__()
        self.root = self.folder = None
        self.opened = set()                     # раскрытые папки в дереве слева
        self.search = ""
        self.sort = project_shown.SORTS[0]
        self.tiles = True
        self.size = 56                          # сторона картинки плитки
        self.selection = []                     # выделенные файлы и папки (полные пути)
        self.many = []                          # какие файлы сейчас правят вместе (picked_many)
        self.thumbs = project_shown.Thumbs(self)
        self.ops = FileOps(self)
        self.names = ProjectNames(self)
        self.host = WindowPlace()
        self.watch = QFileSystemWatcher(self)
        self.settle = QTimer(self, singleShot=True, interval=SETTLE, timeout=self.changed.emit)
        self.watch.directoryChanged.connect(lambda _folder: self.settle.start())
        self.thumbs.ready.connect(self.settle.start)
        self.ops.failed.connect(self.failed)
        self.ops.deleted.connect(self.deleted)
        self.ops.moved.connect(lambda *_: self.settle.start())

    # --- папки -----------------------------------------------------------------------------------------
    def set_root(self, folder):
        self.root = Path(folder).resolve()
        self.opened = set()
        self.search = ""
        self.enter(self.root)

    def inside(self, path):
        """Лежит ли путь в проекте (или это сама его папка)."""
        return self.root is not None and (path == self.root or self.root in path.parents)

    def enter(self, folder):
        """Открыть папку; выше папки проекта не поднимаемся."""
        folder = Path(folder)
        if not self.inside(folder):
            return
        self.folder = folder
        self.opened |= {parent for parent in folder.parents if self.inside(parent)}        # в дереве слева она видна
        self.selection = [path for path in self.selection if path.parent == folder]
        self._follow()
        self.changed.emit()

    def toggle(self, folder):
        """Раскрыть или свернуть папку в дереве слева."""
        self.opened ^= {Path(folder)}
        self._follow()
        self.changed.emit()

    def _follow(self):
        """Следить за папками, которые сейчас видно: открытая справа и раскрытые слева."""
        if self.root is None:
            return
        wanted = {str(path) for path in {self.root, self.folder, *self.opened} if path.is_dir()}
        now = set(self.watch.directories())
        if now - wanted:
            self.watch.removePaths(sorted(now - wanted))
        if wanted - now:
            self.watch.addPaths(sorted(wanted - now))

    def reveal(self, path):
        """Показать файл: открыть его папку и выделить."""
        path = Path(path).resolve()
        self.selection = [path]
        self.names.asked += 1                   # окно прокрутит к нему
        self.enter(path.parent)

    def point(self, path):
        """Показать файл, где бы он ни был."""
        self.search = ""
        self.reveal(path)

    def rename(self, path):
        """Файл только что создан: показать его и сразу дать назвать."""
        self.point(path)
        self.names.start(Path(path).resolve(), fresh=True)

    def new_folder(self, where):
        return self.names.new_folder(Path(where))

    # --- вид ---------------------------------------------------------------------------------------------
    def look(self, **values):
        """Поиск (search), сортировка (sort), плитки или список (tiles), размер плиток (size)."""
        for name, value in values.items():
            setattr(self, name, value)
        self.changed.emit()

    def listed(self):
        """Что показано справа: файлы открытой папки или найденное по всему проекту."""
        if self.root is None:
            return []
        paths = project_shown.found(self.root, self.search.strip()) if self.search.strip() else project_shown.entries(self.folder)
        return project_shown.ordered(paths, self.sort)

    def state(self):
        """Всё, что показывает окно; без проекта — пусто (окно покажет подсказку)."""
        if self.root is None:
            return {"root": "", "folder": "", "where": "", "up": False, "tree": [], "files": [], "search": "", "sort": self.sort,
                    "tiles": self.tiles, "size": self.size, "selected": [], "rename": "", "fresh": False, "asked": 0}
        where = " / ".join((self.root.name, *self.folder.relative_to(self.root).parts))
        selected = [project_shown.relative(path, self.root) for path in self.selection if path.exists()]
        return {"root": self.root.name, "folder": project_shown.relative(self.folder, self.root), "where": where, "up": self.folder != self.root,
                "tree": project_shown.folder_rows(self.root, self.opened), "files": project_shown.file_rows(self.listed(), self.root, self.thumbs),
                "search": self.search, "sort": self.sort, "tiles": self.tiles, "size": self.size, "selected": selected,
                "rename": project_shown.relative(self.names.renaming, self.root) if self.names.renaming else "", "fresh": self.names.fresh is not None,
                "asked": self.names.asked}

    # --- выделить и открыть ----------------------------------------------------------------------------
    def select(self, paths, clicked=None):
        """Выделили файлы. Несколько файлов — picked_many («Свойства» правят их вместе); щёлкнули по одному — picked."""
        self.selection = [Path(path) for path in paths]
        files = [path for path in self.selection if path.is_file()]
        if len(files) > 1 and files != self.many:
            self.many = files
            self.picked_many.emit([str(file) for file in files])
        elif len(files) <= 1:
            self.many = []
            if clicked is not None:
                self.picked.emit(str(clicked))
        self.changed.emit()

    def open(self, path):
        """Двойной щелчок: папку — открыть, файл — тем, что для него назначено (OPENS), прочее — программой системы."""
        path = Path(path)
        if path.is_dir():
            self.search = ""
            self.enter(path)
        elif signal := OPENS.get(path.suffix.lower()):
            getattr(self, signal).emit(str(path))
        elif graph_kinds.by_suffix(path.suffix) is not None:          # свой вид графа ([GraphKind]): вкладка «Граф»
            self.open_graph.emit(str(path))
        else:
            QDesktopServices.openUrl(QUrl.fromLocalFile(str(path)))

    def carry(self, paths):
        """Файлы унесли за край «Проекта»: дальше их несёт редактор — в сцену, в поле «Свойств», в другое окно."""
        view = getattr(self.host, "view", None)
        if view is not None and paths:
            picture = self.thumbs.of(Path(paths[0])) or project_shown.icon(Path(paths[0]))      # что несут — картинкой у курсора
            QTimer.singleShot(0, lambda: view.carry_files([str(path) for path in paths], picture))
