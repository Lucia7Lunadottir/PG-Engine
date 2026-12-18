"""Движок для вкладки «Сцена»: повторяет за документом и сам поднимается после падения."""
from PyQt6.QtCore import QTimer, pyqtSignal

from .console_lines import from_scene_engine
from .process import HOST
from .scene_sync import SceneSync

MAX_RESTARTS = 3
RESTART_DELAY = 1500            # мс


class EngineLink(SceneSync):
    lost = pyqtSignal(str)      # ключ перевода: почему движка нет

    def __init__(self, doc, host=HOST, program="dotnet"):
        super().__init__(doc, None, host, program)
        self.restarts = 0
        doc.selected.connect(lambda section: section == "scene" and self._select())
        self.frame.connect(lambda _image: setattr(self, "restarts", 0))
        self.missing.connect(lambda: self.lost.emit("engine.missing"))
        self.printed.connect(from_scene_engine)        # ошибки шейдеров кодом видны в консоли
        self.ended.connect(self._restart)

    def _reset(self):
        super()._reset()
        self._select()

    def open_project(self, folder):
        self.project = str(folder)
        if not self.use_game_code():
            self._reset()

    def use_game_code(self):
        """
        В коде игры есть OnDrawGizmos — «Сцена» запускается с этим кодом, и подсказки видны без «Играть».
        Схема компонентов движка строится раз при старте процесса, поэтому новый код = перезапуск процесса «Сцены»
        (пара секунд, как после пересборки движка). Без OnDrawGizmos в скриптах ничего не меняется. True — перезапустили.
        """
        from . import scripts
        wanted = []
        dll = scripts.game_dll(self.project) if self.project else None
        if dll and dll.exists() and scripts.has_scripts(self.project) and scripts.draws_gizmos(self.project):
            wanted = ["--code", str(dll)]
        if wanted == self.arguments and not wanted:
            return False
        self.arguments = wanted
        if self.process is None:
            return False
        self.reload()
        return True

    def _select(self):
        self.send(type="select", ids=self.doc.selection["scene"])

    def _restart(self):
        self.restarts += 1
        if self.restarts > MAX_RESTARTS:
            return self.lost.emit("engine.crashed")
        self.lost.emit("engine.restarting")
        QTimer.singleShot(RESTART_DELAY, lambda: self.closing or self.start())
