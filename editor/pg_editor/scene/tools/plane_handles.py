"""Квадратики у стрелок: двигать или растягивать сразу по двум осям."""
from dataclasses import dataclass

from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QColor, QPen, QPolygonF, QVector3D

NEAR, FAR = .32, .58            # где на длине стрелок стоит квадрат
PLANES = {"xy": "z", "yz": "x", "xz": "y"}      # квадрат -> ось, которая на него смотрит


@dataclass
class PlaneHandle:
    name: str                   # «xy»: какие оси
    color: str
    square: QPolygonF

    def distance(self, pos):
        return 0.0 if self.square.containsPoint(pos, Qt.FillRule.OddEvenFill) else 1e9

    def draw(self, p, active):
        color = QColor(self.color)
        p.setPen(QPen(color.lighter(130) if active else color, 2))
        color.setAlpha(150 if active else 80)
        p.setBrush(color)
        p.drawPolygon(self.square)


def plane_handles(projector, center, directions, length, colors):
    """Квадраты, которые видно не с ребра."""
    look = (center - projector.eye).normalized()
    for name, across in PLANES.items():
        if abs(QVector3D.dotProduct(look, directions[across])) < .15:
            continue
        a, b = (directions[axis] * length for axis in name)
        corners = [projector.point(center + a * u + b * v) for u, v in ((NEAR, NEAR), (FAR, NEAR), (FAR, FAR), (NEAR, FAR))]
        if all(corners):
            yield PlaneHandle(name, colors[across], QPolygonF(corners))


def slide(projector, center, normal, start, now):
    """Куда сдвинулась точка плоскости под курсором; None, если курсор ушёл за горизонт."""
    ends = []
    for pos in (start, now):
        way = projector.direction(QPointF(pos))
        across = QVector3D.dotProduct(way, normal)
        t = QVector3D.dotProduct(center - projector.eye, normal) / across if abs(across) > 1e-4 else -1
        if t <= 0:
            return None
        ends.append(projector.eye + way * t)
    return ends[1] - ends[0]
