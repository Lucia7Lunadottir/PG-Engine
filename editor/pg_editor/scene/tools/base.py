"""Основа инструментов окна сцены.

Инструмент получает ToolContext и больше ничего не знает об окне.
"""
from abc import ABC
from dataclasses import dataclass, field
from typing import Callable

from PyQt6.QtGui import QVector3D

from ...core.land import ground
from ...core import picking, shapes, transforms as tf
from ...core.document import Document
from ..camera import OrbitCamera, Projector
from ..gizmo_options import GizmoOptions
from .spaces import SPACES

PICK_RADIUS = 18
RAY_LIMIT = 5000.0
NO_MARK = {"Terrain", "Sky"}       # по ним щёлкают только в списке объектов


@dataclass
class Snap:
    enabled: bool = False       # магнит включён
    held: bool = False          # зажат Ctrl: на это время магнит наоборот
    target: str = "grid"        # к чему липнуть: ключ из placers.PLACERS
    align: bool = False         # поворачивать по наклону поверхности
    step: float = 0.5
    angle: float = 15.0
    scale: float = 0.1

    @property
    def active(self):
        return self.enabled != self.held

    def apply(self, value, step):
        return round(value / step) * step if self.active and step > 0 else value


@dataclass
class ToolContext:
    doc: Document
    camera: OrbitCamera
    size: Callable                          # () -> (ширина, высота) окна
    gizmos: GizmoOptions                    # что показано поверх сцены
    snap: Snap = field(default_factory=Snap)
    space_name: str = "global"
    skeleton: object = None                 # кости выделенной модели (scene/skeleton.py): их тоже выбирают и крутят
    tween: object = None                    # конец клипа Tween (scene/tween_end.py): ручки правят его, пока включено в Timeline

    @property
    def space(self):
        return SPACES[self.space_name]

    @property
    def scene(self):
        return self.doc.data["scene"]

    def bone(self):
        """Выбранная кость выделенной модели — тогда гизмо крутит её, а не объект. None — нет."""
        if self.tween is not None and self.tween.at() is not None:
            return self.tween
        s = self.skeleton
        return s if s is not None and s.bone and s.entity in self.doc.selection["scene"] and s.at(s.bone) is not None else None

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
        """Объект под курсором: сначала значки, потом тела."""
        projector = self.projector()
        near = [((at - pos).manhattanLength(), i) for i, at in self.visible_points()
                if shapes.of(self.scene[i]) is None and not NO_MARK & set(self.scene[i]["components"]) and self.gizmos.clickable(self.scene[i])]
        distance, mark = min(near, default=(PICK_RADIUS, None))
        if distance < PICK_RADIUS:
            return mark
        hit = picking.cast(self.scene, projector.eye, projector.direction(pos))
        return hit.item_id if hit else None

    def ground(self, pos, snap=True):
        """Точка земли под курсором или None."""
        projector = self.projector()
        point = ground.raycast(self.scene, projector.eye, projector.direction(pos), RAY_LIMIT)
        if point is None or not (snap and self.snap.active):
            return point
        x, z = (self.snap.apply(v, self.snap.step) for v in (point.x(), point.z()))
        return self.on_ground(x, z)

    def on_ground(self, x, z):
        return QVector3D(x, ground.height_at(self.scene, x, z), z)

    def draped(self, points):
        """Линия, лежащая на земле."""
        found = ground.terrains(self.scene)
        ys = ground.heights(found, [p.x() for p in points], [p.z() for p in points])
        return [QVector3D(p.x(), float(y), p.z()) for p, y in zip(points, ys)]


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
