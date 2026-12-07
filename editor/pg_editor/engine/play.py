"""Запущенная игра: снимок сцены и собранные скрипты. Упала или зависла — редактор цел."""
from copy import deepcopy

from .process import HOST, EngineProcess


class PlaySession(EngineProcess):
    def __init__(self, scene, game_dll, host=HOST, program="dotnet"):
        super().__init__(host, program, ["--play", str(game_dll)])
        self.scene = deepcopy(scene)

    def started(self):
        self.send(type="reset", entities=self.scene)
