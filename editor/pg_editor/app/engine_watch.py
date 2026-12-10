"""Движок пересобрали (engine/build.sh), а редактор открыт: перезапустить только процессы движка — «Сцену» и окна на C#.
Сцена, выделение, вкладки и окна остаются; закрывать редактор не нужно (её просьба 09.12: «Unity не заставляет перезапускать»).
Смотрит, когда окно редактора снова активно (не чаще раза в CALM) и по пункту «Вид → Проверить, не пересобран ли движок» — её просьба 10.12.
Идущая игра доигрывает на прежнем движке, новая запустится уже на новом."""
from pathlib import Path

from PyQt6.QtCore import QElapsedTimer, QObject, Qt, QTimer, pyqtSignal, pyqtSlot
from PyQt6.QtGui import QGuiApplication

from ..engine.process import HOST
from ..kit import tr
from ..panels.console.panel import log

CALM = 5000             # мс: не чаще — свернули и развернули окно несколько раз подряд
SETTLE = 1500           # мс: файлы изменились — подождать, пока сборка допишет, и посмотреть ещё раз


def stamp(folder):
    """Отпечаток сборки: время и размер библиотек движка. Пока сборка пишет файлы, он меняется."""
    try:
        return tuple(sorted((p.name, p.stat().st_mtime_ns, p.stat().st_size) for p in Path(folder).glob("PG.*.dll")))
    except OSError:
        return None


class EngineWatch(QObject):
    """Смотрит, не пересобран ли движок, — не по таймеру, а когда окно редактора снова стало активным и по пункту меню."""
    rebuilt = pyqtSignal()

    def __init__(self, window, folder=None, calm=CALM, settle=SETTLE):
        super().__init__(window)
        self.window, self.folder, self.calm, self.settle = window, Path(folder or HOST.parent), calm, settle
        self.seen, self.last = stamp(self.folder), None
        self.clock = QElapsedTimer()
        self.again = QTimer(self)
        self.again.setSingleShot(True)
        self.again.timeout.connect(self._settled)
        QGuiApplication.instance().applicationStateChanged.connect(self._woke)       # методом: Qt отпишет вместе с объектом
        self.rebuilt.connect(self._reload)

    @pyqtSlot(Qt.ApplicationState)
    def _woke(self, state):
        if state == Qt.ApplicationState.ApplicationActive:
            self.check()

    def check(self, now=False):
        """now — по просьбе (пункт меню): сразу, без защиты от частых проверок."""
        if not now and self.clock.isValid() and self.clock.elapsed() < self.calm:
            return False
        self.clock.start()
        found = stamp(self.folder)
        if found is None or found == self.seen:
            if now:
                log.info(str(tr("engine.same")))
            return False
        self.last = found
        self.again.start(self.settle)           # сборка могла ещё писать файлы: решим, когда они затихнут
        return True

    def _settled(self):
        found = stamp(self.folder)
        if found != self.last:                  # ещё пишется
            self.last = found
            self.again.start(self.settle)
            return
        self.seen = found
        self.rebuilt.emit()

    def _reload(self):
        window = self.window
        if window.engine:
            window.engine.reload()
        extensions = window.extensions
        if extensions.process:
            extensions.start(extensions.mine)
        log.info(str(tr("engine.reloaded")))
