"""Движок для вкладки «Сцена»: повторяет за документом и сам поднимается после падения."""
from PyQt6.QtCore import QTimer, pyqtSignal

from .process import HOST, EngineProcess

MAX_RESTARTS = 3
RESTART_DELAY = 1500            # мс


class EngineLink(EngineProcess):
    lost = pyqtSignal(str)      # ключ перевода: почему движка нет

    def __init__(self, doc, host=HOST, program="dotnet"):
        super().__init__(host, program)
        self.doc, self.restarts = doc, 0
        doc.changed.connect(self._changed)
        doc.loaded.connect(self._reset)
        self.frame.connect(lambda _image: setattr(self, "restarts", 0))
        self.missing.connect(lambda: self.lost.emit("engine.missing"))
        self.printed.connect(print)
        self.ended.connect(self._restart)

    def started(self):
        self._reset()

    def _reset(self):
        self.send(type="reset", entities=self.doc.data["scene"])

    def _changed(self, section, ids):
        if section == "scene":
            self.send(type="change", entities={i: self.doc.data["scene"].get(i) for i in ids})

    def _restart(self):
        self.restarts += 1
        if self.restarts > MAX_RESTARTS:
            return self.lost.emit("engine.crashed")
        self.lost.emit("engine.restarting")
        QTimer.singleShot(RESTART_DELAY, lambda: self.closing or self.start())
