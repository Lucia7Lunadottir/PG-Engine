"""Связывает вкладку «Шейдеры» с файлами .pgshader."""
from pathlib import Path

from PyQt6.QtCore import QObject, pyqtSignal

from ..core import asset_meta, schema, shader_files as files
from ..kit import tr
from ..panels.project.panel import free_path


class ShaderActions(QObject):
    made = pyqtSignal(str)          # создан файл: его надо назвать

    def __init__(self, doc, workspace, editor, show):
        """show() — переключиться на вкладку."""
        super().__init__(workspace)
        self.doc, self.workspace, self.editor, self.show, self.opened = doc, workspace, editor, show, set()
        workspace.project_opened.connect(self._opened)
        workspace.saving.connect(self._save)
        doc.changed.connect(lambda section, _ids: section == files.SECTION and self._learn())
        doc.loaded.connect(self._reopen)

    @property
    def project(self):
        return Path(self.workspace.project).resolve()

    def _opened(self, _folder):
        schema.SHADERS.clear()
        schema.SURFACES.clear()
        self.opened.clear()
        self.editor.previews.project = self.project
        self.editor.open_file("")
        for path in self.project.rglob(f"*{files.SUFFIX}"):
            try:
                files.learn(path.relative_to(self.project).as_posix(), files.load(path))
            except (OSError, ValueError):
                continue                    # скажем, когда его откроют

    def _learn(self):
        for key, nodes in files.by_file(self.doc.data[files.SECTION]).items():
            files.learn(key, nodes)

    def _reopen(self):
        """Открыли другую сцену: граф на вкладке остаётся."""
        key = self.editor.file
        self.opened.clear()
        self.editor.open_file("")
        if key and self.workspace.project and (self.project / key).exists():
            self._read(key)

    def _save(self):
        if not self.workspace.project:
            return
        nodes = files.by_file(self.doc.data[files.SECTION])
        for key in self.opened:
            files.save(self.project / key, nodes.get(key, {}))

    def _read(self, key):
        if key not in self.opened:
            try:
                self.doc.data[files.SECTION].update(files.with_file(files.load(self.project / key), key))
            except (OSError, ValueError) as error:
                return self.workspace.error("shader.bad", error)
            self.opened.add(key)
        self.editor.open_file(key)

    def open(self, path):
        self._read(Path(path).resolve().relative_to(self.project).as_posix())
        self.show()

    def new(self, folder):
        path = free_path(folder, str(tr("shader.name")), files.SUFFIX)
        nodes = files.starter()
        try:
            files.save(path, nodes)
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        files.learn(path.resolve().relative_to(self.project).as_posix(), nodes)
        self.made.emit(str(path))

    def renamed(self, old, new):
        """Файл или папку переименовали: открытые графы едут следом, иначе при сохранении вернулся бы старый файл."""
        def fresh(key):
            return asset_meta.relinked(key, old, new)
        items = self.doc.data[files.SECTION]
        for item in [i for i, v in items.items() if v.get("file") and fresh(v["file"]) != v["file"]]:
            items[item] = {**items[item], "file": fresh(items[item]["file"])}
        self.opened = {fresh(key) for key in self.opened}
        for store in (schema.SHADERS, schema.SURFACES):
            known = {fresh(key): fields for key, fields in store.items()}
            store.clear()
            store.update(known)
        if fresh(self.editor.file) != self.editor.file:
            self.editor.open_file(fresh(self.editor.file))
