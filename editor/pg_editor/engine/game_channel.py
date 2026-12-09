"""Окно Game в режиме редактирования: кадры того же мира, что и «Сцена», только из игровой камеры и с интерфейсом, как в Unity.
Для окна Game выглядит как сессия игры (frame, cursor, request, send, waiting), но отдельного процесса нет: рисует движок «Сцены»."""
from PyQt6.QtCore import QObject, pyqtSignal


class GameChannel(QObject):
    frame = pyqtSignal(object)
    cursor = pyqtSignal(dict)           # в режиме редактирования мышь в игру не идёт: молчит
    ready = pyqtSignal(str)
    ended = pyqtSignal()

    def __init__(self, engine):
        super().__init__()
        self.engine = engine
        engine.game_frame.connect(self._relay)

    def _relay(self, image):
        self.frame.emit(image)

    @property
    def waiting(self):
        return self.engine.waiting and self.engine.asked == "game"

    @property
    def alive(self):
        return self.engine.alive

    def request(self, **view):
        self.engine.request("game", **view)

    def send(self, **message):
        self.engine.send(**message)

    def start(self):
        if self.engine.alive:
            self.ready.emit("")

    def stop(self):
        try:
            self.engine.game_frame.disconnect(self._relay)
        except TypeError:
            pass                        # уже отключён
