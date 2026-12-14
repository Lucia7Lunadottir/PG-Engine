"""«Слушать» в окне «Управление»: вместо выбора из списка нажать клавишу, кнопку мыши или геймпада — она станет путём
выбранного назначения. Слушает редактор, а не окно на C#: клавишу надо узнать по её месту на клавиатуре, а не по букве
(widgets/keys.py: W остаётся W и в русской раскладке), и это видно только хозяину окна."""
from PyQt6 import sip
from PyQt6.QtCore import QObject, Qt, QTimer, pyqtSignal

from ..core.input import input_controls as controls
from ..widgets.keys import button_name, key_name

GATHER = 150            # мс: стик дал и «стик», и «ось X» — собрать всё сдвинутое и выбрать лучшее


class InputListener(QObject):
    picked = pyqtSignal(str)                # услышали: путь кнопки или оси (Key/W, Pad/South)
    changed = pyqtSignal()                  # начали или перестали слушать

    def __init__(self, link):
        """link — связка окна (InputLink): у неё места окна и выбранное действие."""
        super().__init__(link)
        self.link = link
        self.on = False
        self.heard = []
        self.wait = QTimer(self, singleShot=True, interval=GATHER, timeout=self._decide)

    def listen(self, on):
        """Начать или перестать ждать нажатия. Пока ждём, окна на всех местах отдают клавиши и кнопки мыши сюда."""
        if on == self.on:
            return
        self.on = on
        self.heard = []
        for place in self.link.places:
            if place.view is not None and not sip.isdeleted(place.view):
                place.view.capture = self.pressed if on else None
        self.changed.emit()

    def pressed(self, event):
        """Клавиша или кнопка мыши в окне, пока слушаем. True — взяли себе, окну её не показывать."""
        if event.type() == event.Type.KeyPress:
            if event.key() == Qt.Key.Key_Escape:        # передумали; сам Escape выбирают в списке (так у неё 10.12 WASD стали ждать Escape)
                self.listen(False)
            elif name := key_name(event):
                self.picked.emit(name)
            return True
        name = button_name(event)
        if name and name != "Mouse/Left":               # левая кнопка — окну: ею же выключают «Слушать»; мимо кнопки — окно само скажет Mouse/Left
            self.picked.emit(name)
            return True
        return False

    def hear(self, control):
        """Нажали или сдвинули что-то на геймпаде или джойстике."""
        if self.on:
            self.heard.append(control)
            self.wait.start()

    def _decide(self):
        """Собрали всё, что сдвинулось разом: для стика — сам стик, а не его ось; для кнопки — кнопку."""
        action = self.link.items.get(self.link.current)
        if self.on and action and (path := controls.best(self.heard, action["type"])) is not None:
            self.picked.emit(path)
        self.heard = []
