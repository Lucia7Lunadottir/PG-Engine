"""Кости выделенной модели в «Сцене», как в Unity (её 10.12: «как в Unity: кость в сцене»).

Где каждая кость и куда смотрят её оси — от движка (сообщение skeleton), в позе клипа окна «Анимация». Здесь только то, что
видно и что выбрано: рисует кости точками и линиями, находит кость под мышью, помнит выбранную. Гизмо (tools/handles.py)
крутит и двигает выбранную кость через began и dragged; ключи из этого делает app/bone_actions.py."""
import itertools

from PyQt6.QtCore import QObject, pyqtSignal
from PyQt6.QtGui import QVector3D

from ..kit import qt

PICK = 14                               # пикселей до кости, чтобы щелчок её выбрал (её 10.12: «выделять не очень удобно»)
_gesture = itertools.count(1)


class Skeleton(QObject):
    changed = pyqtSignal()              # пришли кости или выбрали другую
    began = pyqtSignal(str)             # гизмо начали тянуть: "Turn" или "Place"
    dragged = pyqtSignal(str, dict, str)    # вид, что сделали (axis и angle или shift), номер жеста

    def __init__(self):
        super().__init__()
        self.entity = None
        self.bones = []
        self.bone = None
        self.gesture = ""
        self.wanted = lambda: True          # показывать ли сейчас (app/bone_actions.py: пока открыто окно «Анимация»)

    def shown_for(self, selection):
        """Рисовать и ловить щелчки: кости выделенной модели, когда они нужны."""
        return self.entity in selection and bool(self.bones) and self.wanted()

    # --- данные -------------------------------------------------------------------------
    def show(self, message):
        """Ответ движка. Кости другой модели (выделение уже сменилось) — мимо."""
        if message.get("id") != self.entity:
            return
        self.bones = [bone for bone in message.get("bones", []) if isinstance(bone, dict) and "name" in bone]
        if self.bone not in self.names():
            self.bone = None
        self.changed.emit()

    def follow(self, entity):
        """Выделили другой объект: его кости придут от движка, выбранной кости пока нет."""
        if entity != self.entity:
            self.entity = entity
            self.bones = []
            self.bone = None
            self.changed.emit()

    def choose(self, name):
        if name != self.bone:
            self.bone = name if name in self.names() else None
            self.changed.emit()

    def names(self):
        return [bone["name"] for bone in self.bones]

    def joints(self):
        return [bone for bone in self.bones if bone.get("joint")]

    def find(self, name):
        return next((bone for bone in self.bones if bone["name"] == name), None)

    def at(self, name):
        bone = self.find(name)
        return QVector3D(*bone["at"]) if bone else None

    def axes(self, name):
        """Оси кости в мире сцены: x, y, z."""
        bone = self.find(name)
        return {key: QVector3D(*axis) for key, axis in zip("xyz", bone["axes"])} if bone else {}

    # --- гизмо -------------------------------------------------------------------------------
    def begin(self, kind):
        self.gesture = f"{kind}{next(_gesture)}"
        self.began.emit(kind)

    def drag(self, kind, change):
        if self.bone:
            self.dragged.emit(kind, change, self.gesture)

    # --- экран ---------------------------------------------------------------------------------
    def _parent_joint(self, bone):
        """Ближайший родитель-кость: «папки» вроде Armature не рисуются."""
        seen = 0
        while 0 <= bone.get("parent", -1) < len(self.bones) and seen < len(self.bones):
            bone, seen = self.bones[bone["parent"]], seen + 1
            if bone.get("joint"):
                return bone
        return None

    def pick(self, projector, pos):
        """Кость под мышью или None."""
        best = None
        distance = PICK
        for bone in self.joints():
            at = projector.point(QVector3D(*bone["at"]))
            if at is not None and (bone_distance := (at - pos).manhattanLength()) < distance:
                best = bone["name"]
                distance = bone_distance
        return best

    def paint(self, painter, projector):
        """Без движка кости рисует редактор."""
        from .shapes import Shapes
        out = Shapes()
        self.shapes(out)
        out.paint(painter, projector)

    def shapes(self, out):
        """Кости выделенной модели: линии к родителям и точки суставов; выбранная — крупнее и цветом акцента."""
        joints = self.joints()
        for bone in joints:
            if parent := self._parent_joint(bone):
                out.line([QVector3D(*parent["at"]), QVector3D(*bone["at"])], qt.theme_color("subtext", 170), 2)
        for bone in joints:
            chosen = bone["name"] == self.bone
            radius = 7.5 if chosen else 4.5             # полупрозрачные: модель под ними видна; крупнее — её 10.12
            out.dot(QVector3D(*bone["at"]), radius, qt.theme_color("accent" if chosen else "text", 255 if chosen else 130),
                    qt.theme_color("crust", 255 if chosen else 120))
