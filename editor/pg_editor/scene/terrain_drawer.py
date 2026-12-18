"""Ландшафт в окне сцены. Черновой вид; красивый нарисует движок."""
import numpy
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QColor, QPainter, QPolygonF

from ..core.land.terrain import LAYERS, Terrain
from ..core.transforms import ZERO
from .camera import NEAR
from .drawers import Drawer

CELLS = 64                  # клеток по стороне: черновик не подробнее
SUN = numpy.array([.75, .5, .2])           # низкое солнце: холмы видны лучше


class TerrainDrawer(Drawer):
    def draw(self, painter, projector, matrix, values, highlight):
        terrain = Terrain(values, matrix.map(ZERO))
        points = self._points(terrain)
        view = numpy.array(projector.view.data()).reshape(4, 4).T
        eye = points @ view[:3, :3].T + view[:3, 3]
        with numpy.errstate(divide="ignore", invalid="ignore"):
            scale = max(1, projector.height) / 2 / projector.half if projector.half else projector.focal / -eye[..., 2]
            screen = numpy.stack([projector.width / 2 + eye[..., 0] * scale, projector.height / 2 - eye[..., 1] * scale], -1)
        self._quads(painter, screen, eye[..., 2], self._colors(terrain, values, points))

    @staticmethod
    def _points(terrain):
        xs, zs = terrain.axes()
        gx, gz = numpy.meshgrid(xs[::terrain.cells // CELLS], zs[::terrain.cells // CELLS])
        stride = terrain.cells // CELLS
        return numpy.stack([gx, terrain.heights[::stride, ::stride] + terrain.center.y(), gz], -1)

    @staticmethod
    def _colors(terrain, values, points):
        layers = numpy.array([QColor(values.get(f"Layer{step + 1}", "#808080")).getRgb()[:3] for step in range(LAYERS)], float)
        stride = terrain.cells // CELLS
        weights = terrain.paint[:-1:stride, :-1:stride].astype(float)
        weights /= numpy.maximum(weights.sum(-1, keepdims=True), 1)
        normal = numpy.cross(points[1:, :-1] - points[:-1, :-1], points[:-1, 1:] - points[:-1, :-1])
        normal /= numpy.linalg.norm(normal, axis=-1, keepdims=True)
        light = .3 + 1.1 * numpy.clip(normal @ (SUN / numpy.linalg.norm(SUN)), 0, 1)
        return numpy.clip(weights @ layers * light[..., None], 0, 255).astype(int)

    @staticmethod
    def _quads(painter, screen, depth, colors):
        corners = (slice(None, -1), slice(None, -1)), (slice(None, -1), slice(1, None)), \
                  (slice(1, None), slice(1, None)), (slice(1, None), slice(None, -1))
        quads = numpy.stack([screen[corner] for corner in corners], 2).reshape(-1, 4, 2)
        depths = numpy.stack([depth[corner] for corner in corners], 2).reshape(-1, 4)
        colors = colors.reshape(-1, 3)
        view = painter.viewport()
        low = quads.min(1)
        high = quads.max(1)
        with numpy.errstate(invalid="ignore"):
            seen = ((depths < -NEAR).all(1) & (high[:, 0] > 0) & (high[:, 1] > 0)
                    & (low[:, 0] < view.width()) & (low[:, 1] < view.height()))
        order = numpy.flatnonzero(seen)
        order = order[numpy.argsort(depths[order].mean(1))]        # дальние первыми
        painter.save()
        painter.setRenderHint(QPainter.RenderHint.Antialiasing, False)
        painter.setPen(Qt.PenStyle.NoPen)
        for quad, color in zip(quads[order].tolist(), colors[order].tolist()):
            painter.setBrush(QColor(*color))
            painter.drawConvexPolygon(QPolygonF([QPointF(*corner) for corner in quad]))
        painter.restore()
