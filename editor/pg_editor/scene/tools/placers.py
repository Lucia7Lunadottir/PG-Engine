"""Куда встанет объект, который тянут за середину. Новый способ привязки = класс + строка в PLACERS."""
from abc import ABC, abstractmethod

from PyQt6.QtGui import QQuaternion, QVector3D

from ...core import picking, scene_ops, shapes, transforms as tf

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
        forward = -projector.view.row(2).toVector3D()
        k = QVector3D.dotProduct(drag.center - projector.eye, forward) / projector.focal
        d = (now - drag.start) * k
        shift = projector.view.row(0).toVector3D() * d.x() - projector.view.row(1).toVector3D() * d.y()
        return tf.moved(ctx.scene, item, QVector3D(*(ctx.space.distance(snap, drag.center[i], shift[i]) for i in range(3))))


class SurfacePlacer(Placer):
    """Ставить на поверхность других объектов и на землю."""

    def place(self, ctx, drag, item, now):
        projector = ctx.projector()
        skip = scene_ops.descendants(ctx.doc, drag.before)
        hit = picking.cast(ctx.scene, projector.eye, projector.direction(now), skip)
        land = ctx.ground(now, snap=False)
        point, normal = (hit.point, hit.normal) if hit else (land, UP)
        if hit and land is not None and (land - projector.eye).length() < (hit.point - projector.eye).length() - .02:
            point = land
            normal = UP
        if point is None:
            return None
        anchor = list(drag.before)[-1]
        up = tf.world_rotation(ctx.scene, anchor).rotatedVector(UP)
        reach = tf.extent(ctx.scene, anchor, up if ctx.snap.align else normal)
        moved = tf.moved(ctx.scene, item, point + normal * reach - drag.center)
        if moved and ctx.snap.align:
            moved = tf.rotated(ctx.scene, moved, QQuaternion.rotationTo(drag.up, normal))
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
        others = [c for i, e in ctx.scene.items() if i not in skip and shapes.of(e) and tf.visible(ctx.scene, i)
                  for c in picking.corners(ctx.scene, i)]
        target = min(others, key=gap, default=None)
        if target is None or gap(target) > VERTEX_REACH:
            return PLACERS["grid"].place(ctx, drag, item, now)
        return tf.moved(ctx.scene, item, target - own)


PLACERS = {"grid": PlanePlacer(), "surface": SurfacePlacer(), "vertex": VertexPlacer()}
