"""Как выглядит каждый компонент в окне сцены. Новый вид = новый класс + строка в DRAWERS."""
from abc import ABC, abstractmethod
import math

from PyQt6.QtCore import QRectF, Qt
from PyQt6.QtGui import QColor, QMatrix4x4, QPen, QPolygonF, QVector3D

from ..core.shapes import box
from ..core.transforms import ZERO, vector

CUBE = [QVector3D(x, y, z) for x in (-.5, .5) for y in (-.5, .5) for z in (-.5, .5)]
EDGES = [(angle, step) for angle in range(8) for step in range(angle + 1, 8) if (angle ^ step).bit_count() == 1]
FACES = ((0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5))


def circle(center, radius, across=QVector3D(1, 0, 0), up=QVector3D(0, 0, 1), steps=48):
    return [center + (across * math.cos(angle) + up * math.sin(angle)) * radius
            for angle in (math.tau * index / steps for index in range(steps + 1))]


def draw_box(painter, projector, matrix, pen, fill):
    points = [matrix.map(corner) for corner in CUBE]
    flat = [projector.point(point) for point in points]
    if all(flat):
        painter.setPen(Qt.PenStyle.NoPen)
        painter.setBrush(fill)
        for face in FACES:
            painter.drawPolygon(QPolygonF([flat[corner_index] for corner_index in face]))
    painter.setPen(pen)
    for start_corner, end_corner in EDGES:
        if line := projector.segment(points[start_corner], points[end_corner]):
            painter.drawLine(*line)


class Drawer(ABC):
    @abstractmethod
    def draw(self, painter, projector, matrix, values, highlight):
        """highlight — цвет выделения или None."""


class MeshDrawer(Drawer):
    def draw(self, painter, projector, matrix, values, highlight):
        color = QColor(values["Color"])
        fill = QColor(color)
        fill.setAlpha(70)
        draw_box(painter, projector, _sized(matrix, values), QPen(highlight or color, 2.4 if highlight else 1.4), fill)


def _sized(matrix, values):
    result = QMatrix4x4(matrix)
    middle, size = box(values)
    result.translate(middle)
    result.scale(vector(size))
    return result


class ZoneDrawer(Drawer):
    """Зона света или темноты."""
    def draw(self, painter, projector, matrix, values, highlight):
        color = QColor(values["Color"])
        dark = values["Mode"] == "Darkness"
        fill = QColor("#05050f") if dark else QColor(color)
        fill.setAlpha(80 if dark else 22)
        box = QMatrix4x4(matrix)
        box.scale(vector(values["Size"]))
        style = Qt.PenStyle.DashLine if dark else Qt.PenStyle.SolidLine
        draw_box(painter, projector, box, QPen(highlight or color, 2, style), fill)


class RingDrawer(Drawer):
    """Область, по которой расходится толпа."""
    def draw(self, painter, projector, matrix, values, highlight):
        painter.setPen(QPen(highlight or QColor("#c8b0e8"), 1.4, Qt.PenStyle.DashLine))
        for line in projector.polyline(circle(matrix.map(ZERO), values["Radius"])):
            painter.drawLine(*line)


class MarkDrawer(Drawer):
    """Значок для того, у чего нет тела."""
    def __init__(self, mark):
        self.mark = mark

    def draw(self, painter, projector, matrix, _values, highlight):
        if at := projector.point(matrix.map(ZERO)):
            painter.setPen(highlight or QColor("#d8cfe0"))
            painter.drawText(QRectF(at.x() - 14, at.y() - 14, 28, 28), Qt.AlignmentFlag.AlignCenter, self.mark)


class SoundDrawer(Drawer):
    """Где слышно: до внутреннего круга — в полную силу, за внешним — тишина. Круги — только у выделенного."""
    def draw(self, painter, projector, matrix, values, highlight):
        at = matrix.map(ZERO)
        if mark := projector.point(at):
            painter.setPen(highlight or QColor("#e8925a"))
            painter.drawText(QRectF(mark.x() - 14, mark.y() - 14, 28, 28), Qt.AlignmentFlag.AlignCenter, "♪")
        if not highlight or not values["Spatial"]:
            return
        for radius, style in ((values["MinDistance"], Qt.PenStyle.SolidLine), (values["MaxDistance"], Qt.PenStyle.DashLine)):
            painter.setPen(QPen(QColor("#e8925a"), 1.4, style))
            for across, up in (((1, 0, 0), (0, 0, 1)), ((1, 0, 0), (0, 1, 0)), ((0, 0, 1), (0, 1, 0))):
                for line in projector.polyline(circle(at, radius, QVector3D(*across), QVector3D(*up))):
                    painter.drawLine(*line)


class AreaDrawer(Drawer):
    """Зона размером с объект."""
    def __init__(self, color):
        self.color = color

    def draw(self, painter, projector, matrix, _values, highlight):
        fill = QColor(self.color)
        fill.setAlpha(22)
        draw_box(painter, projector, matrix, QPen(highlight or QColor(self.color), 1.6), fill)


class SizedBoxDrawer(Drawer):
    """Коробка из поля Size компонента: Reflection Probe, декаль (как SizedBoxMark в движке)."""
    def __init__(self, color):
        self.color = color

    def draw(self, painter, projector, matrix, values, highlight):
        fill = QColor(self.color)
        fill.setAlpha(14)
        box = QMatrix4x4(matrix)
        box.scale(vector(values["Size"]))
        draw_box(painter, projector, box, QPen(highlight or QColor(self.color), 1.4), fill)


class WheelDrawer(Drawer):
    """Колесо: круг на всю пружину вниз и линия её хода (как WheelMark в движке)."""
    COLOR = "#8fd18f"

    def draw(self, painter, projector, matrix, values, highlight):
        radius, travel = values.get("Radius", .35), values.get("SuspensionDistance", .3)
        pen = QPen(highlight or QColor(self.COLOR), 1.6)
        points = [QVector3D(0, -travel + radius * math.sin(step * math.pi / 16), radius * math.cos(step * math.pi / 16)) for step in range(33)]
        points.append(QVector3D(0, 0, 0))
        points.append(QVector3D(0, -travel - radius, 0))
        mapped = [matrix.map(point) for point in points]
        painter.setPen(pen)
        for first, second in [*zip(mapped[:32], mapped[1:33]), (mapped[33], mapped[34])]:
            if line := projector.segment(first, second):
                painter.drawLine(*line)


class ProbesDrawer(Drawer):
    """Light Probes: коробка, где считается свет, а у выделенного — точки сетки, как пробы (её слова 10.12: «Light Probes без гизмо»).
    Точек бывает миллион (500×250×500 по метру): рисуем не больше MOST, шаг между ними тогда крупнее настоящего."""
    MOST = 1200
    COLOR = "#f0c94a"

    def draw(self, painter, projector, matrix, values, highlight):
        size = vector(values["Size"])
        color = QColor(highlight or self.COLOR)
        fill = QColor(self.COLOR)
        fill.setAlpha(12)
        shape = QMatrix4x4(matrix)
        shape.scale(size)
        draw_box(painter, projector, shape, QPen(color, 1.6, Qt.PenStyle.DashLine), fill)
        if highlight:
            self._points(painter, projector, matrix, size, max(float(values.get("Step", 1) or 1), .1))

    def _points(self, painter, projector, matrix, size, step):
        counts = [max(int(size[index] / step), 1) for index in range(3)]
        while counts[0] * counts[1] * counts[2] > self.MOST:
            counts = [max(count // 2, 1) for count in counts]
        painter.setPen(Qt.PenStyle.NoPen)
        painter.setBrush(QColor(self.COLOR))
        for x_index in range(counts[0] + 1):
            for y_index in range(counts[1] + 1):
                for z_index in range(counts[2] + 1):
                    local = QVector3D(size[0] * (x_index / counts[0] - .5), size[1] * (y_index / counts[1] - .5), size[2] * (z_index / counts[2] - .5))
                    if at := projector.point(matrix.map(local)):
                        painter.drawEllipse(at, 2.2, 2.2)


# поверх картинки движка
OVERLAY = {"LightZone": ZoneDrawer(), "LightProbes": ProbesDrawer(), "Crowd": RingDrawer(),
           "VolumetricFog": MarkDrawer("☁"), "AudioSource": SoundDrawer(), "MusicZone": AreaDrawer("#b08ae0"), "ReverbZone": AreaDrawer("#6fb0d8"),
           "ReflectionProbe": SizedBoxDrawer("#9fd8f0"), "WheelCollider": WheelDrawer(), "Decal": SizedBoxDrawer("#f0a35a")}
# когда движка нет
SKETCH = {**OVERLAY, "MeshRenderer": MeshDrawer()}
