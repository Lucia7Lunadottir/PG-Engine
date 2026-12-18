"""Камера редактора и перевод точек мира на экран и обратно."""
import math

from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QMatrix4x4, QVector3D

NEAR = 0.1
HALF_FOV = math.tan(math.radians(30))
VIEWS = {"perspective": (35.0, 25.0), "top": (0.0, 89.0), "front": (0.0, 0.0), "side": (90.0, 0.0), "2d": (0.0, 0.0)}


class OrbitCamera:
    def __init__(self):
        self.target = QVector3D(0, 1, 0)
        self.yaw = 35.0
        self.pitch = 25.0
        self.distance = 12.0
        self._orthographic = False
        self.watchers = []              # кому сказать, что вид 2D включили или выключили (список видов над «Сценой»)

    @property
    def orthographic(self):
        """Вид 2D: без перспективы, смотрит вдоль −Z, крутить нельзя — только двигать."""
        return self._orthographic

    @orthographic.setter
    def orthographic(self, flat):
        self._orthographic = flat
        for watcher in self.watchers:
            watcher()

    def view_name(self):
        """Как называется вид сейчас: 2d, готовая сторона (top, front, side) или perspective, если крутили сами."""
        if self.orthographic:
            return "2d"
        return next((name for name, angles in VIEWS.items() if name != "2d" and angles == (self.yaw, self.pitch)), "perspective")

    def half_height(self):
        """Половина высоты кадра в метрах у ортокамеры: столько же, сколько видно у цели в обычном виде."""
        return self.distance * HALF_FOV

    def position(self):
        yaw = math.radians(self.yaw)
        pitch = math.radians(self.pitch)
        return self.target + QVector3D(math.sin(yaw) * math.cos(pitch), math.sin(pitch),
                                       math.cos(yaw) * math.cos(pitch)) * self.distance

    def matrix(self):
        matrix4x4 = QMatrix4x4()
        matrix4x4.lookAt(self.position(), self.target, QVector3D(0, 1, 0))
        return matrix4x4

    def orbit(self, dx, dy):
        if self.orthographic:
            return
        self.yaw -= dx * .4
        self.pitch = max(-89.0, min(89.0, self.pitch + dy * .4))

    def pan(self, dx, dy, height):
        metres_per_pixel = 2 * self.distance * HALF_FOV / max(1, height)
        matrix = self.matrix()
        self.target += matrix.row(0).toVector3D() * (-dx * metres_per_pixel) + matrix.row(1).toVector3D() * (dy * metres_per_pixel)

    def zoom(self, steps):
        self.distance = max(.5, min(2000.0, self.distance * .88 ** steps))

    def look_from(self, name):
        self.yaw, self.pitch = VIEWS[name]
        self.orthographic = name == "2d"


class Projector:
    """Снимок камеры для окна заданного размера. У ортокамеры (вид 2D) лучи параллельны: у каждой точки экрана своё начало."""

    def __init__(self, camera, width, height):
        self.eye = camera.position()
        self.view = camera.matrix()
        self.width = width
        self.height = height
        self.focal = max(1, height) / 2 / HALF_FOV
        self.half = camera.half_height() if getattr(camera, "orthographic", False) else None
        self.forward = (camera.target - self.eye).normalized()

    def _flat(self, vector):
        scale = max(1, self.height) / 2 / self.half if self.half else self.focal / -vector.z()
        return QPointF(self.width / 2 + vector.x() * scale, self.height / 2 - vector.y() * scale)

    def point(self, world):
        """Точка на экране; None, если она позади камеры."""
        view_point = self.view.map(world)
        return self._flat(view_point) if view_point.z() < -NEAR else None

    def segment(self, start, end):
        """Отрезок на экране; часть позади камеры отрезается."""
        start, end = self.view.map(start), self.view.map(end)
        if start.z() > -NEAR and end.z() > -NEAR:
            return None
        if start.z() > -NEAR:
            start, end = end, start
        if end.z() > -NEAR:
            end = start + (end - start) * ((-NEAR - start.z()) / (end.z() - start.z()))
        return self._flat(start), self._flat(end)

    def polyline(self, points):
        return [line for pair in zip(points, points[1:]) if (line := self.segment(*pair))]

    def direction(self, pos):
        """Куда смотрит курсор."""
        if self.half:
            return self.forward
        inverse, _ok = self.view.inverted()
        return inverse.mapVector(QVector3D((pos.x() - self.width / 2) / self.focal,
                                           (self.height / 2 - pos.y()) / self.focal, -1)).normalized()

    def origin(self, pos):
        """Откуда идёт луч через точку экрана: у обычной камеры — из глаза, у ортокамеры — из своей точки плоскости камеры."""
        if not self.half:
            return self.eye
        inverse, _ok = self.view.inverted()
        metres = self.half * 2 / max(1, self.height)
        return self.eye + inverse.mapVector(QVector3D((pos.x() - self.width / 2) * metres, (self.height / 2 - pos.y()) * metres, 0))

    def metres_per_pixel(self, world):
        """Сколько метров в одном пикселе на глубине этой точки: ручки остаются одного размера на экране."""
        if self.half:
            return self.half * 2 / max(1, self.height)
        return QVector3D.dotProduct(world - self.eye, self.forward) / self.focal

    def look_at(self, world):
        """Куда смотрит камера на эту точку."""
        return self.forward if self.half else (world - self.eye).normalized()
