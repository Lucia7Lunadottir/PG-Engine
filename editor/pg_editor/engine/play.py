"""Запущенная игра. Правки сцены в редакторе сразу попадают в неё. Упала или зависла — редактор цел."""
from .scene_sync import SceneSync


class PlaySession(SceneSync):
    def __init__(self, doc, game_dll, project=None):
        super().__init__(doc, project, arguments=["--play", str(game_dll)])
