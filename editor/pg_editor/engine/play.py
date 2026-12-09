"""Запущенная игра. Правки сцены в редакторе сразу попадают в неё. Упала или зависла — редактор цел."""
from .scene_sync import SceneSync


class PlaySession(SceneSync):
    def __init__(self, doc, game_dll, project=None):
        """game_dll — собранные скрипты. Вид из камеры, пока игра стоит, рисует движок «Сцены» (engine/game_channel.py)."""
        super().__init__(doc, project, arguments=["--play", str(game_dll)])
        self.paused = False

    def pause(self, on):
        self.paused = on
        self.send(type="pause", on=on)

    def step(self):
        """Один кадр игры на паузе."""
        self.send(type="step")
