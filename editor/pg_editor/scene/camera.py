"""Камера редактора и перевод точек мира на экран и обратно."""
import math

from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QMatrix4x4, QVector3D

NEAR = 0.1
HALF_FOV = math.tan(math.radians(30))
VIEWS = {"perspective": (35.0, 25.0), "top": (0.0, 89.0), "front": (0.0, 0.0), "side": (90.0, 0.0)}


class OrbitCamera:
    def __init__(self):
        self.target, self.yaw, self.pitch, self.distance = QVector3D(0, 1, 0), 35.0, 25.0, 12.0

    def position(self):
        yaw, pitch = math.radians(self.yaw), math.radians(self.pitch)
        return self.target + QVector3D(math.sin(yaw) * math.cos(pitch), math.sin(pitch),
                                       math.cos(yaw) * math.cos(pitch)) * self.distance

    def matrix(self):
        m = QMatrix4x4()
        m.lookAt(self.position(), self.target, QVector3D(0, 1, 0))
        return m

    def orbit(self, dx, dy):
        self.yaw -= dx * .4
        self.pitch = max(-89.0, min(89.0, self.pitch + dy * .4))

    def pan(self, dx, dy, height):
        k = 2 * self.distance * HALF_FOV / max(1, height)
        m = self.matrix()
        self.target += m.row(0).toVector3D() * (-dx * k) + m.row(1).toVector3D() * (dy * k)

    def zoom(self, steps):
        self.distance = max(.5, min(2000.0, self.distance * .88 ** steps))

    def look_from(self, name):
        self.yaw, self.pitch = VIEWS[name]


class Projector:
    """Снимок камеры для окна заданного размера."""

    def __init__(self, camera, width, height):
        self.eye, self.view = camera.position(), camera.matrix()
        self.width, self.height = width, height
        self.focal = max(1, height) / 2 / HALF_FOV

    def _flat(self, v):
        k = self.focal / -v.z()
        return QPointF(self.width / 2 + v.x() * k, self.height / 2 - v.y() * k)

    def point(self, world):
        """Точка на экране; None, если она позади камеры."""
        v = self.view.map(world)
        return self._flat(v) if v.z() < -NEAR else None

    def segment(self, a, b):
        """Отрезок на экране; часть позади камеры отрезается."""
        a, b = self.view.map(a), self.view.map(b)
        if a.z() > -NEAR and b.z() > -NEAR:
            return None
        if a.z() > -NEAR:
            a, b = b, a
        if b.z() > -NEAR:
            b = a + (b - a) * ((-NEAR - a.z()) / (b.z() - a.z()))
        return self._flat(a), self._flat(b)

    def polyline(self, points):
        return [line for pair in zip(points, points[1:]) if (line := self.segment(*pair))]

    def ground(self, pos, limit=5000.0):
        """Точка земли (y = 0) под курсором; None, если курсор смотрит в небо."""
        inverse, _ok = self.view.inverted()
        d = inverse.mapVector(QVector3D((pos.x() - self.width / 2) / self.focal,
                                        (self.height / 2 - pos.y()) / self.focal, -1))
        if abs(d.y()) < 1e-6:
            return None
        t = -self.eye.y() / d.y()
        return self.eye + d * t if 0 < t * d.length() < limit else None
