"""Конец клипа Tween — ручками в «Сцене» (её 12.12: «у Tween нет гизмо для позиции, поворота и размера, а для конечной
точки требуется объект»). Ручки перемещения, поворота и размера встают в конечную точку клипа и правят его to: position,
rotation, scale — с учётом Relative и родителя объекта. Объект-цель (toObject) не нужен; если он задан — ручки двигают
сдвиг от него. Для ручек это та же цель, что кость (scene/skeleton.py): at, axes, begin, drag."""
from PyQt6.QtGui import QMatrix4x4, QQuaternion, QVector3D

from ..core import transforms as tf
from ..core.anim.timeline_model import put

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
        return (tf.world_matrix(self._scene(), parent), tf.world_rotation(self._scene(), parent)) if parent in self._scene() else (QMatrix4x4(), QQuaternion())

    def _now(self):
        """Transform объекта в сцене (откуда клип начинается в редакторе)."""
        t = self._scene()[self.entity]["components"]["Transform"]
        return tf.vector(t["Position"]), QQuaternion.fromEulerAngles(tf.vector(t["Rotation"])), tf.vector(t["Scale"])

    def _base(self):
        """От чего считается position клипа: объект-цель (её место в мире родителя), начало (Relative) или ноль."""
        clip, (place, _turn, _size) = self._clip(), self._now()
        aim = clip.get("toObject", "")
        if aim in self._scene():
            inverse, _ok = self._parent()[0].inverted()
            return inverse.map(tf.origin(self._scene(), aim))
        return place if clip.get("relative") else QVector3D()

    def end(self):
        """Куда приходит объект: место, поворот, размер — в мире родителя."""
        clip, (place, turn, size) = self._clip(), self._now()
        to = clip.get("to", {})
        if "position" in to:
            place = self._base() + tf.vector(to["position"])
        if "rotation" in to:
            q = QQuaternion.fromEulerAngles(tf.vector(to["rotation"]))
            turn = turn * q if clip.get("relative") else q
        if "scale" in to:
            s = tf.vector(to["scale"])
            size = size * s if clip.get("relative") else s
        return place, turn, size

    # --- для ручек ---
    def at(self, _name=None):
        if self.entity not in self._scene():
            return None
        return self._parent()[0].map(self.end()[0])

    def axes(self, _name=None):
        world = self._parent()[1] * self.end()[1]
        return {k: world.rotatedVector(v) for k, v in AXES.items()}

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
            moved = place + inverse.mapVector(tf.vector(change["shift"]))
            put(clip, "move", True)
            put(clip, "position", tf.numbers(moved - self._base()))
        elif kind == "Turn":
            spin = QQuaternion.fromAxisAndAngle(tf.vector(change["axis"]), change["angle"])
            parent = self._parent()[1]
            local = parent.inverted() * spin * parent * turn
            put(clip, "turn", True)
            put(clip, "rotation", tf.euler(self._now()[1].inverted() * local if clip.get("relative") else local))
        elif kind == "Size":
            grown = QVector3D(*(s * f for s, f in zip((size.x(), size.y(), size.z()), change["factor"])))
            base = self._now()[2] if clip.get("relative") else QVector3D(1, 1, 1)
            put(clip, "resize", True)
            put(clip, "scale", [round(g / max(b, 1e-6), 5) for g, b in zip((grown.x(), grown.y(), grown.z()), (base.x(), base.y(), base.z()))])
        self.changed()
