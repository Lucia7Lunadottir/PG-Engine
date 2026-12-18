"""Полёт по сцене: держим правую кнопку, летаем на WASD, Q — вниз, E — вверх, Shift — быстрее."""
import time

from PyQt6.QtCore import QObject, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QVector3D

KEYS = {"Key/W": (0, 0, 1), "Key/S": (0, 0, -1), "Key/A": (-1, 0, 0), "Key/D": (1, 0, 0), "Key/Q": (0, -1, 0), "Key/E": (0, 1, 0)}
# метров в секунду; с Shift; разгон, если держать долго
SPEED = 6.0
FAST = 4.0
GROWTH = .6


class FlyMode(QObject):
    moved = pyqtSignal()

    def __init__(self, camera, parent=None):
        super().__init__(parent)
        self.camera, self.held, self.timer, self.last, self.since = camera, set(), QTimer(self), 0.0, 0.0
        self.fast = False
        self.active = False
        self.timer.setInterval(8)
        self.timer.timeout.connect(self._tick)

    def start(self):
        self.active = True

    def stop(self):
        self.active = False
        self.held.clear()
        self.timer.stop()

    def key(self, name, down, modifiers):
        """True, если клавиша — для полёта."""
        if not self.active:
            return False
        self.fast = bool(modifiers & Qt.KeyboardModifier.ShiftModifier) or (name == "Key/Shift" and down)
        if name not in KEYS:
            return name == "Key/Shift"
        (self.held.add if down else self.held.discard)(name)
        if self.held and not self.timer.isActive():
            self.last = self.since = time.monotonic()
            self.timer.start()
        elif not self.held:
            self.timer.stop()
        return True

    def look(self, dx, dy):
        """Повернуть голову, стоя на месте."""
        eye = self.camera.position()
        self.camera.orbit(dx * .5, dy * .5)
        self.camera.target += eye - self.camera.position()

    def _tick(self):
        now = time.monotonic()
        self.fly(min(.1, now - self.last), now - self.since)
        self.last = now

    def fly(self, delta, held_for):
        x, y, z = (sum(KEYS[key_name][step] for key_name in self.held) for step in range(3))
        matrix = self.camera.matrix()
        way = matrix.row(0).toVector3D() * x + QVector3D(0, 1, 0) * y - matrix.row(2).toVector3D() * z
        if not way.isNull():
            self.camera.target += way.normalized() * (SPEED * (FAST if self.fast else 1) * (1 + GROWTH * held_for) * delta)
            self.moved.emit()
