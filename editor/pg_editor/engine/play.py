"""Запущенная игра. Правки сцены в редакторе сразу попадают в неё. Упала или зависла — редактор цел."""
from .scene_sync import SceneSync


class PlaySession(SceneSync):
    def __init__(self, doc, game_dll=None, project=None):
        """game_dll — собранные скрипты; None — только показать вид из камеры."""
        super().__init__(doc, project, arguments=["--preview"] if game_dll is None else ["--play", str(game_dll)])
        self.paused = False

    def pause(self, on):
        self.paused = on
        self.send(type="pause", on=on)

    def step(self):
        """Один кадр игры на паузе."""
        self.send(type="step")
