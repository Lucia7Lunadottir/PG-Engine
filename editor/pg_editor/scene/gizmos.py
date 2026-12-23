"""Значки света и камеры: куда смотрит, как далеко достаёт. Новый вид света = класс + строка в LIGHTS."""
from abc import ABC, abstractmethod
import math

from PyQt6.QtCore import QRectF, Qt
from PyQt6.QtGui import QColor, QPen, QVector3D

from ..core.transforms import ZERO
from .drawers import Drawer, circle

X_AXIS = QVector3D(1, 0, 0)
Y_AXIS = QVector3D(0, 1, 0)
Z_AXIS = QVector3D(0, 0, 1)
SUN_RADIUS = .45
SUN_LENGTH = 1.6
CAMERA_LENGTH = 2.2
SHORT = 1.0


class Pose:
    """Где объект и куда смотрит, без учёта размера."""

    def __init__(self, matrix):
        self.origin = matrix.map(ZERO)
        self.right, self.up, back = (matrix.mapVector(axis).normalized() for axis in (X_AXIS, Y_AXIS, Z_AXIS))
        self.forward = -back

    def at(self, forward=0.0, right=0.0, up=0.0):
        return self.origin + self.forward * forward + self.right * right + self.up * up


class Pencil:
    """Рисует линии мира на экране."""

    def __init__(self, painter, projector, color, width):
        self.p = painter
        self.projector = projector
        painter.setPen(QPen(color, width))

    def path(self, *points):
        for line in self.projector.polyline(list(points)):
            self.p.drawLine(*line)


class LightGizmo(ABC):
    @abstractmethod
    def draw(self, pencil, pose, values, selected):
        ...


class SunGizmo(LightGizmo):
    """Кружок и лучи в сторону, куда светит."""

    def draw(self, pencil, pose, values, selected):
        ring = circle(pose.origin, SUN_RADIUS, pose.right, pose.up, 24)
        pencil.path(*ring)
        for start in ring[:-1:3]:
            pencil.path(start, start + pose.forward * SUN_LENGTH)
        tip = pose.at(SUN_LENGTH * 1.5)
        pencil.path(pose.origin, tip)
        for side in (pose.right, pose.up):
            pencil.path(tip - pose.forward * .3 + side * .15, tip, tip - pose.forward * .3 - side * .15)


class PointGizmo(LightGizmo):
    """Сфера дальности. Маленький шарик — где свет уже не становится ярче."""

    def draw(self, pencil, pose, values, selected):
        for radius in (values["Range"], values["Range"] * .1) if selected else (.25,):
            for plane in ((X_AXIS, Y_AXIS), (Y_AXIS, Z_AXIS), (Z_AXIS, X_AXIS)):
                pencil.path(*circle(pose.origin, radius, *plane))


class SpotGizmo(LightGizmo):
    """Конус: дальность и угол; внутренний круг — где свет в полную силу."""

    def draw(self, pencil, pose, values, selected):
        length = values["Range"] if selected else min(SHORT, values["Range"])
        outer = math.radians(min(170, values["Angle"]) / 2)
        inner = outer * (1 - values["Softness"])
        for half in (outer, inner) if selected else (outer,):
            # край конуса лежит на сфере дальности, поэтому широкий конус не убегает в бесконечность
            center = pose.at(length * math.cos(half))
            radius = length * math.sin(half)
            ring = circle(center, radius, pose.right, pose.up, 36)
            pencil.path(*ring)
            if half == outer:
                for point in ring[:-1:9]:
                    pencil.path(pose.origin, point)
        pencil.path(pose.origin, pose.at(length))


class RectGizmo(LightGizmo):
    """Прямоугольная лампа: рамка в настоящий размер и стрелка туда, куда она светит."""

    def draw(self, pencil, pose, values, selected):
        side = pose.right * max(.01, values.get("Width", 1)) * .5
        up = pose.up * max(.01, values.get("Height", 1)) * .5
        origin = pose.origin
        pencil.path(origin - side - up, origin + side - up, origin + side + up, origin - side + up, origin - side - up)
        pencil.path(origin, pose.at(1))


LIGHTS = {"Directional": SunGizmo(), "Point": PointGizmo(), "Spot": SpotGizmo(), "Rect": RectGizmo()}


class LightDrawer(Drawer):
    def draw(self, painter, projector, matrix, values, highlight):
        pencil = Pencil(painter, projector, highlight or QColor(values["Color"]), 2 if highlight else 1.4)
        LIGHTS.get(values["Type"], LIGHTS["Point"]).draw(pencil, Pose(matrix), values, bool(highlight))
        if at := projector.point(matrix.map(ZERO)):
            painter.drawText(QRectF(at.x() - 14, at.y() - 14, 28, 28), Qt.AlignmentFlag.AlignCenter, "☀")


class CameraDrawer(Drawer):
    """Пирамида того, что видит камера; треугольник сверху показывает, где у неё верх."""

    def __init__(self, color="#d8cfe0"):
        self.color = color

    def draw(self, painter, projector, matrix, values, highlight):
        pose = Pose(matrix)
        pencil = Pencil(painter, projector, highlight or QColor(self.color), 2 if highlight else 1.4)
        half = CAMERA_LENGTH * math.tan(math.radians(min(150, values["FieldOfView"]) / 2))
        wide = half * 16 / 9
        corners = [pose.at(CAMERA_LENGTH, x * wide, y * half) for x, y in ((-1, 1), (1, 1), (1, -1), (-1, -1))]
        pencil.path(*corners, corners[0])
        for corner in corners:
            pencil.path(pose.origin, corner)
        pencil.path(pose.at(CAMERA_LENGTH, -wide * .3, half * 1.1), pose.at(CAMERA_LENGTH, 0, half * 1.5),
                    pose.at(CAMERA_LENGTH, wide * .3, half * 1.1), pose.at(CAMERA_LENGTH, -wide * .3, half * 1.1))
        pencil.path(pose.origin, pose.at(CAMERA_LENGTH * 1.4))
