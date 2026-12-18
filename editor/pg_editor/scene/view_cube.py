"""Оси в углу сцены: щёлкнули по оси — смотрим вдоль неё."""
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QColor, QFont, QPen, QVector3D

from ..kit import qt

ARM = 34
MARGIN = 58
BALL = 10
# ось -> (направление, цвет, (поворот, наклон) камеры)
AXES = {"x": (QVector3D(1, 0, 0), "#f0616d", (90.0, 0.0)), "y": (QVector3D(0, 1, 0), "#7bd88f", (0.0, 89.0)),
        "z": (QVector3D(0, 0, 1), "#5ca8ff", (0.0, 0.0)), "-x": (QVector3D(-1, 0, 0), "#f0616d", (-90.0, 0.0)),
        "-y": (QVector3D(0, -1, 0), "#7bd88f", (0.0, -89.0)), "-z": (QVector3D(0, 0, -1), "#5ca8ff", (180.0, 0.0))}


class ViewCube:
    def __init__(self, camera):
        self.camera = camera

    def _balls(self, width):
        """[(глубина, ось, точка)], дальние первыми."""
        view = self.camera.matrix()
        center = QPointF(width - MARGIN, MARGIN)
        result = []
        for name, (way, _color, _look) in AXES.items():
            vector = view.mapVector(way)
            result.append((vector.z(), name, center + QPointF(vector.x(), -vector.y()) * ARM))
        return sorted(result)

    def press(self, pos, width):
        """True, если щёлкнули по оси."""
        for _depth, name, at in reversed(self._balls(width)):
            if (at - QPointF(pos)).manhattanLength() < BALL * 1.6:
                self.camera.yaw, self.camera.pitch = AXES[name][2]
                return True
        return False

    def paint(self, painter, width):
        center = QPointF(width - MARGIN, MARGIN)
        painter.setPen(Qt.PenStyle.NoPen)
        painter.setBrush(qt.theme_color("crust", 110))
        painter.drawEllipse(center, ARM + 16, ARM + 16)
        font = QFont(painter.font())
        font.setBold(True)
        painter.setFont(font)
        for depth, name, at in self._balls(width):
            color = QColor(AXES[name][1])
            color.setAlphaF(.55 + .45 * (depth + 1) / 2)
            if len(name) == 1:
                painter.setPen(QPen(color, 3))
                painter.drawLine(center, at)
            painter.setPen(QPen(color, 2))
            painter.setBrush(color if len(name) == 1 else Qt.BrushStyle.NoBrush)
            painter.drawEllipse(at, BALL if len(name) == 1 else BALL - 3, BALL if len(name) == 1 else BALL - 3)
            if len(name) == 1:
                painter.setPen(QColor("#101010"))
                painter.drawText(int(at.x() - BALL), int(at.y() - BALL), 2 * BALL, 2 * BALL, Qt.AlignmentFlag.AlignCenter, name.upper())
        font.setBold(False)
        painter.setFont(font)
