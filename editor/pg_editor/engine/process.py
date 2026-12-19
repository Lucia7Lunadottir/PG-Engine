"""Процесс движка: запуск, сообщения и картинка через общую память. Описание — docs/PROTOCOL.md."""
import json
import os
from pathlib import Path
import sys
import tempfile

from PyQt6.QtCore import QObject, QProcess, pyqtSignal

from ..kit import ROOT
from .frames import FrameReader
from .run_copy import running

PLATFORM = "win-x64" if sys.platform == "win32" else "linux-x64"
HOST = ROOT.parents[1] / f"engine/src/PG.EditorHost/bin/Release/net10.0/{PLATFORM}/PG.EditorHost.dll"
STOP_TIMEOUT = 2000             # мс: сколько ждать, пока движок закончит сам


class EngineProcess(QObject):
    frame = pyqtSignal(object)  # FrameImage для «Сцены»
    game_frame = pyqtSignal(object)     # кадр того же мира из игровой камеры: окно Game в режиме редактирования
    editor_frame = pyqtSignal(object)       # кадр «Сцены» из движка игры (engine/editor_channel.py)
    ready = pyqtSignal(str)     # название видеокарты
    ended = pyqtSignal()        # процесс закончился сам, без нашей просьбы
    missing = pyqtSignal()      # движок не собран или нет dotnet
    printed = pyqtSignal(str)   # строка журнала
    animator = pyqtSignal(dict) # что делает аниматор в игре
    behaviour = pyqtSignal(dict) # в каком состоянии «Поведения» выделенный объект: app/behaviour_watch.py
    profile = pyqtSignal(dict)  # куда уходит время кадра
    controls = pyqtSignal(dict) # что нажато в игре
    cursor = pyqtSignal(dict)   # мышь над интерфейсом игры, нужен ли курсор
    again = pyqtSignal(dict)    # картинка ещё изменится: попроси новый кадр
    quit = pyqtSignal(dict)     # игра попросила её закрыть
    screen = pyqtSignal(dict)   # игрок выбрал в меню игры разрешение или режим экрана
    levels = pyqtSignal(dict)   # громкость групп в игре
    bake = pyqtSignal(dict)     # запекание света: сколько готово
    bake_nav = pyqtSignal(dict)     # запекание навигации: готово или ошибка
    clip = pyqtSignal(dict)     # что за клип: длина, дорожки
    skeleton = pyqtSignal(dict) # кости выделенной модели в позе клипа: для «Сцены» и «Иерархии»
    bone_key = pyqtSignal(dict) # гизмо повернуло или сдвинуло кость: какой ключ записать
    bone_keys = pyqtSignal(dict) # Auto IK: повороты всей цепочки
    land_again = pyqtSignal(dict)  # движку некуда подставить полосы земли: прислать её целиком (scene_sync.LandBands)
    thumbnail = pyqtSignal(dict) # превью модели или префаба для «Проекта»: {"file", "size", "rgba": base64 или ""}
    tool_grab = pyqtSignal(dict) # мышь нажали в «Сцене»: какую ручку инструмента взяли («» — мимо ручек)
    tool_change = pyqtSignal(dict) # ручку тянут: что сделать с объектами (сдвиг, поворот, растяжение)
    model = pyqtSignal(dict)    # размеры прочитанной модели
    error = pyqtSignal(dict)    # ошибка в коде игры

    def __init__(self, host=HOST, program="dotnet", arguments=()):
        super().__init__()
        self.host = Path(host)
        self.program = program
        self.arguments = list(arguments)
        self.process = None
        self.alive = False
        self.waiting = False
        self.closing = False
        self.reloading = False
        # кадры, которых ждут: канал (scene, game) -> вид; чей кадр сейчас рисуется
        self.wanted = {}
        self.asked = "scene"
        # XDG_RUNTIME_DIR — в памяти и закрыта от других пользователей
        self.folder = tempfile.TemporaryDirectory(prefix="pg-engine-", dir=os.environ.get("XDG_RUNTIME_DIR"))
        self.memory = Path(self.folder.name) / "frame"
        self.reader = FrameReader(self.memory)

    # --- жизнь ------------------------------------------------------------------
    def start(self):
        if not self.host.exists():
            return self.missing.emit()
        self.process = QProcess(self)
        self.process.readyReadStandardOutput.connect(self._read)
        self.process.readyReadStandardError.connect(self._read_log)
        self.process.finished.connect(self._finished)
        self.process.errorOccurred.connect(self._failed)
        self.process.start(self.program, [str(running(self.host)), str(self.memory), *self.arguments])

    def stop(self):
        """Попросить движок закончить; если завис — остановить свой же процесс."""
        if self.closing:
            return
        self.closing = True
        self.alive = False
        if self.process and self.process.state() != QProcess.ProcessState.NotRunning:
            self.process.closeWriteChannel()
            if not self.process.waitForFinished(STOP_TIMEOUT):
                self.process.kill()
                self.process.waitForFinished(1000)
        self.folder.cleanup()

    def reload(self):
        """Движок пересобрали: тот же процесс заново, с новыми файлами; папка кадров и всё, что о нём знает редактор, остаются."""
        if self.closing:
            return
        self.reloading = True
        self.alive = False
        self.waiting = False
        if self.process and self.process.state() != QProcess.ProcessState.NotRunning:
            self.process.closeWriteChannel()
            if not self.process.waitForFinished(STOP_TIMEOUT):
                self.process.kill()
                self.process.waitForFinished(1000)
        if self.process:
            self.process.deleteLater()
        self.reloading = False
        self.start()

    def _failed(self, error):
        if error == QProcess.ProcessError.FailedToStart and not self.closing:
            self.missing.emit()

    def _finished(self, *_):
        self.alive = self.waiting = False
        if not self.closing and not self.reloading:         # перезапуск после пересборки — не падение
            self.process.deleteLater()
            self.ended.emit()

    # --- туда ---------------------------------------------------------------------
    def send(self, **message):
        if self.alive:
            self.process.write(json.dumps(message).encode() + b"\n")

    def request(self, channel="scene", **view):
        """Нужен кадр для «Сцены» или для Game (channel). Пока движок рисует прошлый, у каждого канала помним только последнюю просьбу."""
        if not self.alive:
            return
        if self.waiting:
            self.wanted[channel] = view
            return
        self.waiting = True
        self.asked = channel
        self.wanted.pop(channel, None)
        self.send(type="frame", view=channel, **view)

    # --- оттуда ---------------------------------------------------------------------
    def _read_log(self):
        for line in bytes(self.process.readAllStandardError()).decode(errors="replace").splitlines():
            if line.strip():
                self.printed.emit(line)

    def _read(self):
        while self.process and self.process.canReadLine():
            try:
                message = json.loads(bytes(self.process.readLine()))
            except ValueError:
                continue
            handler = {"ready": self._on_ready, "frame": self._on_frame, "error": self.error.emit,
                       "model": self.model.emit, "clip": self.clip.emit, "skeleton": self.skeleton.emit, "bone_key": self.bone_key.emit, "bone_keys": self.bone_keys.emit, "tool_grab": self.tool_grab.emit, "thumbnail": self.thumbnail.emit, "land_again": self.land_again.emit, "tool_change": self.tool_change.emit, "animator": self.animator.emit, "behaviour": self.behaviour.emit,
                       "controls": self.controls.emit, "bake": self.bake.emit, "bake_nav": self.bake_nav.emit, "levels": self.levels.emit, "again": self.again.emit, "quit": self.quit.emit, "screen": self.screen.emit, "cursor": self.cursor.emit, "profile": self.profile.emit}.get(message.get("type"))
            if handler:
                handler(message)

    def _on_ready(self, message):
        self.alive = True
        self.started()
        self.ready.emit(message.get("device", ""))

    def started(self):
        """Движок готов принимать сообщения: наследник отправляет ему сцену."""

    def _on_frame(self, message):
        image = self.reader.read(message["width"], message["height"], message.get("offset", 0))
        self.waiting = False
        served = self.asked
        if image is not None:
            {"game": self.game_frame, "editor": self.editor_frame}.get(served, self.frame).emit(image)
        for channel in sorted(self.wanted, key=lambda channel_name: channel_name == served):      # по очереди: сначала тот, кого не рисовали
            if self.alive and not self.waiting:
                self.request(channel, **self.wanted.pop(channel))
