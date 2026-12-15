"""Инструмент «Двигать»: стрелки осей, квадраты плоскостей и крестик в середине.

У объектов, пока движок рисует «Сцену», ручки рисует и считает движок (scene/engine_tools.py); у костей, конца Tween
и без движка — здесь, как прежде."""
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QVector3D

from ...core import picking, shapes, transforms as tf
from ...core.schema import Field
from ..engine_tools import EngineMove
from .handles import Handle, HandleTool, _gesture
from .placers import PLACERS, UP
from .plane_handles import PLANES, slide


class MoveTool(HandleTool):
    """«Двигать». У объектов, пока движок рисует «Сцену», ручки рисует и считает движок (scene/engine_tools.py);
    у костей, конца Tween и без движка — по-старому, здесь."""
    name = "move"
    shortcut = "W"
    GAP = .25
    BONE_KIND = "Place"
    # Auto IK, как в Blender (её 10.12): тянешь кость — поворачиваются Chain её родителей, а не сдвигается она сама
    # Hint — объект, в сторону которого сгибается колено или локоть, как pole target в Blender и Hint в Unity
    options = (Field("AutoIK", "bool", False), Field("Chain", "int", 2, min=1, max=12), Field("Hint", "entity", ""))

    def __init__(self, context):
        super().__init__(context)
        self.engine = EngineMove(self)

    def press(self, pos, additive):
        if self.engine.active():
            return self.engine.press(pos, additive)
        super().press(pos, additive)

    def move(self, pos):
        if self.engine.active():
            return self.engine.move(pos)
        super().move(pos)

    def release(self, pos):
        if self.engine.active():
            return self.engine.release(pos)
        super().release(pos)

    def cancel(self):
        self.engine.cancel()
        super().cancel()

    def paint(self, p):
        """Ручки у объектов рисует движок; здесь — только рамка выбора."""
        if self.engine.active():
            return self.selector.paint(p)
        super().paint(p)

    def grab_free(self, start, held):
        """Движок сказал: взяли крестик в середине. Тянет редактор — по привязке к сетке или поверхностям (PLACERS)."""
        self.drag = Handle("free", "#e8dcf4", [(QPointF(start), QPointF(start))], tip=False)
        self.start = start
        self.merge = (self.name, next(_gesture))
        self.before = {i: self.ctx.scene[i] for i in self.ids()}
        self.center = self.pivot()
        self.reach = self.length()
        self.axes = self.directions()
        self.began()
        if held is not None:
            self.drag_free(held)

    def drag_free(self, pos):
        changes = {i: self.changed(item, self.start, pos) for i, item in self.before.items() if i in self.ctx.scene}
        self.ctx.doc.edit("edit.move", "scene", {i: v for i, v in changes.items() if v}, self.merge)

    def bone_kind(self):
        """Кость двигают: с AutoIK — тянут конец цепочки (Reach), без — саму кость (Place)."""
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
        """Стрелки осей, квадраты плоскостей и кружок в середине (свободно, по привязке)."""
        result = [*self.axis_handles(self.directions(), self.GAP), *self.squares()]
        if hub := self.ctx.projector().point(self.pivot()):
            result.append(Handle("free", "#e8dcf4", [(hub - QPointF(7, 0), hub + QPointF(7, 0)),
                                                     (hub - QPointF(0, 7), hub + QPointF(0, 7))], tip=False))
        return result

    def began(self):
        """Начали тянуть: запомнить, где «верх» объекта и его углы (для привязки к поверхностям)."""
        anchor = list(self.before)[-1]
        self.up = tf.world_rotation(self.ctx.scene, anchor).rotatedVector(UP)
        self.corners = picking.corners(self.ctx.scene, anchor) if shapes.of(self.ctx.scene[anchor]) else [self.center]

    def changed(self, item, start, now):
        """Объект после сдвига: по оси, по плоскости или свободно — тогда по выбранной привязке (PLACERS)."""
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
