"""«Сцена» во время игры: тот же живой мир, что в окне Game, из камеры редактора (её 16.12: «два мира вместо одного»).
Для «Сцены» выглядит как её движок (frame, ready, again, lost, tool_grab, tool_change, request, send), но кадры просит
у процесса игры отдельным каналом editor: у окна Game свой канал, кадры не путаются."""
from PyQt6.QtCore import QObject, pyqtSignal


class EditorChannel(QObject):
    frame = pyqtSignal(object)
    ready = pyqtSignal(str)
    again = pyqtSignal(dict)
    lost = pyqtSignal(str)
    tool_grab = pyqtSignal(dict)
    tool_change = pyqtSignal(dict)

    def __init__(self, session):
        super().__init__()
        self.session = session
        self._links = [(session.editor_frame, self.frame.emit), (session.ready, self.ready.emit), (session.again, self.again.emit),
                       (session.ended, lambda: self.lost.emit("")), (session.tool_grab, self.tool_grab.emit), (session.tool_change, self.tool_change.emit)]
        for signal, slot in self._links:
            signal.connect(slot)

    @property
    def alive(self):
        return self.session.alive

    @property
    def waiting(self):
        return self.session.waiting and self.session.asked == "editor"

    def request(self, **view):
        self.session.request("editor", **view)

    def send(self, **message):
        self.session.send(**message)

    def close(self):
        for signal, slot in self._links:
            try:
                signal.disconnect(slot)
            except TypeError:
                pass                            # процесс уже ушёл
