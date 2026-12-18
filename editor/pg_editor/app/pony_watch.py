"""Пони пересохранили в Pony Creator — модель в проекте обновляется сама (её 10.12: «пони из Pony Creator»).
Как вернулась в редактор (или открыла проект): каждый .pony, который новее своего .glb, запекается заново, по одному."""
from pathlib import Path

from PyQt6.QtCore import QObject, Qt, pyqtSlot
from PyQt6.QtGui import QGuiApplication

from ..engine import pony_creator
from ..kit import tr
from ..core.log import log


class PonyWatch(QObject):
    def __init__(self, workspace, assets):
        super().__init__(workspace)
        self.workspace = workspace
        self.assets = assets
        self.waiting = []
        workspace.project_opened.connect(lambda _folder: self.check())
        assets.converter.done.connect(lambda _path: self._next())
        assets.converter.failed.connect(lambda _key: self._next())
        # методом, не лямбдой: приложение живёт дольше окна
        QGuiApplication.instance().applicationStateChanged.connect(self._woke)

    def open(self, path):
        """Двойной щелчок по .pony или «Создать → Пони» (её 14.12: «интеграцию с Pony Creator не увидела»): окно Pony Creator
        с этим пони. Сохранила там и вернулась сюда — _woke запечёт .glb. Не нашёлся — в «Консоль», где его ждут."""
        if not pony_creator.open_window(path):
            log.error(str(tr("pony.not_found")))

    @pyqtSlot(Qt.ApplicationState)
    def _woke(self, state):
        if state == Qt.ApplicationState.ApplicationActive:
            self.check()

    def check(self):
        if not self.workspace.project or pony_creator.folder() is None:
            return
        found = [path for path in sorted(Path(self.workspace.project).rglob(f"*{pony_creator.SUFFIX}"))
                 if not any(part.startswith(".") for part in path.parts) and pony_creator.stale(path)]
        self.waiting = [path for path in found if path not in self.waiting] + self.waiting
        self._next()

    def _next(self):
        if self.waiting and not self.assets.converter.busy:
            self.assets.convert(self.waiting.pop(0))
