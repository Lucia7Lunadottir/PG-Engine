"""Какие геймпады подключены и что на них нажато. Живёт, только пока открыта вкладка «Управление»."""
import json

from PyQt6.QtCore import QObject, QProcess, pyqtSignal

from .process import HOST, STOP_TIMEOUT
from .run_copy import running


class GamepadWatch(QObject):
    changed = pyqtSignal(list, list)        # [{name, kind}], [нажатые кнопки]

    def __init__(self, host=HOST, program="dotnet"):
        super().__init__()
        self.host = host
        self.program = program
        self.process = None

    def start(self):
        if self.process is None and self.host.exists():
            self.process = QProcess(self)
            self.process.readyReadStandardOutput.connect(self._read)
            self.process.start(self.program, [str(running(self.host)), "--gamepads"])

    def stop(self):
        if self.process:
            process, self.process = self.process, None
            process.blockSignals(True)
            process.closeWriteChannel()
            if not process.waitForFinished(STOP_TIMEOUT):
                process.kill()
                process.waitForFinished(1000)
            process.deleteLater()

    def _read(self):
        while self.process and self.process.canReadLine():
            try:
                message = json.loads(bytes(self.process.readLine()))
            except ValueError:
                continue
            self.changed.emit(message.get("pads", []), message.get("pressed", []))
