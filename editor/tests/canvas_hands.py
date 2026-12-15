"""Руки для тестов окна холста на вкладке «Интерфейс» (оно на C#, показано картинкой): где на экране точка холста, и мышь
по этим местам. Окно стоит в своей вкладке, как у неё; ничего не делается в обход окна."""
from PyQt6.QtCore import QPointF

from graph_hands import GraphHands
from test_engine import wait


class CanvasHands(GraphHands):
    def __init__(self, win):
        self.win = win
        self.model = win.ui_page.model
        wait(lambda: "builtin:canvas" in win.extensions.windows.views, 30000)
        self.view = win.extensions.windows.views["builtin:canvas"]

    def frame(self):
        """Рамка экрана холста, как она нарисована в окне: по ней видно сдвиг и масштаб вида."""
        w, h = self.model.size
        boxes = [d["box"] for d in self.view.picture.draws if d.get("border") == 1 and not d.get("text") and d["box"][3] > 50]
        fitting = [b for b in boxes if abs(b[2] / b[3] - w / h) < .01]
        assert fitting, "рамка холста не нарисована"
        return max(fitting, key=lambda b: b[2])

    def zoom(self):
        return self.frame()[2] / self.model.size[0]

    def at(self, x, y):
        """Точка холста → точка окна."""
        left, top, wide, _tall = self.frame()
        zoom = wide / self.model.size[0]
        return QPointF(left + x * zoom, top + y * zoom)
