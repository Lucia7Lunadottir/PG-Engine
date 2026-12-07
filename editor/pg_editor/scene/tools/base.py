"""Основа инструментов окна сцены.

Инструмент получает ToolContext и больше ничего не знает об окне.
"""
from abc import ABC
from dataclasses import dataclass, field
from typing import Callable

from PyQt6.QtGui import QVector3D

from ...core import transforms as tf
from ...core.document import Document
from ..camera import OrbitCamera, Projector

PICK_RADIUS = 26


@dataclass
class Snap:
    enabled: bool = False
    step: float = 0.5
    angle: float = 15.0
    scale: float = 0.1

    def apply(self, value, step):
        return round(value / step) * step if self.enabled and step > 0 else value


@dataclass
class ToolContext:
    doc: Document
    camera: OrbitCamera
    size: Callable                          # () -> (ширина, высота) окна
    snap: Snap = field(default_factory=Snap)

    @property
    def scene(self):
        return self.doc.data["scene"]

    def projector(self):
        return Projector(self.camera, *self.size())

    def visible_points(self):
        """[(id, точка на экране)] видимых объектов."""
        projector = self.projector()
        for i, entity in self.scene.items():
            if not entity["folder"] and tf.visible(self.scene, i):
                if at := projector.point(tf.origin(self.scene, i)):
                    yield i, at

    def pick(self, pos):
        near = [((at - pos).x() ** 2 + (at - pos).y() ** 2, i) for i, at in self.visible_points()]
        best = min(near, default=None)
        return best[1] if best and best[0] < PICK_RADIUS ** 2 else None

    def ground(self, pos):
        point = self.projector().ground(pos)
        if point is None:
            return None
        return QVector3D(self.snap.apply(point.x(), self.snap.step), 0, self.snap.apply(point.z(), self.snap.step))


class Tool(ABC):
    name = ""               # ключ перевода tool.<name>
    shortcut = ""
    options = ()            # Field — появятся полями над сценой

    def __init__(self, context):
        self.ctx = context
        self.values = {f.name: f.default for f in self.options}

    def press(self, pos, additive):
        pass

    def move(self, pos):
        pass

    def release(self, pos):
        pass

    def cancel(self):
        """Инструмент сменили посреди действия."""

    def paint(self, painter):
        pass
