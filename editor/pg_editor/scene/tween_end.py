"""Конец клипа Tween — ручками в «Сцене» (её 12.12: «у Tween нет гизмо для позиции, поворота и размера, а для конечной
точки требуется объект»). Ручки перемещения, поворота и размера встают в конечную точку клипа и правят его to: position,
rotation, scale — с учётом Relative и родителя объекта. Объект-цель (toObject) не нужен; если он задан — ручки двигают
сдвиг от него. Для ручек это та же цель, что кость (scene/skeleton.py): at, axes, begin, drag."""
from PyQt6.QtGui import QMatrix4x4, QQuaternion, QVector3D

from ..core import transforms
from ..core.anim.tween_clip import put

AXES = {"x": QVector3D(1, 0, 0), "y": QVector3D(0, 1, 0), "z": QVector3D(0, 0, 1)}


class TweenEnd:
    bone = "tween"              # для ручек: «выбрано то, чем двигаем», как имя кости
    sizes = True                # ещё и растягивается (у костей — нет)

    def __init__(self, doc, model, track, item, changed):
        """model() — открытый Timeline (TimelineModel), track и item — номер дорожки и клипа, changed() — сохранить и показать."""
        self.doc = doc
        self.model = model
        self.track = track
        self.item = item
        self.changed = changed
        self.start = None

    # --- что это за клип ---
    def _clip(self):
        data = self.model().tracks[self.track]
        return self.model().spots(data)[self.item]

    @property
    def entity(self):
        return self.model().tracks[self.track].get("target", "")

    def _scene(self):
        return self.doc.data["scene"]

    def _parent(self):
        """Мир родителя объекта: в нём живут числа клипа."""
        item = self._scene().get(self.entity)
        parent = item and item.get("parent")
        return (transforms.world_matrix(self._scene(), parent), transforms.world_rotation(self._scene(), parent)) if parent in self._scene() else (QMatrix4x4(), QQuaternion())

    def _now(self):
        """Transform объекта в сцене (откуда клип начинается в редакторе)."""
        transform = self._scene()[self.entity]["components"]["Transform"]
        return transforms.vector(transform["Position"]), QQuaternion.fromEulerAngles(transforms.vector(transform["Rotation"])), transforms.vector(transform["Scale"])

    def _base(self):
        """От чего считается position клипа: объект-цель (её место в мире родителя), начало (Relative) или ноль."""
        clip, (place, _turn, _size) = self._clip(), self._now()
        aim = clip.get("toObject", "")
        if aim in self._scene():
            inverse, _ok = self._parent()[0].inverted()
            return inverse.map(transforms.origin(self._scene(), aim))
        return place if clip.get("relative") else QVector3D()

    def end(self):
        """Куда приходит объект: место, поворот, размер — в мире родителя."""
        clip, (place, turn, size) = self._clip(), self._now()
        to = clip.get("to", {})
        if "position" in to:
            place = self._base() + transforms.vector(to["position"])
        if "rotation" in to:
            rotation = QQuaternion.fromEulerAngles(transforms.vector(to["rotation"]))
            turn = turn * rotation if clip.get("relative") else rotation
        if "scale" in to:
            scale = transforms.vector(to["scale"])
            size = size * scale if clip.get("relative") else scale
        return place, turn, size

    # --- для ручек ---
    def at(self, _name=None):
        if self.entity not in self._scene():
            return None
        return self._parent()[0].map(self.end()[0])

    def axes(self, _name=None):
        world = self._parent()[1] * self.end()[1]
        return {key: world.rotatedVector(value) for key, value in AXES.items()}

    def begin(self, _kind):
        self.model().remember()                         # одна отмена на всё перетаскивание
        self.start = self.end()

    def drag(self, kind, change):
        if self.start is None:
            return
        place, turn, size = self.start
        clip = self._clip()
        if kind in ("Place", "Reach") and "shift" in change:
            inverse, _ok = self._parent()[0].inverted()
            moved = place + inverse.mapVector(transforms.vector(change["shift"]))
            put(clip, "move", True)
            put(clip, "position", transforms.numbers(moved - self._base()))
        elif kind == "Turn":
            spin = QQuaternion.fromAxisAndAngle(transforms.vector(change["axis"]), change["angle"])
            parent = self._parent()[1]
            local = parent.inverted() * spin * parent * turn
            put(clip, "turn", True)
            put(clip, "rotation", transforms.euler(self._now()[1].inverted() * local if clip.get("relative") else local))
        elif kind == "Size":
            grown = QVector3D(*(size_value * factor for size_value, factor in zip((size.x(), size.y(), size.z()), change["factor"])))
            base = self._now()[2] if clip.get("relative") else QVector3D(1, 1, 1)
            put(clip, "resize", True)
            put(clip, "scale", [round(grown_value / max(base_value, 1e-6), 5) for grown_value, base_value in zip((grown.x(), grown.y(), grown.z()), (base.x(), base.y(), base.z()))])
        self.changed()
