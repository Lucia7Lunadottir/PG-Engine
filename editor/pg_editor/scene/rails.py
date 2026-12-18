"""Рельсы камеры в сцене: плавная линия через точки — детей объекта с CameraPath. Та же кривая, что в движке (Rail)."""
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QColor, QPen, QVector3D

from ..core import transforms

STEPS = 16
COLOR = "#45b8ac"


def curve(points):
    """Точки плавной линии (Катмулл — Ром)."""
    if len(points) < 2:
        return list(points)
    result = []
    for index in range(len(points) - 1):
        before = points[max(0, index - 1)]
        start = points[index]
        end = points[index + 1]
        after = points[min(len(points) - 1, index + 2)]
        for step in range(STEPS):
            fraction = step / STEPS
            result.append((start * 2 + (end - before) * fraction + (before * 2 - start * 5 + end * 4 - after) * (fraction * fraction) + (start * 3 - before - end * 3 + after) * (fraction * fraction * fraction)) * .5)
    return [*result, points[-1]]


def points_of(doc, path_id):
    scene = doc.data["scene"]
    points = [QVector3D(transforms.origin(scene, entity_id)) for entity_id, entity in doc.ordered("scene") if entity["parent"] == path_id and not entity["folder"]]
    closed = scene[path_id]["components"]["CameraPath"].get("Closed")
    return [*points, points[0]] if closed and len(points) > 2 else points


SPLINE_COLORS = {"Road": "#c9a46a", "River": "#4aa3e0", "Mask": "#8fc24f"}


def paint(painter, projector, doc, hidden=frozenset()):
    """Рельсы камеры и сплайны земли: одна и та же линия через точки-детей."""
    scene = doc.data["scene"]
    for item_id, entity in scene.items():
        parts = entity["components"]
        if not transforms.visible(scene, item_id):
            continue
        if "CameraPath" in parts and "CameraPath" not in hidden:
            points = points_of(doc, item_id)
            color = COLOR
        elif "TerrainSpline" in parts and "TerrainSpline" not in hidden:
            values = parts["TerrainSpline"]
            points = [QVector3D(transforms.origin(scene, entity_id)) for entity_id, entity in doc.ordered("scene") if entity["parent"] == item_id and not entity["folder"]]
            if values.get("Closed") and len(points) > 2:
                points = [*points, points[0]]
            color = SPLINE_COLORS.get(values.get("Mode"), COLOR)
        else:
            continue
        _line(painter, projector, points, color)


def _line(painter, projector, points, color):
    painter.setPen(QPen(QColor(color), 2.5))
    for line in projector.polyline(curve(points)):
        painter.drawLine(*line)
    painter.setBrush(QColor(color))
    for number, point in enumerate(points, 1):
        if at := projector.point(point):
            painter.drawEllipse(at, 5, 5)
            painter.drawText(at + QPointF(8, -6), str(number))
