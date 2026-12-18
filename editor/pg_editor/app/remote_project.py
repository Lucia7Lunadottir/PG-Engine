"""Команды пульта для окна «Проект» (оно на C#: engine/src/PG.Editor/ProjectFiles/ProjectWindow.cs).
Пути — от папки проекта («Models/Pony.glb»); сама папка проекта — пустая строка."""
from pathlib import Path

from . import project_menu
from . import project_shown
from .remote_base import RemoteError, command


class ProjectCommands:
    @property
    def _project(self):
        return self.window.files

    def _path(self, path):
        """Полный путь по пути от папки проекта; чужой путь — отказ."""
        link = self._project
        if link.root is None:
            raise RemoteError("no project is open")
        full = (link.root / str(path)).resolve() if str(path) else link.root
        if not link.inside(full):
            raise RemoteError(f"{path} is outside the project")
        return full

    def _paths(self, paths):
        return [self._path(path) for path in paths]

    @command
    def project_state(self):
        """What the Project window shows: the folder tree, the files of the open folder (or what the search found), the selection, the look."""
        return self._project.state()

    @command
    def project_enter(self, path):
        """Open a folder ("" — the project folder itself). No such folder — an error (the path typed in the Project window turns red)."""
        full = self._path(path)
        if not full.is_dir():
            raise RemoteError(f"no folder {path}")
        self._project.enter(full)

    @command
    def project_toggle(self, path):
        """Expand or collapse a folder in the tree on the left."""
        self._project.toggle(self._path(path))

    @command
    def project_look(self, search=None, sort=None, tiles=None, size=None):
        """How files are shown: search — text to find in the whole project, sort — name, type or date, tiles — tiles or a list, size — the tile picture size."""
        values = {"search": search, "tiles": tiles}
        if sort is not None and sort not in project_shown.SORTS:
            raise RemoteError(f"no sort {sort}: {', '.join(project_shown.SORTS)}")
        values["sort"] = sort
        values["size"] = None if size is None else max(32, min(96, int(size)))
        self._project.look(**{name: value for name, value in values.items() if value is not None})

    @command
    def project_select(self, paths, clicked=None):
        """Select files and folders; clicked — the one that was clicked (its settings are shown)."""
        self._project.select(self._paths(paths), None if clicked is None else self._path(clicked))

    @command
    def project_open(self, path):
        """Open a file or a folder, as a double click does."""
        self._project.open(self._path(path))

    @command
    def project_rename(self, path, name):
        """Rename a file or a folder; the extension is kept. Returns the new path, or "" if the name does not fit."""
        target = self._project.names.apply(self._path(path), str(name))
        return project_shown.relative(target, self._project.root) if target else ""

    @command
    def project_named(self):
        """The name field was closed (accepted or cancelled): a file that was just created now shows its settings."""
        self._project.names.done()

    @command
    def project_menu(self, path=None):
        """The context menu for a file or a folder (none — an empty place): items {title, do, arg, on, items}."""
        return project_menu.items(self._project, None if path is None else self._path(path))

    @command
    def project_do(self, do, arg="", path=None):
        """Run a menu item or a key: folder, scene, material… (create), rename, convert, copy, cut, paste, delete, show."""
        if not project_menu.run(self._project, str(do), str(arg), None if path is None else self._path(path)):
            raise RemoteError(f"no action {do}")

    @command
    def project_move(self, paths, folder):
        """Move files and folders into a folder (dragging inside the window); references follow."""
        self._project.ops.move(self._paths(paths), self._path(folder))

    @command
    def project_drop(self, files, folder):
        """Files were dropped on a folder: files from outside are brought into the project, the project's own files are moved there."""
        link, target = self._project, self._path(folder)
        paths = [Path(file).resolve() for file in files]
        own = [path for path in paths if link.inside(path)]
        foreign = [str(path) for path in paths if not link.inside(path)]
        if own:
            link.ops.move(own, target)
        if foreign:
            link.files_dropped.emit(foreign, str(target))

    @command
    def project_drop_entities(self, ids):
        """Scene objects were dropped into the window: make a prefab of them."""
        self._project.entity_dropped.emit([str(item_id) for item_id in ids])

    @command
    def project_carry(self, paths):
        """Files were dragged out of the window: the editor carries them on (into the scene, an Inspector field…)."""
        self._project.carry(self._paths(paths))
