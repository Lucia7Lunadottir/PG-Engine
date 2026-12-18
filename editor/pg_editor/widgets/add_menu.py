"""Кнопка «＋ Добавить» со списком. Много отдельных кнопок распирают окно и сплющивают соседние панели."""
from PyQt6.QtWidgets import QMenu, QPushButton

from ..kit import call, tr


class AddMenu(QPushButton):
    def __init__(self, items, add):
        """items — [(имя, ключ перевода)], add(имя)."""
        super().__init__()
        call(self.setText, tr("ui.add"))
        self.menu_ = QMenu(self)
        for name, key in items:
            action = self.menu_.addAction("")
            call(action.setText, tr(key))
            action.triggered.connect(lambda _=False, name=name: add(name))
        self.setMenu(self.menu_)
