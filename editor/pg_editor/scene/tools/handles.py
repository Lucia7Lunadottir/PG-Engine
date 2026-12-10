"""Инструменты с ручками: двигать, вращать, растягивать."""
from abc import abstractmethod
from dataclasses import dataclass
import itertools
import math

from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QColor, QPen, QQuaternion, QVector3D

from ...core import picking, scene_ops, shapes, transforms as tf
from ...core.schema import Field
from ..drawers import circle
from .base import Tool
from .placers import PLACERS, UP
from .plane_handles import PLANES, plane_handles, slide
from .spaces import SPACES
from .select import SelectTool

COLORS = {"x": "#f0616d", "y": "#7bd88f", "z": "#5ca8ff"}
_gesture = itertools.count(1)


@dataclass
class Handle:
    name: str
    color: str
    lines: list             # отрезки на экране [(QPointF, QPointF)]
    tip: bool = True

    def distance(self, pos):
        return min((_to_segment(pos, a, b) for a, b in self.lines), default=1e9)

    def draw(self, p, active):
        color = QColor(self.color)
        p.setPen(QPen(color.lighter(140) if active else color, 5 if active else 3))
        for a, b in self.lines:
            p.drawLine(a, b)
        if self.tip and self.lines:
            p.setBrush(color)
            p.drawEllipse(self.lines[-1][1], 6, 6)


def _to_segment(p, a, b):
    d = b - a
    length2 = QPointF.dotProduct(d, d)
    t = max(0.0, min(1.0, QPointF.dotProduct(p - a, d) / length2)) if length2 else 0.0
    near = a + d * t
    return math.hypot(near.x() - p.x(), near.y() - p.y())


class HandleTool(Tool):
    GRAB = 10

    def __init__(self, context):
        super().__init__(context)
        self.selector = SelectTool(context)     # мимо ручек — обычный выбор
        self.drag = None

    # --- что рисуют и делают наследники ---
    @abstractmethod
    def handles(self):
        ...

    @abstractmethod
    def changed(self, item, start, now):
        """Новая запись объекта; item — каким он был в начале перетаскивания."""

    def began(self):
        """Перетаскивание началось: запомнить, что нужно."""

    BONE_KIND = None                # что гизмо делает с костью: "Turn" — вращать, "Place" — двигать; None — с костями не работает

    def bone_kind(self):
        return self.BONE_KIND

    def bone_change(self, start, now):
        """Что сделали с костью: {"axis", "angle"} или {"shift"}; None — ничего."""
        return None

    # --- общее ---
    def pivot(self):
        if (bone := self._bone()) is not None:
            return bone.at(bone.bone)
        ids = self.ids()
        return tf.origin(self.ctx.scene, ids[-1]) if ids else None

    def ids(self):
        return scene_ops.movable(self.ctx.doc, [i for i in self.ctx.doc.selection["scene"] if i in self.ctx.scene])

    def directions(self):
        """Куда смотрят оси x, y, z у ручек. У кости — её оси (Local) или оси мира."""
        if (bone := self._bone()) is not None:
            return bone.axes(bone.bone) if self.ctx.space_name == "local" else {"x": QVector3D(1, 0, 0), "y": QVector3D(0, 1, 0), "z": QVector3D(0, 0, 1)}
        return self.ctx.space.axes(self.ctx.scene, self.ids()[-1])

    def _bone(self):
        return self.ctx.bone() if self.bone_kind() else None

    def length(self):
        return max(.3, (self.pivot() - self.ctx.camera.position()).length() * .14)

    def all_handles(self):
        """Спрятанные ручки мышь не ловят."""
        return self.handles() if self.ctx.gizmos.shows("handles") and self.pivot() is not None else []

    def handle_at(self, pos):
        best = min(self.all_handles(), key=lambda h: h.distance(pos), default=None)
        return best if best and best.distance(pos) < self.GRAB else None

    def press(self, pos, additive):
        handle = self.handle_at(pos)
        if handle is None:
            return self.selector.press(pos, additive)
        self.drag = handle
        self.start, self.merge = pos, (self.name, next(_gesture))
        if (bone := self._bone()) is not None:          # кость: ключ запишет окно «Анимация», объект стоит
            self.before, self.center, self.reach, self.axes = {}, self.pivot(), self.length(), self.directions()
            return bone.begin(self.bone_kind())
        self.before = {i: self.ctx.scene[i] for i in self.ids()}
        self.center, self.reach = self.pivot(), self.length()
        self.axes = self.directions()           # запоминаем: при вращении свои оси поедут вместе с объектом
        self.began()

    def move(self, pos):
        if self.drag is None:
            return self.selector.move(pos)
        if (bone := self._bone()) is not None:
            if (change := self.bone_change(self.start, pos)) is not None:
                bone.drag(self.bone_kind(), change)
            return
        changes = {i: self.changed(item, self.start, pos) for i, item in self.before.items() if i in self.ctx.scene}
        self.ctx.doc.edit("edit.move", "scene", {i: v for i, v in changes.items() if v}, self.merge)

    def release(self, pos):
        if self.drag is None:
            self.selector.release(pos)
        self.drag = None

    def cancel(self):
        self.drag = None
        self.selector.cancel()

    def paint(self, p):
        self.selector.paint(p)
        for handle in self.all_handles():
            handle.draw(p, bool(self.drag) and self.drag.name == handle.name)

    def squares(self):
        """Квадратики между стрелками."""
        return list(plane_handles(self.ctx.projector(), self.pivot(), self.directions(), self.length(), COLORS))

    def along(self, start, now):
        """На сколько длин ручки сдвинули мышь вдоль неё."""
        a, b = self.drag.lines[0]
        d = b - a
        length2 = QPointF.dotProduct(d, d)
        return QPointF.dotProduct(now - start, d) / length2 if length2 > 100 else 0.0

    def axis_handles(self, directions, gap=.25):
        """Ручки-отрезки; у самого центра пусто, чтобы щелчок там выбирал объект."""
        projector, center, length = self.ctx.projector(), self.pivot(), self.length()
        for name, direction in directions.items():
            ends = projector.point(center + direction * (length * gap)), projector.point(center + direction * length)
            if all(ends) and (ends[1] - ends[0]).manhattanLength() > 8:     # ось не смотрит прямо в камеру
                yield Handle(name, COLORS[name], [ends])


class MoveTool(HandleTool):
    name, shortcut = "move", "W"
    GAP = .25
    BONE_KIND = "Place"
    # Auto IK, как в Blender (её 10.12): тянешь кость — поворачиваются Chain её родителей, а не сдвигается она сама
    # Hint — объект, в сторону которого сгибается колено или локоть, как pole target в Blender и Hint в Unity
    options = (Field("AutoIK", "bool", False), Field("Chain", "int", 2, min=1, max=12), Field("Hint", "entity", ""))

    def bone_kind(self):
        return "Reach" if self.values.get("AutoIK") else "Place"

    def bone_change(self, start, now):
        """Сдвиг кости в мире: вдоль стрелки или по плоскости (белый крестик у кости не работает — непонятно, куда)."""
        if self.drag.name in PLANES:
            shift = slide(self.ctx.projector(), self.center, self.axes[PLANES[self.drag.name]], start, now)
            return {"shift": [shift.x(), shift.y(), shift.z()]} if shift is not None else None
        if self.drag.name not in self.axes:
            return None
        shift = self.axes[self.drag.name] * (self.along(start, now) * self.reach * (1 - self.GAP))
        return {"shift": [shift.x(), shift.y(), shift.z()]}

    def handles(self):
        result = [*self.axis_handles(self.directions(), self.GAP), *self.squares()]
        if hub := self.ctx.projector().point(self.pivot()):
            result.append(Handle("free", "#e8dcf4", [(hub - QPointF(7, 0), hub + QPointF(7, 0)),
                                                     (hub - QPointF(0, 7), hub + QPointF(0, 7))], tip=False))
        return result

    def began(self):
        anchor = list(self.before)[-1]
        self.up = tf.world_rotation(self.ctx.scene, anchor).rotatedVector(UP)
        self.corners = picking.corners(self.ctx.scene, anchor) if shapes.of(self.ctx.scene[anchor]) else [self.center]

    def changed(self, item, start, now):
        if self.drag.name == "free":
            snap = self.ctx.snap
            return PLACERS[snap.target if snap.active else "grid"].place(self.ctx, self, item, now)
        if self.drag.name in PLANES:
            return self._slid(item, start, now)
        way = self.along(start, now) * self.reach * (1 - self.GAP)
        axis = self.axes[self.drag.name]
        way = self.ctx.space.distance(self.ctx.snap, QVector3D.dotProduct(self.center, axis), way)
        return tf.moved(self.ctx.scene, item, axis * way)


    def _slid(self, item, start, now):
        """Сдвиг сразу по двум осям."""
        shift = slide(self.ctx.projector(), self.center, self.axes[PLANES[self.drag.name]], start, now)
        if shift is None:
            return None
        total = QVector3D()
        for name in self.drag.name:
            axis = self.axes[name]
            total += axis * self.ctx.space.distance(self.ctx.snap, QVector3D.dotProduct(self.center, axis), QVector3D.dotProduct(shift, axis))
        return tf.moved(self.ctx.scene, item, total)


class RotateTool(HandleTool):
    name, shortcut = "rotate", "E"
    BONE_KIND = "Turn"

    def bone_change(self, start, now):
        if (angle := self._angle(start, now)) is None:
            return None
        axis = self.axes[self.drag.name]
        return {"axis": [axis.x(), axis.y(), axis.z()], "angle": angle}

    def _angle(self, start, now):
        """На сколько градусов повернули вокруг оси ручки (с магнитом), None — центр за камерой."""
        hub = self.ctx.projector().point(self.center)
        if hub is None:
            return None
        angle = math.degrees(_angle(hub, now) - _angle(hub, start))
        if QVector3D.dotProduct(self.axes[self.drag.name], self.ctx.camera.position() - self.center) < 0:
            angle = -angle                      # на ось смотрим сзади
        return self.ctx.space.angle(self.ctx.snap, (angle + 180) % 360 - 180)

    def handles(self):
        x, y, z = self.directions().values()
        projector, center = self.ctx.projector(), self.pivot()
        return [Handle(n, COLORS[n], projector.polyline(circle(center, self.length(), *plane)), tip=False)
                for n, plane in (("x", (y, z)), ("y", (z, x)), ("z", (x, y)))]

    def changed(self, item, start, now):
        if (turn := self._angle(start, now)) is None:
            return None
        return tf.rotated(self.ctx.scene, item, QQuaternion.fromAxisAndAngle(self.axes[self.drag.name], turn))


def _angle(center, p):
    return math.atan2(center.y() - p.y(), p.x() - center.x())


class ScaleTool(HandleTool):
    name, shortcut = "scale", "R"
    GAP = .25

    def directions(self):
        """Растягивать можно только по осям самого объекта, режим тут не влияет."""
        return SPACES["local"].axes(self.ctx.scene, self.ids()[-1])

    def handles(self):
        result = [*self.axis_handles(self.directions(), self.GAP), *self.squares()]
        if hub := self.ctx.projector().point(self.pivot()):
            result.append(Handle("all", "#e8dcf4", [(hub + QPointF(-26, 26), hub + QPointF(-62, 62))]))
        return result

    def changed(self, item, start, now):
        result = {**item, "components": {**item["components"]}}
        t = result["components"]["Transform"] = {**item["components"]["Transform"]}
        stretch = self._outward(start, now) if self.drag.name in PLANES else self.along(start, now)
        factor = self.ctx.snap.apply(max(.01, 1 + stretch), self.ctx.snap.scale) or self.ctx.snap.scale
        t["Scale"] = [round(v * factor, 5) if self.drag.name == "all" or n in self.drag.name else v
                      for n, v in zip("xyz", t["Scale"])]
        return result

    def _outward(self, start, now):
        """На сколько курсор отодвинулся от середины объекта, в долях исходного расстояния."""
        hub = self.ctx.projector().point(self.center)
        if hub is None:
            return 0.0
        before = math.hypot(start.x() - hub.x(), start.y() - hub.y())
        return math.hypot(now.x() - hub.x(), now.y() - hub.y()) / max(before, 1.0) - 1
