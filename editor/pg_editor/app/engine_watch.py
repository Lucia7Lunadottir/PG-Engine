"""Исходники движка поменялись, а редактор открыт: собрать движок в фоне и перезапустить только его процессы — «Сцену» и окна на C#.
Собирать можно на ходу: работающий движок запущен из своей копии сборки (engine/run_copy.py), сборка его не трогает.
Сцена, выделение, вкладки и окна остаются; закрывать редактор не нужно (её просьба 09.12: «Unity не заставляет перезапускать»).
Смотрит, когда окно редактора снова активно (не чаще раза в CALM) и по пункту «Вид → Проверить, не пересобран ли движок» — её просьба 10.12.
Идущая игра доигрывает на прежнем движке, новая запустится уже на новом. Play сам спрашивает before_play: исходники новее
сборки — сначала собрать, потом игра (18.12 её игра стартовала на старом движке за 12 с до проверки по окну)."""
from pathlib import Path

from PyQt6.QtCore import QElapsedTimer, QObject, QProcess, Qt, QTimer, pyqtSignal, pyqtSlot
from PyQt6.QtGui import QGuiApplication

from ..core import schema
from ..engine.process import HOST
from ..engine.run_copy import stamp
from . import engine_build
from ..kit import tr
from ..core.log import log

CALM = 5000             # мс: не чаще — свернули и развернули окно несколько раз подряд
SETTLE = 1500           # мс: файлы изменились — подождать, пока сборка допишет, и посмотреть ещё раз


class EngineWatch(QObject):
    """Смотрит, не пересобран ли движок, — не по таймеру, а когда окно редактора снова стало активным и по пункту меню."""
    rebuilt = pyqtSignal()

    def __init__(self, window, folder=None, calm=CALM, settle=SETTLE, sources=None):
        """folder — папка сборки; sources — исходники движка (собирать самим, если они новее); у настоящей сборки — engine/."""
        super().__init__(window)
        self.window = window
        self.folder = Path(folder or HOST.parent)
        self.calm = calm
        self.settle = settle
        self.sources = sources if folder else engine_build.ENGINE
        self.seen = stamp(self.folder)
        self.last = None
        self.clock = QElapsedTimer()
        self.again = QTimer(self)
        self.again.setSingleShot(True)
        self.again.timeout.connect(self._settled)
        QGuiApplication.instance().applicationStateChanged.connect(self._woke)       # методом: Qt отпишет вместе с объектом
        self.rebuilt.connect(self._reload)
        self.building = None
        self.waiting = []           # что запустить, когда сборка закончится (Play)

    def before_play(self, then):
        """Перед игрой движок должен быть свежим. True — сначала сборка, then() позовут после неё; False — можно сразу."""
        if self.building is None and not (self.sources and engine_build.needed(self.folder / HOST.name, self.sources)):
            return False
        self.waiting.append(then)
        if self.building is None:
            self._build()
        return True

    def busy(self):
        return self.building is not None

    def after(self, then):
        """Движок сейчас собирается — then() позовут после сборки (True); не собирается — False, делай сразу."""
        if self.building is None:
            return False
        self.waiting.append(then)
        return True

    @pyqtSlot(Qt.ApplicationState)
    def _woke(self, state):
        if state == Qt.ApplicationState.ApplicationActive:
            self.check()

    def check(self, now=False):
        """now — по просьбе (пункт меню): сразу, без защиты от частых проверок."""
        if not now and self.clock.isValid() and self.clock.elapsed() < self.calm:
            return False
        self.clock.start()
        if self.building is not None:
            return False
        if self.sources and engine_build.needed(self.folder / HOST.name, self.sources):     # исходники новее сборки — собрать самим, в фоне
            return self._build()
        found = stamp(self.folder)
        if found is None or found == self.seen:
            if now:
                log.info(str(tr("engine.same")))
            return False
        self.last = found
        self.again.start(self.settle)           # сборка могла ещё писать файлы: решим, когда они затихнут
        return True

    def _build(self):
        log.info(str(tr("engine.building")))
        self.building = QProcess(self)
        self.building.setProcessChannelMode(QProcess.ProcessChannelMode.MergedChannels)
        self.building.finished.connect(self._built)
        self.building.start(str(self.sources / "build.sh"))
        return True

    def _built(self, code, _status):
        process, self.building = self.building, None
        text = bytes(process.readAll()).decode(errors="replace").strip()
        process.deleteLater()
        waiting, self.waiting = self.waiting, []
        if code != 0:
            return log.error("%s\n%s", tr("engine.build_failed"), text[-1500:])     # игра на старом движке не запускается: ошибка видна
        (self.folder / HOST.name).touch()          # как при запуске: в следующий раз не собирать то же самое
        self.seen = stamp(self.folder)
        self.rebuilt.emit()
        for then in waiting:
            then()

    def _settled(self):
        found = stamp(self.folder)
        if found != self.last:                  # ещё пишется
            self.last = found
            self.again.start(self.settle)
            return
        self.seen = found
        self.rebuilt.emit()

    def _reload(self):
        schema.reload_builtin()                 # сборка переписала описания компонентов и узлов
        window = self.window
        if window.engine:
            window.engine.reload()
        extensions = window.extensions
        if extensions.project:                  # и когда окна уже упали: новая сборка могла их починить
            extensions.start(extensions.mine)
        log.info(str(tr("engine.reloaded")))
