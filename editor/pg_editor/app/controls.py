"""Управление проекта: файл Input.pginput, вкладка «Управление» и геймпады."""
from PyQt6.QtCore import QObject

from ..core import project_settings
from ..core.input.input_model import InputFiles
from .settings import use_input_settings
from ..engine.gamepads import GamepadWatch
from ..kit import tr
from ..panels.console.panel import log


class ControlsActions(QObject):
    def __init__(self, doc, workspace, editor):
        super().__init__(workspace)
        self.doc = doc
        self.files = InputFiles()
        self.watch = GamepadWatch()
        workspace.project_opened.connect(self.files.open_project)
        workspace.project_opened.connect(lambda folder: use_input_settings(project_settings.load(folder)))
        workspace.saving.connect(lambda: self.files.save(doc.data["input"]))
        doc.loaded.connect(self._load)          # новая сцена очищает документ, а управление у проекта одно
        self.watch.changed.connect(editor.show_gamepads)
        editor.shown.connect(lambda on: self.watch.start() if on else self.watch.stop())

    def _load(self):
        if not self.files.project:
            return
        try:
            items = self.files.load()
            self.files.write_code(items)
        except (OSError, ValueError) as error:
            return log.error("%s %s", tr("input.bad_file"), error)
        self.doc.data["input"] = items
        self.doc.changed.emit("input", set(items))

    def write_code(self):
        """Перед сборкой: вдруг управление поправили, но ещё не сохранили."""
        if self.files.project and self.doc.data["input"]:
            self.files.write_code(self.doc.data["input"])
