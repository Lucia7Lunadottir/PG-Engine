"""Связь с движком: отдельный процесс рисует сцену и отдаёт картинку через общую память.

Движок упал или не собран — редактор продолжает работать с упрощённой картинкой.
Сообщения описаны в docs/PROTOCOL.md.
"""
import json
import os
from pathlib import Path
import tempfile

from PyQt6.QtCore import QObject, QProcess, QTimer, pyqtSignal
from PyQt6.QtGui import QImage

from ..kit import ROOT

HOST = ROOT.parents[1] / "engine/src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll"
MAX_RESTARTS = 3
RESTART_DELAY = 1500            # мс


class EngineLink(QObject):
    frame = pyqtSignal(QImage)
    ready = pyqtSignal(str)     # название видеокарты
    lost = pyqtSignal(str)      # ключ перевода: почему движка нет

    def __init__(self, doc, host=HOST, program="dotnet"):
        super().__init__()
        self.doc, self.host, self.program = doc, Path(host), program
        self.process, self.alive, self.waiting, self.wanted, self.restarts = None, False, False, None, 0
        self.closing = False
        # XDG_RUNTIME_DIR — в памяти и закрыта от других пользователей
        self.folder = tempfile.TemporaryDirectory(prefix="pg-engine-", dir=os.environ.get("XDG_RUNTIME_DIR"))
        self.memory = Path(self.folder.name) / "frame"
        doc.changed.connect(self._changed)
        doc.loaded.connect(self._reset)

    # --- жизнь процесса -------------------------------------------------------
    def start(self):
        if not self.host.exists():
            return self.lost.emit("engine.missing")
        self.process = QProcess(self)
        self.process.readyReadStandardOutput.connect(self._read)
        self.process.readyReadStandardError.connect(self._errors)
        self.process.finished.connect(self._finished)
        self.process.errorOccurred.connect(self._failed)
        self.process.start(self.program, [str(self.host), str(self.memory)])

    def stop(self):
        """Попросить движок закончить; если завис — остановить свой же процесс."""
        self.closing, self.alive = True, False
        if self.process and self.process.state() != QProcess.ProcessState.NotRunning:
            self.process.closeWriteChannel()
            if not self.process.waitForFinished(2000):
                self.process.kill()
                self.process.waitForFinished(1000)
        self.folder.cleanup()

    def _failed(self, error):
        if error == QProcess.ProcessError.FailedToStart and not self.closing:
            self.lost.emit("engine.missing")

    def _finished(self, *_):
        self.alive = self.waiting = False
        if self.closing:
            return
        self.restarts += 1
        self.process.deleteLater()
        if self.restarts <= MAX_RESTARTS:
            self.lost.emit("engine.restarting")
            QTimer.singleShot(RESTART_DELAY, lambda: self.closing or self.start())
        else:
            self.lost.emit("engine.crashed")

    def _errors(self):
        print(bytes(self.process.readAllStandardError()).decode(errors="replace"), end="")

    # --- редактор -> движок -----------------------------------------------------
    def _send(self, **message):
        if self.alive:
            self.process.write(json.dumps(message).encode() + b"\n")

    def _reset(self):
        self._send(type="reset", entities=self.doc.data["scene"])

    def _changed(self, section, ids):
        if section == "scene":
            self._send(type="change", entities={i: self.doc.data["scene"].get(i) for i in ids})

    def request(self, **view):
        """Нужен кадр. Пока движок рисует прошлый, запоминаем только последнюю просьбу."""
        if not self.alive:
            return
        if self.waiting:
            self.wanted = view
            return
        self.waiting, self.wanted = True, None
        self._send(type="frame", **view)

    # --- движок -> редактор -------------------------------------------------------
    def _read(self):
        while self.process and self.process.canReadLine():
            try:
                message = json.loads(bytes(self.process.readLine()))
            except ValueError:
                continue
            handler = {"ready": self._on_ready, "frame": self._on_frame}.get(message.get("type"))
            if handler:
                handler(message)

    def _on_ready(self, message):
        self.alive = True
        self._reset()
        self.ready.emit(message.get("device", ""))

    def _on_frame(self, message):
        w, h = message["width"], message["height"]
        with open(self.memory, "rb") as f:
            pixels = f.read(w * h * 4)
        self.waiting = False
        if len(pixels) == w * h * 4:
            self.restarts = 0
            self.frame.emit(QImage(pixels, w, h, w * 4, QImage.Format.Format_RGBX8888).copy())
        if self.wanted:
            self.request(**self.wanted)
