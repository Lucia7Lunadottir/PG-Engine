"""Основа инструментов окна сцены: выбор, стрелки, поворот, кисти земли и деревьев…

Инструмент получает ToolContext и больше ничего не знает об окне: камера, документ, привязка — всё в нём.
Окно сцены (scene/viewport.py) передаёт инструменту мышь: press, move, release — и просит нарисовать
своё поверх кадра: paint. Как в Unity EditorTool: OnToolGUI, только событиями.

Новый инструмент: класс от Tool в scene/tools/, имя и клавиша — name, shortcut; список — scene/tools/__init__.py.
"""
from abc import ABC
from dataclasses import dataclass, field
from typing import Callable

from PyQt6.QtGui import QVector3D

from ...core.land import ground
from ...core import picking, shapes, transforms
from ...core.document import Document
from ..camera import OrbitCamera, Projector
from ..gizmo_options import GizmoOptions
from .spaces import SPACES

PICK_RADIUS = 18
RAY_LIMIT = 5000.0
NO_MARK = {"Terrain", "Sky"}       # значка у них нет: землю выделяют щелчком по ней самой (picking.land), небо — в списке объектов


@dataclass
class Snap:
    """Привязка (магнит): шаг сетки, угла и масштаба. Ctrl на время меняет её на обратную."""
    enabled: bool = False       # магнит включён
    held: bool = False          # зажат Ctrl: на это время магнит наоборот
    target: str = "grid"        # к чему липнуть: ключ из placers.PLACERS
    align: bool = False         # поворачивать по наклону поверхности
    step: float = 0.5
    angle: float = 15.0
    scale: float = 0.1

    @property
    def active(self):
        """Действует ли привязка сейчас: включена и Ctrl не зажат — или выключена, но Ctrl зажат."""
        return self.enabled != self.held

    def apply(self, value, step):
        """Округлить значение до шага, если привязка действует."""
        return round(value / step) * step if self.active and step > 0 else value


@dataclass
class ToolContext:
    """Всё, что инструменту можно знать об окне сцены. @dataclass — конструктор по списку полей, как record в C#."""
    doc: Document
    camera: OrbitCamera
    size: Callable                          # () -> (ширина, высота) окна
    gizmos: GizmoOptions                    # что показано поверх сцены
    snap: Snap = field(default_factory=Snap)
    space_name: str = "global"
    skeleton: object = None                 # кости выделенной модели (scene/skeleton.py): их тоже выбирают и крутят
    tween: object = None                    # конец клипа Tween (scene/tween_end.py): ручки правят его, пока включено в Timeline
    engine: object = None                   # связь с движком: ручки «Двигать» у объектов рисует и считает он (scene/engine_tools.py)
    live: Callable = lambda: False          # () -> движок сейчас рисует «Сцену» (картинка есть)

    @property
    def space(self):
        """Оси стрелок: мира (global) или объекта (local) — scene/tools/spaces.py."""
        return SPACES[self.space_name]

    @property
    def scene(self):
        """Объекты сцены: {id: запись}. Только читать — менять через self.doc.edit."""
        return self.doc.data["scene"]

    def bone(self):
        """Выбранная кость выделенной модели — тогда гизмо крутит её, а не объект. None — нет."""
        if self.tween is not None and self.tween.at() is not None:
            return self.tween
        bones = self.skeleton
        if bones is None or not bones.bone:
            return None
        if bones.entity not in self.doc.selection["scene"] or bones.at(bones.bone) is None:
            return None
        return bones

    def projector(self):
        """Переводчик «точка мира ↔ точка экрана» для камеры сейчас (scene/camera.py)."""
        return Projector(self.camera, *self.size())

    def visible_points(self):
        """[(id, точка на экране)] видимых объектов."""
        projector = self.projector()
        for key, entity in self.scene.items():
            if entity["folder"] or not transforms.visible(self.scene, key):
                continue
            at = projector.point(transforms.origin(self.scene, key))
            if at:                                  # None — объект за камерой
                yield key, at

    def pick(self, pos):
        """Объект под курсором: сначала значки, потом тела."""
        projector = self.projector()
        near = [((at - pos).manhattanLength(), entity_id) for entity_id, at in self.visible_points() if self._has_mark(entity_id)]
        distance, mark = min(near, default=(PICK_RADIUS, None))
        if distance < PICK_RADIUS:
            return mark
        hit = picking.nearest(self.scene, projector.origin(pos), projector.direction(pos))       # тело объекта или земля (Terrain)
        return hit.item_id if hit else None

    def _has_mark(self, item_id):
        """У объекта щёлкают по значку (свет, камера, звук), а не по телу: тела нет, это не земля и не небо, значок виден."""
        item = self.scene[item_id]
        if shapes.of(item) is not None or NO_MARK & set(item["components"]):
            return False
        return self.gizmos.clickable(item)

    def ground(self, pos, snap=True):
        """Точка земли под курсором или None."""
        projector = self.projector()
        if projector.half:              # вид 2D: «земля» — плоскость Z = 0, на ней лежит мир 2D-игры
            point = ground.on_plane(projector.origin(pos), projector.direction(pos), QVector3D(0, 0, 1))
        else:
            point = ground.raycast(self.scene, projector.eye, projector.direction(pos), RAY_LIMIT)
        if point is None or not (snap and self.snap.active):
            return point
        x = self.snap.apply(point.x(), self.snap.step)
        z = self.snap.apply(point.z(), self.snap.step)
        return self.on_ground(x, z)

    def on_ground(self, x, z):
        """Точка на земле над (x, z): высоту берём у земли под ней."""
        return QVector3D(x, ground.height_at(self.scene, x, z), z)

    def draped(self, points):
        """Линия, лежащая на земле."""
        found = ground.terrains(self.scene)
        ys = ground.heights(found, [point.x() for point in points], [point.z() for point in points])
        return [QVector3D(point.x(), float(y), point.z()) for point, y in zip(points, ys)]


class Tool(ABC):
    """
    Инструмент сцены. Наследник переопределяет то, что ему нужно, остальное ничего не делает.
    Правки сцены — только через self.ctx.doc.edit (с меткой merge, чтобы перетаскивание было одной отменой).
    """
    name = ""               # ключ перевода tool.<name>
    shortcut = ""
    options = ()            # Field — появятся полями над сценой

    def __init__(self, context):
        self.ctx = context
        self.values = {option.name: option.default for option in self.options}

    def press(self, pos, additive):
        """Нажали левую кнопку мыши. pos — точка в окне, additive — зажат Shift или Ctrl (добавить к выделению)."""

    def move(self, pos):
        """Мышь двигается (с нажатой кнопкой или без)."""

    def release(self, pos):
        """Отпустили кнопку."""

    def cancel(self):
        """Инструмент сменили посреди действия."""

    def shapes(self, out):
        """Описать свои фигуры в мире (круг кисти, линейку, зону): out — scene/shapes.py. Нарисует их движок, а без движка —
        редактор (paint ниже). Так рисуют инструменты, чей счёт пока в редакторе."""

    def paint(self, painter):
        """Нарисовать своё поверх кадра, когда движка нет. По умолчанию — свои фигуры (shapes). painter — QPainter окна сцены."""
        from ..shapes import Shapes
        out = Shapes()
        self.shapes(out)
        out.paint(painter, self.ctx.projector())
