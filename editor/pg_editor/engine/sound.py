"""Послушать файл звука в редакторе. Играет движок: тот же звук, что и в игре."""
import json

from PyQt6.QtCore import QObject, QProcess, pyqtSignal

from .process import HOST, STOP_TIMEOUT


class SoundLink(QObject):
    looked = pyqtSignal(dict)           # длина и картинка звука
    at = pyqtSignal(float)              # на какой секунде; меньше нуля — доиграл

    def __init__(self, host=HOST, program="dotnet"):
        super().__init__()
        self.host = host
        self.program = program
        self.process = None

    def send(self, **message):
        if not self.host.exists():
            return
        if self.process is None:
            self.process = QProcess(self)
            self.process.readyReadStandardOutput.connect(self._read)
            self.process.finished.connect(lambda *_: setattr(self, "process", None))
            self.process.start(self.program, [str(self.host), "--sound"])
        self.process.write(json.dumps(message).encode() + b"\n")

    def look(self, path):
        self.send(look=str(path))

    def play(self, path, start=0.0, loop=None):
        """loop — (начало, конец) петли в секундах: играть по кругу."""
        self.send(play=str(path), **{"from": start}, **({"loop": True, "start": loop[0], "end": loop[1]} if loop else {}))

    def silence(self):
        if self.process:
            self.send(stop=True)
        self.at.emit(-1.0)

    def _read(self):
        while self.process and self.process.canReadLine():
            try:
                answer = json.loads(bytes(self.process.readLine()))
            except ValueError:
                continue
            if "look" in answer:
                self.looked.emit(answer)
            elif "at" in answer:
                self.at.emit(answer["at"])

    def stop(self):
        if self.process:
            process, self.process = self.process, None
            process.blockSignals(True)
            process.closeWriteChannel()
            if not process.waitForFinished(STOP_TIMEOUT):
                process.kill()
                process.waitForFinished(1000)
            process.deleteLater()
