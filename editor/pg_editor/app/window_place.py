"""Место в окне редактора для окна на C#, которое встаёт внутрь готовой панели («Иерархия», «Консоль»).
Пока окна на C# не запустились, на этом месте — подсказка; потом на него встаёт само окно (app/extension_windows.py, INSIDE)."""
from PyQt6.QtWidgets import QLabel, QVBoxLayout, QWidget

from ..kit import call, tr


class WindowPlace(QWidget):
    def __init__(self):
        super().__init__()
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        waiting = QLabel()
        waiting.setObjectName("hint")
        waiting.setWordWrap(True)
        waiting.setContentsMargins(14, 12, 14, 8)
        call(waiting.setText, tr("window.waiting"))
        column.addWidget(waiting)
        column.addStretch(1)

    def take(self, view):
        """Окно на C# запустилось: поставить его на место подсказки."""
        layout = self.layout()
        while layout.count():
            item = layout.takeAt(0)
            if item.widget() is not None:
                item.widget().hide()
        layout.addWidget(view, 1)
        self.view = view                    # окно на C#, которое встало на место: связке — чтобы попросить его о чём-то
