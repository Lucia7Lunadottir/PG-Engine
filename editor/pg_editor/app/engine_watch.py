"""Движок пересобрали (engine/build.sh), а редактор открыт: перезапустить только процессы движка — «Сцену» и окна на C#.
Сцена, выделение, вкладки и окна остаются; закрывать редактор не нужно (её просьба 09.12: «Unity не заставляет перезапускать»).
Идущая игра доигрывает на прежнем движке, новая запустится уже на новом."""
from pathlib import Path

from PyQt6.QtCore import QObject, QTimer, pyqtSignal

from ..engine.process import HOST
from ..kit import tr
from ..panels.console.panel import log

LOOK = 2000             # мс: как часто смотреть на файлы движка


def stamp(folder):
    """Отпечаток сборки: время и размер библиотек движка. Пока сборка пишет файлы, он меняется."""
    try:
        return tuple(sorted((p.name, p.stat().st_mtime_ns, p.stat().st_size) for p in Path(folder).glob("PG.*.dll")))
    except OSError:
        return None


class EngineWatch(QObject):
    rebuilt = pyqtSignal()

    def __init__(self, window, folder=None, every=LOOK):
        super().__init__(window)
        self.window, self.folder = window, Path(folder or HOST.parent)
        self.seen = self.moving = stamp(self.folder)
        self.timer = QTimer(self)
        self.timer.timeout.connect(self.look)
        self.timer.start(every)
        self.rebuilt.connect(self._reload)

    def look(self):
        """Новое — только когда файлы перестали меняться: сборка пишет их по одному."""
        now = stamp(self.folder)
        if now is None or now == self.seen:
            self.moving = now
            return
        if now != self.moving:
            self.moving = now           # ещё пишется: подождать следующего взгляда
            return
        self.seen = now
        self.rebuilt.emit()

    def _reload(self):
        window = self.window
        if window.engine:
            window.engine.reload()
        extensions = window.extensions
        if extensions.process:
            extensions.start(extensions.mine)
        log.info(str(tr("engine.reloaded")))
