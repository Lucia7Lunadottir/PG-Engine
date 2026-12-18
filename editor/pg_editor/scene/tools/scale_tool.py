"""Растягивать ручками: объект по его осям, а конец клипа Tween — по осям этого конца (scene/tween_end.py)."""
import math

from PyQt6.QtCore import QPointF

from ..engine_tools import EngineDriven
from .handles import HandleTool, Handle
from .plane_handles import PLANES
from .spaces import SPACES


class ScaleTool(EngineDriven, HandleTool):
    """«Растянуть». У объектов, пока движок рисует «Сцену», ручки рисует и считает движок (scene/engine_tools.py)."""
    name = "scale"
    shortcut = "R"
    GAP = .25

    def bone_kind(self):
        """Кости не растягиваются, а конец клипа Tween — да."""
        return "Size" if getattr(self.ctx.bone(), "sizes", False) else None

    def bone_change(self, start, now):
        factor = self._factor(start, now)
        return {"factor": [factor if self.drag.name == "all" or axis_name in self.drag.name else 1.0 for axis_name in "xyz"]}

    def _factor(self, start, now):
        stretch = self._outward(start, now) if self.drag.name in PLANES else self.along(start, now)
        return self.ctx.snap.apply(max(.01, 1 + stretch), self.ctx.snap.scale) or self.ctx.snap.scale

    def directions(self):
        """Растягивать можно только по осям самого объекта, режим тут не влияет."""
        if (bone := self._bone()) is not None:
            return bone.axes(bone.bone)
        return SPACES["local"].axes(self.ctx.scene, self.ids()[-1])

    def handles(self):
        result = [*self.axis_handles(self.directions(), self.GAP), *self.squares()]
        if hub := self.ctx.projector().point(self.pivot()):
            result.append(Handle("all", "#e8dcf4", [(hub + QPointF(-26, 26), hub + QPointF(-62, 62))]))
        return result

    def from_engine(self, scene, item, change):
        """Движок посчитал множители по осям объекта."""
        return self._scaled(item, change["factor"])

    def _scaled(self, item, factors):
        result = {**item, "components": {**item["components"]}}
        transform = result["components"]["Transform"] = {**item["components"]["Transform"]}
        transform["Scale"] = [round(number * factor, 5) for number, factor in zip(transform["Scale"], factors)]
        return result

    def changed(self, item, start, now):
        result = {**item, "components": {**item["components"]}}
        transform = result["components"]["Transform"] = {**item["components"]["Transform"]}
        factor = self._factor(start, now)
        transform["Scale"] = [round(number * factor, 5) if self.drag.name == "all" or axis_name in self.drag.name else number
                      for axis_name, number in zip("xyz", transform["Scale"])]
        return result

    def _outward(self, start, now):
        """На сколько курсор отодвинулся от середины объекта, в долях исходного расстояния."""
        hub = self.ctx.projector().point(self.center)
        if hub is None:
            return 0.0
        before = math.hypot(start.x() - hub.x(), start.y() - hub.y())
        return math.hypot(now.x() - hub.x(), now.y() - hub.y()) / max(before, 1.0) - 1
