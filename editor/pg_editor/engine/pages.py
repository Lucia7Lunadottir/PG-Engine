"""Раскладка страниц HTML: считает движок, тем же кодом, что и в игре."""
import json

from PyQt6.QtCore import QObject, QProcess, pyqtSignal

from .process import HOST, STOP_TIMEOUT


class PageLink(QObject):
    laid = pyqtSignal(dict)

    def __init__(self, host=HOST, program="dotnet"):
        super().__init__()
        self.host = host
        self.program = program
        self.process = None
        self.busy = False
        self.wanted = None

    def ask(self, **page):
        """Пока считается прошлая, помним только последнюю просьбу."""
        if not self.host.exists():
            return
        if self.busy:
            self.wanted = page
            return
        if self.process is None:
            self.process = QProcess(self)
            self.process.readyReadStandardOutput.connect(self._read)
            self.process.finished.connect(self._gone)
            self.process.start(self.program, [str(self.host), "--pages"])
        self.busy = True
        self.wanted = None
        self.process.write(json.dumps(page).encode() + b"\n")

    def _read(self):
        while self.process and self.process.canReadLine():
            self.busy = False
            try:
                answer = json.loads(bytes(self.process.readLine()))
            except ValueError:
                continue
            if "elements" in answer or "boxes" in answer:
                self.laid.emit(answer)
            if self.wanted:
                self.ask(**self.wanted)

    def _gone(self, *_):
        """Упал — в следующий раз запустим снова."""
        self.process = None
        self.busy = False

    def stop(self):
        if self.process:
            process, self.process = self.process, None
            process.blockSignals(True)
            process.closeWriteChannel()
            if not process.waitForFinished(STOP_TIMEOUT):
                process.kill()
                process.waitForFinished(1000)
            process.deleteLater()
