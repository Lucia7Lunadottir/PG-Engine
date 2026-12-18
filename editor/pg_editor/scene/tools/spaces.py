"""В каких осях работают ручки. Новый режим = класс + строка в SPACES."""
from PyQt6.QtGui import QQuaternion, QVector3D

from ...core import transforms

AXES = {"x": QVector3D(1, 0, 0), "y": QVector3D(0, 1, 0), "z": QVector3D(0, 0, 1)}


class GlobalSpace:
    """Оси мира."""

    def rotation(self, _scene, _item_id):
        return QQuaternion()

    def axes(self, scene, item_id):
        rotation = self.rotation(scene, item_id)
        return {name: rotation.rotatedVector(axis) for name, axis in AXES.items()}

    def distance(self, snap, _start, way):
        """На сколько сдвинуть вдоль оси. start — где объект стоял на этой оси."""
        return snap.apply(way, snap.step)

    def angle(self, snap, turn):
        return snap.apply(turn, snap.angle)


class LocalSpace(GlobalSpace):
    """Оси самого объекта: повёрнуты вместе с ним."""

    def rotation(self, scene, item_id):
        return transforms.world_rotation(scene, item_id)


class GridSpace(GlobalSpace):
    """Оси мира, и объект всегда встаёт точно на линии сетки. Ctrl на время отпускает."""

    def distance(self, snap, start, way):
        if snap.held or snap.step <= 0:
            return way
        return round((start + way) / snap.step) * snap.step - start

    def angle(self, snap, turn):
        return turn if snap.held or snap.angle <= 0 else round(turn / snap.angle) * snap.angle


SPACES = {"local": LocalSpace(), "global": GlobalSpace(), "grid": GridSpace()}
