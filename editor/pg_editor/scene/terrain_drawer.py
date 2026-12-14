"""Ландшафт в окне сцены. Черновой вид; красивый нарисует движок."""
import numpy as np
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QColor, QPainter, QPolygonF

from ..core.land.terrain import LAYERS, Terrain
from ..core.transforms import ZERO
from .camera import NEAR
from .drawers import Drawer

CELLS = 64                  # клеток по стороне: черновик не подробнее
SUN = np.array([.75, .5, .2])           # низкое солнце: холмы видны лучше


class TerrainDrawer(Drawer):
    def draw(self, p, projector, matrix, values, highlight):
        terrain = Terrain(values, matrix.map(ZERO))
        points = self._points(terrain)
        view = np.array(projector.view.data()).reshape(4, 4).T
        eye = points @ view[:3, :3].T + view[:3, 3]
        with np.errstate(divide="ignore", invalid="ignore"):
            k = projector.focal / -eye[..., 2]
            screen = np.stack([projector.width / 2 + eye[..., 0] * k, projector.height / 2 - eye[..., 1] * k], -1)
        self._quads(p, screen, eye[..., 2], self._colors(terrain, values, points))

    @staticmethod
    def _points(terrain):
        xs, zs = terrain.axes()
        gx, gz = np.meshgrid(xs[::terrain.cells // CELLS], zs[::terrain.cells // CELLS])
        stride = terrain.cells // CELLS
        return np.stack([gx, terrain.heights[::stride, ::stride] + terrain.center.y(), gz], -1)

    @staticmethod
    def _colors(terrain, values, points):
        layers = np.array([QColor(values.get(f"Layer{n + 1}", "#808080")).getRgb()[:3] for n in range(LAYERS)], float)
        stride = terrain.cells // CELLS
        weights = terrain.paint[:-1:stride, :-1:stride].astype(float)
        weights /= np.maximum(weights.sum(-1, keepdims=True), 1)
        normal = np.cross(points[1:, :-1] - points[:-1, :-1], points[:-1, 1:] - points[:-1, :-1])
        normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
        light = .3 + 1.1 * np.clip(normal @ (SUN / np.linalg.norm(SUN)), 0, 1)
        return np.clip(weights @ layers * light[..., None], 0, 255).astype(int)

    @staticmethod
    def _quads(p, screen, depth, colors):
        corners = (slice(None, -1), slice(None, -1)), (slice(None, -1), slice(1, None)), \
                  (slice(1, None), slice(1, None)), (slice(1, None), slice(None, -1))
        quads = np.stack([screen[c] for c in corners], 2).reshape(-1, 4, 2)
        depths = np.stack([depth[c] for c in corners], 2).reshape(-1, 4)
        colors = colors.reshape(-1, 3)
        view = p.viewport()
        low = quads.min(1)
        high = quads.max(1)
        with np.errstate(invalid="ignore"):
            seen = ((depths < -NEAR).all(1) & (high[:, 0] > 0) & (high[:, 1] > 0)
                    & (low[:, 0] < view.width()) & (low[:, 1] < view.height()))
        order = np.flatnonzero(seen)
        order = order[np.argsort(depths[order].mean(1))]        # дальние первыми
        p.save()
        p.setRenderHint(QPainter.RenderHint.Antialiasing, False)
        p.setPen(Qt.PenStyle.NoPen)
        for quad, color in zip(quads[order].tolist(), colors[order].tolist()):
            p.setBrush(QColor(*color))
            p.drawConvexPolygon(QPolygonF([QPointF(*c) for c in quad]))
        p.restore()
