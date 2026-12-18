"""Куда встанет объект, который тянут за середину. Новый способ привязки = класс + строка в PLACERS."""
from abc import ABC, abstractmethod

from PyQt6.QtGui import QQuaternion, QVector3D

from ...core import picking, scene_ops, shapes, transforms

VERTEX_REACH = 40               # пикселей
UP = QVector3D(0, 1, 0)


class Placer(ABC):
    """drag — начатое перетаскивание (MoveTool): before, center, corners, start."""

    @abstractmethod
    def place(self, ctx, drag, item, now):
        """Новая запись объекта или None."""


class PlanePlacer(Placer):
    """Двигать параллельно экрану; с привязкой — по клеткам."""

    def place(self, ctx, drag, item, now):
        projector = ctx.projector()
        snap = ctx.snap
        scale = projector.metres_per_pixel(drag.center)
        point = (now - drag.start) * scale
        shift = projector.view.row(0).toVector3D() * point.x() - projector.view.row(1).toVector3D() * point.y()
        return transforms.moved(ctx.scene, item, QVector3D(*(ctx.space.distance(snap, drag.center[index], shift[index]) for index in range(3))))


class SurfacePlacer(Placer):
    """Ставить на поверхность других объектов и на землю."""

    def place(self, ctx, drag, item, now):
        projector = ctx.projector()
        skip = scene_ops.descendants(ctx.doc, drag.before)
        start = projector.origin(now)
        hit = picking.cast(ctx.scene, start, projector.direction(now), skip)
        land = ctx.ground(now, snap=False)
        point, normal = (hit.point, hit.normal) if hit else (land, UP)
        if hit and land is not None and (land - start).length() < (hit.point - start).length() - .02:
            point = land
            normal = UP
        if point is None:
            return None
        anchor = list(drag.before)[-1]
        up = transforms.world_rotation(ctx.scene, anchor).rotatedVector(UP)
        reach = transforms.extent(ctx.scene, anchor, up if ctx.snap.align else normal)
        moved = transforms.moved(ctx.scene, item, point + normal * reach - drag.center)
        if moved and ctx.snap.align:
            moved = transforms.rotated(ctx.scene, moved, QQuaternion.rotationTo(drag.up, normal))
        return moved


class VertexPlacer(Placer):
    """Углом к углу другого объекта; если рядом углов нет — просто двигать."""

    def place(self, ctx, drag, item, now):
        projector = ctx.projector()

        def gap(corner):
            at = projector.point(corner)
            return 1e9 if at is None else (at - pos).manhattanLength()
        pos = drag.start
        own = min(drag.corners, key=gap)
        pos = now
        skip = scene_ops.descendants(ctx.doc, drag.before)
        others = [corner for key, value in ctx.scene.items() if key not in skip and shapes.of(value) and transforms.visible(ctx.scene, key)
                  for corner in picking.corners(ctx.scene, key)]
        target = min(others, key=gap, default=None)
        if target is None or gap(target) > VERTEX_REACH:
            return PLACERS["grid"].place(ctx, drag, item, now)
        return transforms.moved(ctx.scene, item, target - own)


PLACERS = {"grid": PlanePlacer(), "surface": SurfacePlacer(), "vertex": VertexPlacer()}
