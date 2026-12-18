"""Квадратики у стрелок: двигать или растягивать сразу по двум осям."""
from dataclasses import dataclass

from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QColor, QPen, QPolygonF, QVector3D

# где на длине стрелок стоит квадрат
NEAR = .32
FAR = .58
PLANES = {"xy": "z", "yz": "x", "xz": "y"}      # квадрат -> ось, которая на него смотрит


@dataclass
class PlaneHandle:
    name: str                   # «xy»: какие оси
    color: str
    square: QPolygonF

    def distance(self, pos):
        return 0.0 if self.square.containsPoint(pos, Qt.FillRule.OddEvenFill) else 1e9

    def draw(self, painter, active):
        color = QColor(self.color)
        painter.setPen(QPen(color.lighter(130) if active else color, 2))
        color.setAlpha(150 if active else 80)
        painter.setBrush(color)
        painter.drawPolygon(self.square)


def plane_handles(projector, center, directions, length, colors):
    """Квадраты, которые видно не с ребра."""
    look = projector.look_at(center)
    for name, across in PLANES.items():
        if abs(QVector3D.dotProduct(look, directions[across])) < .15:
            continue
        first_side, second_side = (directions[axis] * length for axis in name)
        corners = [projector.point(center + first_side * along_first + second_side * along_second) for along_first, along_second in ((NEAR, NEAR), (FAR, NEAR), (FAR, FAR), (NEAR, FAR))]
        if all(corners):
            yield PlaneHandle(name, colors[across], QPolygonF(corners))


def slide(projector, center, normal, start, now):
    """Куда сдвинулась точка плоскости под курсором; None, если курсор ушёл за горизонт."""
    ends = []
    for pos in (start, now):
        way = projector.direction(QPointF(pos))
        start = projector.origin(QPointF(pos))
        across = QVector3D.dotProduct(way, normal)
        distance = QVector3D.dotProduct(center - start, normal) / across if abs(across) > 1e-4 else -1
        if distance <= 0:
            return None
        ends.append(start + way * distance)
    return ends[1] - ends[0]
