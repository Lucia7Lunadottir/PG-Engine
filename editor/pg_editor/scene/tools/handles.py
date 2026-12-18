"""Инструменты с ручками: двигать, вращать, растягивать."""
from abc import abstractmethod
from dataclasses import dataclass
import itertools
import math

from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QColor, QPen, QQuaternion, QVector3D

from ...core import scene_ops, transforms
from ..drawers import circle
from ..engine_tools import EngineDriven
from .base import Tool
from .plane_handles import plane_handles
from .select import SelectTool

COLORS = {"x": "#f0616d", "y": "#7bd88f", "z": "#5ca8ff"}
_gesture = itertools.count(1)


@dataclass
class Handle:
    """Одна ручка на экране: стрелка оси, квадрат плоскости, круг поворота — набор отрезков одного цвета."""
    name: str
    color: str
    lines: list             # отрезки на экране [(QPointF, QPointF)]
    tip: bool = True

    def distance(self, pos):
        """Сколько точек экрана от мыши до ручки (до ближайшего её отрезка)."""
        return min((_to_segment(pos, start, end) for start, end in self.lines), default=1e9)

    def draw(self, painter, active):
        """Нарисовать ручку; взятая (active) — светлее и толще."""
        color = QColor(self.color)
        painter.setPen(QPen(color.lighter(140) if active else color, 5 if active else 3))
        for start, end in self.lines:
            painter.drawLine(start, end)
        if self.tip and self.lines:
            painter.setBrush(color)
            painter.drawEllipse(self.lines[-1][1], 6, 6)


def _to_segment(point, start, end):
    """Расстояние от точки p до отрезка ab на экране."""
    direction = end - start
    length2 = QPointF.dotProduct(direction, direction)
    fraction = max(0.0, min(1.0, QPointF.dotProduct(point - start, direction) / length2)) if length2 else 0.0
    near = start + direction * fraction
    return math.hypot(near.x() - point.x(), near.y() - point.y())


class HandleTool(Tool):
    """Общее у «Двигать», «Вращать», «Растягивать»: ручки вокруг выделенного; мимо ручек — обычный выбор (SelectTool).
    Наследник говорит, какие ручки (handles) и что значит «потянули» (changed)."""
    GRAB = 10

    def __init__(self, context):
        super().__init__(context)
        self.selector = SelectTool(context)     # мимо ручек — обычный выбор
        self.drag = None

    # --- что рисуют и делают наследники ---
    @abstractmethod
    def handles(self):
        """Ручки инструмента на экране. Пишет наследник."""
        ...

    @abstractmethod
    def changed(self, item, start, now):
        """Новая запись объекта; item — каким он был в начале перетаскивания."""

    def began(self):
        """Перетаскивание началось: запомнить, что нужно."""

    BONE_KIND = None                # что гизмо делает с костью: "Turn" — вращать, "Place" — двигать; None — с костями не работает

    def bone_kind(self):
        """Что делает инструмент с выбранной костью (None — кости не трогает)."""
        return self.BONE_KIND

    def bone_change(self, start, now):
        """Что сделали с костью: {"axis", "angle"} или {"shift"}; None — ничего."""
        return None

    # --- общее ---
    def pivot(self):
        """Где стоят ручки: у выбранной кости, иначе у последнего выделенного объекта."""
        if (bone := self._bone()) is not None:
            return bone.at(bone.bone)
        ids = self.ids()
        return transforms.origin(self.ctx.scene, ids[-1]) if ids else None

    def ids(self):
        """Что двигать: выделенные без детей уже выделенных родителей, а вместо папки — её содержимое (scene_ops.movable)."""
        return scene_ops.movable(self.ctx.doc, [entity_id for entity_id in self.ctx.doc.selection["scene"] if entity_id in self.ctx.scene])

    def directions(self):
        """Куда смотрят оси x, y, z у ручек. У кости — её оси (Local) или оси мира."""
        if (bone := self._bone()) is not None:
            return bone.axes(bone.bone) if self.ctx.space_name == "local" else {"x": QVector3D(1, 0, 0), "y": QVector3D(0, 1, 0), "z": QVector3D(0, 0, 1)}
        return self.ctx.space.axes(self.ctx.scene, self.ids()[-1])

    def _bone(self):
        """Выбранная кость, если инструмент с костями работает."""
        return self.ctx.bone() if self.bone_kind() else None

    def length(self):
        """Длина ручек в мире: тем больше, чем дальше камера, — на экране они одного размера."""
        camera = self.ctx.camera
        if getattr(camera, "orthographic", False):         # вид 2D: размер на экране и так один, как у цели в обычном виде
            return max(.3, camera.distance * .14)
        return max(.3, (self.pivot() - camera.position()).length() * .14)

    def all_handles(self):
        """Спрятанные ручки мышь не ловят."""
        return self.handles() if self.ctx.gizmos.shows("handles") and self.pivot() is not None else []

    def handle_at(self, pos):
        """Ручка под мышью (ближе GRAB точек) или None."""
        best = min(self.all_handles(), key=lambda handle: handle.distance(pos), default=None)
        return best if best and best.distance(pos) < self.GRAB else None

    def press(self, pos, additive):
        """Нажали: на ручку — начать тянуть, запомнив объекты как были; мимо — выбор."""
        handle = self.handle_at(pos)
        if handle is None:
            return self.selector.press(pos, additive)
        self.drag = handle
        self.start = pos
        self.merge = (self.name, next(_gesture))
        if (bone := self._bone()) is not None:          # кость: ключ запишет окно «Анимация», объект стоит
            self.before = {}
            self.center = self.pivot()
            self.reach = self.length()
            self.axes = self.directions()
            return bone.begin(self.bone_kind())
        self.before = {entity_id: self.ctx.scene[entity_id] for entity_id in self.ids()}
        self.center = self.pivot()
        self.reach = self.length()
        self.axes = self.directions()           # запоминаем: при вращении свои оси поедут вместе с объектом
        self.began()

    def move(self, pos):
        """Тянут ручку: каждый объект (или кость) — по changed от начального положения; правка склеивается в одну отмену."""
        if self.drag is None:
            return self.selector.move(pos)
        if (bone := self._bone()) is not None:
            if (change := self.bone_change(self.start, pos)) is not None:
                bone.drag(self.bone_kind(), change)
            return
        changes = {key: self.changed(item, self.start, pos) for key, item in self.before.items() if key in self.ctx.scene}
        self.ctx.doc.edit("edit.move", "scene", {change_key: change for change_key, change in changes.items() if change}, self.merge)

    def release(self, pos):
        """Отпустили — тянуть закончили."""
        if self.drag is None:
            self.selector.release(pos)
        self.drag = None

    def cancel(self):
        """Инструмент сменили посреди перетаскивания — бросить."""
        self.drag = None
        self.selector.cancel()

    def paint(self, painter):
        """Рамка выбора и ручки поверх кадра."""
        self.selector.paint(painter)
        for handle in self.all_handles():
            handle.draw(painter, bool(self.drag) and self.drag.name == handle.name)

    def squares(self):
        """Квадратики между стрелками."""
        return list(plane_handles(self.ctx.projector(), self.pivot(), self.directions(), self.length(), COLORS))

    def along(self, start, now):
        """На сколько длин ручки сдвинули мышь вдоль неё."""
        line_start, end = self.drag.lines[0]
        direction = end - line_start
        length2 = QPointF.dotProduct(direction, direction)
        return QPointF.dotProduct(now - start, direction) / length2 if length2 > 100 else 0.0

    def axis_handles(self, directions, gap=.25):
        """Ручки-отрезки; у самого центра пусто, чтобы щелчок там выбирал объект."""
        projector = self.ctx.projector()
        center = self.pivot()
        length = self.length()
        for name, direction in directions.items():
            ends = projector.point(center + direction * (length * gap)), projector.point(center + direction * length)
            if all(ends) and (ends[1] - ends[0]).manhattanLength() > 8:     # ось не смотрит прямо в камеру
                yield Handle(name, COLORS[name], [ends])


class RotateTool(EngineDriven, HandleTool):
    """«Повернуть». У объектов, пока движок рисует «Сцену», кольца рисует и считает движок (scene/engine_tools.py)."""
    name = "rotate"
    shortcut = "E"
    BONE_KIND = "Turn"

    def from_engine(self, scene, item, change):
        """Движок посчитал ось в мире и угол."""
        return transforms.rotated(scene, item, QQuaternion.fromAxisAndAngle(QVector3D(*change["axis"]), change["angle"]))

    def bone_change(self, start, now):
        """Поворот кости: ось ручки и угол, на который провели мышь вокруг центра."""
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
        if QVector3D.dotProduct(self.axes[self.drag.name], -self.ctx.projector().look_at(self.center)) < 0:
            angle = -angle                      # на ось смотрим сзади
        return self.ctx.space.angle(self.ctx.snap, (angle + 180) % 360 - 180)

    def handles(self):
        """Три круга — повороты вокруг X, Y, Z."""
        x, y, z = self.directions().values()
        projector = self.ctx.projector()
        center = self.pivot()
        return [Handle(axis_name, COLORS[axis_name], projector.polyline(circle(center, self.length(), *plane)), tip=False)
                for axis_name, plane in (("x", (y, z)), ("y", (z, x)), ("z", (x, y)))]

    def changed(self, item, start, now):
        """Объект после поворота вокруг оси взятой ручки (с шагом привязки угла)."""
        if (turn := self._angle(start, now)) is None:
            return None
        return transforms.rotated(self.ctx.scene, item, QQuaternion.fromAxisAndAngle(self.axes[self.drag.name], turn))


def _angle(center, point):
    """Угол точки p вокруг center на экране (в радианах)."""
    return math.atan2(center.y() - point.y(), point.x() - center.x())
