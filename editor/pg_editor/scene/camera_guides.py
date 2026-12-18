"""Рамки композиции в окне «Игра», как у Cinemachine: мёртвая и мягкая зоны выделенной камеры."""
from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QColor, QPen


def paint(painter, area, values):
    """values — компонент VirtualCamera."""
    if values.get("RotationControl") != "RotationComposer":
        return
    middle = QPointF(area.center().x() + values["ScreenX"] * area.width(), area.center().y() - values["ScreenY"] * area.height())

    def zone(x, y):
        size = QPointF(x * area.width() / 2, y * area.height() / 2)
        return QRectF(middle - size, middle + size)
    soft = zone(values["SoftZoneX"], values["SoftZoneY"])
    dead = zone(values["DeadZoneX"], values["DeadZoneY"])
    painter.setBrush(Qt.BrushStyle.NoBrush)
    painter.setPen(QPen(QColor(80, 160, 255, 170), 1.5, Qt.PenStyle.DashLine))
    painter.drawRect(soft)
    painter.setPen(QPen(QColor(255, 210, 60, 220), 1.5))
    painter.drawRect(dead)
    painter.drawLine(middle - QPointF(8, 0), middle + QPointF(8, 0))
    painter.drawLine(middle - QPointF(0, 8), middle + QPointF(0, 8))
