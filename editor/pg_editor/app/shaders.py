"""Связывает вкладку «Шейдеры» с файлами .pgshader."""
from pathlib import Path

from PyQt6.QtCore import QObject

from ..core import schema, shader_files as files
from ..core.document import write_file
from ..kit import tr
from ..panels.project.panel import free_path


class ShaderActions(QObject):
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
        self.opened.clear()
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
        """Новый шейдер и рядом — материал с ним, чтобы сразу бросить на объект."""
        path = free_path(folder, str(tr("shader.name")), files.SUFFIX)
        material = free_path(folder, path.stem, ".pgmat")
        try:
            files.save(path, files.starter())
            write_file(material, {**schema.defaults(schema.MATERIAL), "Shader": path.resolve().relative_to(self.project).as_posix()})
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        self.open(path)
        self._learn()
