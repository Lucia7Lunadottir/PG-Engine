"""Связывает окно «Анимация» с файлами проекта и движком."""
from pathlib import Path

from PyQt6.QtCore import QObject

from ..core import anim_clip as ac, component_ops, glb
from ..core.document import write_file
from ..kit import tr
from ..panels.project.panel import free_path


class AnimationActions(QObject):
    def __init__(self, doc, workspace, panel, viewport, engine):
        super().__init__(workspace)
        self.doc, self.workspace, self.panel, self.viewport, self.engine = doc, workspace, panel, viewport, engine
        workspace.project_opened.connect(self._opened)
        workspace.saving.connect(self._save)
        panel.new_wanted.connect(self.new)
        panel.open_wanted.connect(self.open)
        panel.preview.connect(self._preview)
        panel.info_wanted.connect(self._ask)
        if engine:
            engine.clip.connect(panel.told)

    def _opened(self, folder):
        self.panel.project = Path(folder)
        self.panel.open("")

    def _save(self):
        if self.workspace.project:
            for key, clip in self.doc.data["clips"].items():
                write_file(Path(self.workspace.project) / key, clip)

    def open(self, key):
        """Прочитать свой клип в документ: дальше он правится с Ctrl+Z."""
        if key in self.doc.data["clips"]:
            return
        try:
            self.doc.data["clips"][key] = ac.load(Path(self.workspace.project) / key)
        except (OSError, ValueError) as error:
            self.workspace.error("anim.bad", error)

    def new(self):
        """Новый клип: сразу открыт и выбран у объекта."""
        if not self.workspace.project:
            return self.workspace.explain("assets.no_project")
        folder = Path(self.workspace.project) / "Animations"
        path = free_path(folder, str(tr("anim.name")), ac.SUFFIX)
        try:
            folder.mkdir(exist_ok=True)
            write_file(path, ac.empty())
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        key, item = path.relative_to(self.workspace.project).as_posix(), self.panel.item
        if item:
            component_ops.add(self.doc, [item], "Animator")
            if not self.doc.data["scene"][item]["components"]["Animator"]["Idle"]:
                component_ops.write(self.doc, [item], "Animator", {"Idle": key})
        self.panel.open(key)

    def _ask(self, clip, model):
        path = Path(self.workspace.project or "") / model
        try:
            self.panel.shapes = glb.shapes(path) if model else []
        except (OSError, ValueError):
            self.panel.shapes = []
        if self.engine:
            self.engine.send(type="clip", name=clip, model=model)

    def _preview(self, item, clip, time):
        if self.engine:
            self.engine.flush()             # сначала правки сцены, потом поза
            self.engine.send(type="preview", id=item, clip=clip, time=time)
            self.viewport.refresh()
