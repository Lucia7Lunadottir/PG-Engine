"""Рельсы камеры в сцене: плавная линия через точки — детей объекта с CameraPath. Та же кривая, что в движке (Rail)."""
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QColor, QPen, QVector3D

from ..core import transforms as tf

STEPS = 16
COLOR = "#45b8ac"


def curve(points):
    """Точки плавной линии (Катмулл — Ром)."""
    if len(points) < 2:
        return list(points)
    result = []
    for i in range(len(points) - 1):
        a = points[max(0, i - 1)]
        b = points[i]
        c = points[i + 1]
        d = points[min(len(points) - 1, i + 2)]
        for n in range(STEPS):
            t = n / STEPS
            result.append((b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * (t * t) + (b * 3 - a - c * 3 + d) * (t * t * t)) * .5)
    return [*result, points[-1]]


def points_of(doc, path_id):
    scene = doc.data["scene"]
    points = [QVector3D(tf.origin(scene, i)) for i, e in doc.ordered("scene") if e["parent"] == path_id and not e["folder"]]
    closed = scene[path_id]["components"]["CameraPath"].get("Closed")
    return [*points, points[0]] if closed and len(points) > 2 else points


SPLINE_COLORS = {"Road": "#c9a46a", "River": "#4aa3e0", "Mask": "#8fc24f"}


def paint(p, projector, doc, hidden=frozenset()):
    """Рельсы камеры и сплайны земли: одна и та же линия через точки-детей."""
    scene = doc.data["scene"]
    for item_id, entity in scene.items():
        parts = entity["components"]
        if not tf.visible(scene, item_id):
            continue
        if "CameraPath" in parts and "CameraPath" not in hidden:
            points = points_of(doc, item_id)
            color = COLOR
        elif "TerrainSpline" in parts and "TerrainSpline" not in hidden:
            values = parts["TerrainSpline"]
            points = [QVector3D(tf.origin(scene, i)) for i, e in doc.ordered("scene") if e["parent"] == item_id and not e["folder"]]
            if values.get("Closed") and len(points) > 2:
                points = [*points, points[0]]
            color = SPLINE_COLORS.get(values.get("Mode"), COLOR)
        else:
            continue
        _line(p, projector, points, color)


def _line(p, projector, points, color):
    p.setPen(QPen(QColor(color), 2.5))
    for line in projector.polyline(curve(points)):
        p.drawLine(*line)
    p.setBrush(QColor(color))
    for number, point in enumerate(points, 1):
        if at := projector.point(point):
            p.drawEllipse(at, 5, 5)
            p.drawText(at + QPointF(8, -6), str(number))
