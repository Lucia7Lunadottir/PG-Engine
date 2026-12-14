"""Подсветка сработавших узлов во время игры, как отладка Blueprint (её 10.12).

Игра раз в 0,15 с говорит, какие узлы «Логики» сработали (engine/src/PG.Game/Core/LogicTrace.cs, строка «[Logic] граф|узлы»).
Узел вспыхивает жёлтой рамкой и за полсекунды гаснет; то, что работает каждый кадр, горит не переставая."""
from PyQt6.QtCore import QObject, QTimer

STEP = 0.12                 # насколько гаснет за тик таймера (50 мс): полностью — примерно за полсекунды


class GraphFlash(QObject):
    def __init__(self, view):
        super().__init__(view)
        self.view = view
        self.lit = set()
        self.timer = QTimer(self, interval=50)
        self.timer.timeout.connect(self._fade)

    def flash(self, ids):
        for item_id in ids:
            item = self.view.items_by_id.get(item_id)
            if item is not None and hasattr(item, "glow"):
                item.glow = 1.0
                item.update()
                self.lit.add(item_id)
        if self.lit and not self.timer.isActive():
            self.timer.start()

    def _fade(self):
        for item_id in list(self.lit):
            item = self.view.items_by_id.get(item_id)
            if item is None:
                self.lit.discard(item_id)
                continue
            item.glow = max(0.0, item.glow - STEP)
            item.update()
            if item.glow == 0:
                self.lit.discard(item_id)
        if not self.lit:
            self.timer.stop()
