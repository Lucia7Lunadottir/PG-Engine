"""Запущенная игра. Правки сцены в редакторе сразу попадают в неё. Упала или зависла — редактор цел."""
from .process import HOST, EngineProcess


class PlaySession(EngineProcess):
    def __init__(self, doc, game_dll, host=HOST, program="dotnet"):
        super().__init__(host, program, ["--play", str(game_dll)])
        self.doc = doc
        doc.changed.connect(self._changed)

    def started(self):
        self.send(type="reset", entities=self.doc.data["scene"])

    def _changed(self, section, ids):
        if section == "scene":
            self.send(type="change", entities={i: self.doc.data["scene"].get(i) for i in ids})

    def stop(self):
        if not self.closing:
            self.doc.changed.disconnect(self._changed)
        super().stop()
