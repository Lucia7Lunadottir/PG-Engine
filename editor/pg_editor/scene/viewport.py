"""Окно сцены: рисует мир и передаёт мышь инструменту. Камера — правая, средняя кнопка и колесо."""
import math

from PyQt6.QtCore import QEvent, QPointF, Qt, pyqtSignal, QTimer
from PyQt6.QtGui import QPainter, QVector3D
from PyQt6.QtWidgets import QWidget

from ..core import transforms
from .viewport_source import ViewportSource
from ..kit import qt, tr
from . import rails
from .camera import OrbitCamera
from .frame_timing import FrameTiming
from .drawers import OVERLAY, SKETCH
from .engine_tools import engine_paints, forget_told, tell_marks, tell_shapes, tell_tool
from .gizmo_options import GizmoOptions
from .gizmos import CameraDrawer, LightDrawer
from .terrain_drawer import TerrainDrawer
from .tools import TOOLS
from .fly import FlyMode
from .tools.base import ToolContext
from .view_cube import ViewCube
from ..widgets.keys import key_name

GRID_LINES = 20
GIZMOS = {"Light": LightDrawer(), "Camera": CameraDrawer(), "VirtualCamera": CameraDrawer("#8bd5ca")}
OVERLAY = {**OVERLAY, **GIZMOS}
FULL_SKETCH = {"Terrain": TerrainDrawer(), **SKETCH, **GIZMOS}


class Viewport(QWidget):
    """Окно «Сцена»: картинку рисует движок (присылает кадрами), поверх — значки, стрелки и подсказки (QPainter).
    Мышь и клавиши уходят камере (правая и средняя кнопки, колесо, полёт WASD) или текущему инструменту (левая)."""
    file_dropped = pyqtSignal(str, object, object)      # путь, точка земли или None, место на экране

    def __init__(self, doc, engine=None):
        """doc — документ, engine — связь с движком (None — без движка: рисуется только набросок)."""
        super().__init__()
        self.doc = doc
        self.camera = OrbitCamera()
        self.engine = engine
        self.image = None
        self.timing = FrameTiming()         # сколько движок рисует кадр «Сцены»: pgctl scene_frames
        self.version = 0
        self.requested = None
        self.draw = "Shaded"                          # как рисовать: DRAW_MODES
        self.gizmos = GizmoOptions(self)
        self.gizmos.changed.connect(self.update)
        self.context = ToolContext(doc, self.camera, lambda: (self.width(), self.height()), self.gizmos,
                                   engine=engine, live=lambda: bool(self.engine and self.engine.alive and self.image is not None))
        self.told_tool = None                   # что последним сказали движку об инструменте (scene_tool)
        self.told_marks = None                  # и о пометках поверх «Сцены» (scene_marks)
        self.told_shapes = None                 # и о фигурах инструмента в мире (scene_shapes)
        self.tools = {tool_class.name: tool_class(self.context) for tool_class in TOOLS}
        self.cube, self.fly = ViewCube(self.camera), FlyMode(self.camera, self)
        self.fly.moved.connect(self.update)
        self.owns_keys = lambda: self.fly.active     # LayoutKeys: пока летим, клавиши — полёту
        self.tool = self.tools["move"]
        self.button = None
        self.last = None
        self.setMinimumSize(320, 240)
        self.setMouseTracking(True)
        self.setAcceptDrops(True)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        doc.changed.connect(lambda section, _ids: section == "scene" and self._scene_changed())
        doc.selected.connect(lambda _section: self._scene_changed())
        doc.loaded.connect(self._reset)
        self.source = ViewportSource(self, engine)      # свой движок или, пока идёт игра, мир игры

    def _reset(self):
        """Открыли другую сцену: бросить начатое действие инструмента, перерисовать."""
        self.tool.cancel()
        self._scene_changed()

    # --- картинка движка --------------------------------------------------------
    def _scene_changed(self):
        """Сцена поменялась: version растёт — при следующей перерисовке попросим у движка новый кадр."""
        self.version += 1
        self.update()

    def refresh(self):
        """Движок покажет что-то новое, хотя сцена та же."""
        self._scene_changed()

    def _show_frame(self, image):
        """Движок прислал кадр (QImage) или потерялся (None — тогда рисуется набросок)."""
        self.timing.arrived(image is not None)
        self.image = image
        if self.source.playing and image is not None and self.isVisible():
            self.version += 1                   # мир игры движется сам: следующий кадр нужен всегда
        self.update()

    def _request_frame(self):
        """Попросить новый кадр, если с прошлого раза что-то изменилось."""
        if not self.engine:
            return
        eye = self.camera.position()
        target = self.camera.target
        scale = self.devicePixelRatioF()
        view = {"eye": [eye.x(), eye.y(), eye.z()], "target": [target.x(), target.y(), target.z()], "fov": 60,
                "orthographic": self.camera.half_height() if self.camera.orthographic else 0,
                "width": round(self.width() * scale), "height": round(self.height() * scale),
                "draw": self.draw, **{name: self.gizmos.shows(name) for name in ("grid", "outline", "colliders", "navigation")}}
        tell_tool(self)
        tell_marks(self)
        tell_shapes(self)
        if (self.version, view) != self.requested:
            self.requested = (self.version, view)
            self.timing.asked()
            self.engine.request(**view)

    def use(self, name):
        """Взять инструмент по имени (move, rotate, scale, terrain…)."""
        self.tool.cancel()
        self.tool = self.tools[name]
        self.update()

    def look_from(self, name):
        """Встать камерой с готовой стороны (щелчок по кубику видов): top, front, left…"""
        self.camera.look_from(name)
        self.update()

    def focus_selection(self):
        """F или двойной щелчок в «Иерархии»: камера смотрит на выделенный объект."""
        chosen = self.doc.selection["scene"]
        if chosen and not self.doc.data["scene"][chosen[-1]]["folder"]:
            self.camera.target = transforms.origin(self.doc.data["scene"], chosen[-1])
            self.camera.distance = 6.0
            self.update()

    # --- мышь ---------------------------------------------------------------
    def mousePressEvent(self, event):
        """Нажата кнопка: левая — инструменту (или кубику видов), правая — полёт, средняя — сдвиг камеры."""
        if self.button is not None:             # вторая кнопка посреди действия не мешает первой
            return
        if event.button() == Qt.MouseButton.LeftButton and self.gizmos.shows("axes") and self.cube.press(event.position(), self.width()):
            return self.update()
        self.button = event.button()
        self.last = event.position()
        self._watch_ctrl(event)
        if event.button() == Qt.MouseButton.RightButton:
            self.fly.start()
        if event.button() == Qt.MouseButton.LeftButton:
            self.tool.press(event.position(), bool(event.modifiers() & (
                Qt.KeyboardModifier.ControlModifier | Qt.KeyboardModifier.ShiftModifier)))
        self.update()

    def _watch_ctrl(self, event):
        """Зажат Ctrl — привязка на это время наоборот."""
        self.context.snap.held = bool(event.modifiers() & Qt.KeyboardModifier.ControlModifier)

    def mouseMoveEvent(self, event):
        """Мышь двигается: с правой кнопкой — смотреть (Alt — вращать вокруг цели), со средней — сдвиг, без — инструменту."""
        self._watch_ctrl(event)
        if self.button in (Qt.MouseButton.RightButton, Qt.MouseButton.MiddleButton):
            point, self.last = event.position() - self.last, event.position()
            if self.button == Qt.MouseButton.RightButton and self.camera.orthographic:
                self.camera.pan(point.x(), point.y(), self.height())         # вид 2D не крутится: правая кнопка двигает
            elif self.button == Qt.MouseButton.RightButton:
                (self.camera.orbit if event.modifiers() & Qt.KeyboardModifier.AltModifier else self.fly.look)(point.x(), point.y())
            else:
                self.camera.pan(point.x(), point.y(), self.height())
        else:
            self.tool.move(event.position())
        self.update()

    def mouseReleaseEvent(self, event):
        """Отпустили ту же кнопку, что нажали: закончить действие инструмента или полёт."""
        if event.button() != self.button:
            return
        if event.button() == Qt.MouseButton.LeftButton:
            self.tool.release(event.position())
        self.button = None
        self.fly.stop()
        self.update()

    def event(self, qt_event):
        """Пока летим, W, E и другие буквы — полёт, а не смена инструмента: забираем их до меню."""
        # пока летим, W и E — это полёт, а не смена инструмента
        if qt_event.type() == QEvent.Type.ShortcutOverride and self.fly.active and key_name(qt_event):
            qt_event.accept()
            return True
        return super().event(qt_event)

    def keyPressEvent(self, event):
        """Клавиша нажата: сначала полёту (WASD), остальное — как обычно."""
        if not self.fly.key(key_name(event), True, event.modifiers()):
            super().keyPressEvent(event)

    def keyReleaseEvent(self, event):
        """Клавиша отпущена (повторы при зажатой клавише не считаются)."""
        if not event.isAutoRepeat() and not self.fly.key(key_name(event), False, event.modifiers()):
            super().keyReleaseEvent(event)

    def focusOutEvent(self, event):
        """Ушли из окна — полёт останавливается, иначе камера улетела бы сама."""
        self.fly.stop()
        super().focusOutEvent(event)

    def wheelEvent(self, event):
        """Колесо — приблизить или отдалить камеру."""
        self.camera.zoom(event.angleDelta().y() / 120)
        self.update()

    # --- файлы, брошенные из панели проекта ---
    def dragEnterEvent(self, event):
        """Над окном тащат файлы — принять."""
        if event.mimeData().hasUrls():
            event.acceptProposedAction()

    def dropEvent(self, event):
        """Бросили файлы: каждый — сигналом file_dropped с точкой земли под курсором (app/assets.py решит, что делать)."""
        for url in event.mimeData().urls():
            if url.isLocalFile():
                self.file_dropped.emit(url.toLocalFile(), self.context.ground(event.position()), event.position())
        event.setDropAction(Qt.DropAction.CopyAction)       # файл остаётся на месте
        event.accept()

    # --- рисование --------------------------------------------------------------
    def paintEvent(self, _event):
        """Перерисовка (Qt зовёт сам после update()): попросить кадр, нарисовать кадр или набросок, потом значки,
        имена, кости, инструмент, кубик видов и подсказку."""
        painter = QPainter(self)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        self._request_frame()
        projector = self.context.projector()
        if self.image:
            painter.drawImage(self.rect(), self.image)
        else:
            painter.fillRect(self.rect(), qt.theme_color("crust"))
            if self.gizmos.shows("grid"):
                self._grid(painter, projector)
        # ландшафт первым: остальное стоит на нём
        hidden = self.gizmos.hidden()
        live = self.context.live()                  # движок рисует «Сцену»: значки света и камер, имя, кубик, подсказку — тоже он
        drawers = {name: value for name, value in (OVERLAY if self.image else FULL_SKETCH).items() if name not in hidden}
        if live:
            drawers = {}                            # значки, зоны, звук, толпу — тоже он
        for item_id, entity in sorted(self.doc.data["scene"].items(), key=lambda pair: "Terrain" not in pair[1]["components"]):
            if drawers.keys() & entity["components"].keys() and transforms.visible(self.doc.data["scene"], item_id):
                self._entity(painter, projector, item_id, entity, drawers)
        if not live:
            rails.paint(painter, projector, self.doc, hidden)        # с движком рельсы и сплайны рисует он
        if self.gizmos.shows("names") and not live:
            self._name(painter, projector)
        if (skeleton := self.context.skeleton) is not None and skeleton.shown_for(self.doc.selection["scene"]):
            if not live:
                skeleton.paint(painter, projector)        # кости выделенной модели: щелчок выбирает, гизмо крутит (с движком рисует он)
        if not engine_paints(self):
            self.tool.paint(painter)
        if self.gizmos.shows("axes") and not live:
            self.cube.paint(painter, self.width())
        if self.gizmos.shows("hints") and not live:
            self._hint(painter)

    def _hint(self, painter):
        """Подсказка внизу слева: что делает инструмент и как двигать камеру."""
        text = f"{tr(f'tool.{self.tool.name}.hint')}\n{tr('viewport.hint')}"
        flags = Qt.AlignmentFlag.AlignBottom | Qt.AlignmentFlag.AlignLeft | Qt.TextFlag.TextWordWrap
        area = self.rect().adjusted(24, 10, -24, -22)
        painter.setPen(qt.theme_color("text"))        # без пера Qt считает, что текста нет
        plate = painter.boundingRect(area, flags, text)
        painter.setPen(Qt.PenStyle.NoPen)
        painter.setBrush(qt.theme_color("crust", 190))
        painter.drawRoundedRect(plate.adjusted(-12, -8, 12, 8), 10, 10)
        painter.setPen(qt.theme_color("text"))
        painter.drawText(area, flags, text)

    def _entity(self, painter, projector, item_id, entity, drawers):
        """Значки одного объекта (свет, камера…) — каждый своим рисовальщиком; выделенный — цветом акцента."""
        matrix = transforms.world_matrix(self.doc.data["scene"], item_id)
        highlight = qt.theme_color("accent") if item_id in self.doc.selection["scene"] else None
        for name, drawer in drawers.items():
            if name in entity["components"]:
                drawer.draw(painter, projector, matrix, entity["components"][name], highlight)

    def _name(self, painter, projector):
        """Подпись у последнего выделенного и сколько их всего."""
        chosen = [entity_id for entity_id in self.doc.selection["scene"] if entity_id in self.doc.data["scene"]]
        if not chosen or self.doc.data["scene"][chosen[-1]]["folder"]:
            return
        if at := projector.point(transforms.origin(self.doc.data["scene"], chosen[-1])):
            painter.setPen(qt.theme_color("accent"))
            more = f"  (+{len(chosen) - 1})" if len(chosen) > 1 else ""
            painter.drawText(at + QPointF(14, -14), self.doc.data["scene"][chosen[-1]]["name"] + more)

    def _grid(self, painter, projector):
        """Сетка на земле для наброска без движка: шаг растёт с расстоянием камеры (1, 10, 100 м)."""
        step = 10 ** max(0, math.floor(math.log10(max(1, self.camera.distance / 8))))
        cx, cz = (round(coordinate / step) * step for coordinate in (self.camera.target.x(), self.camera.target.z()))
        reach = GRID_LINES * step
        for index in range(-GRID_LINES, GRID_LINES + 1):
            x = cx + index * step
            z = cz + index * step
            for value, start, end in ((x, (x, cz - reach), (x, cz + reach)), (z, (cx - reach, z), (cx + reach, z))):
                if line := projector.segment(QVector3D(start[0], 0, start[1]), QVector3D(end[0], 0, end[1])):
                    painter.setPen(qt.theme_color("surface2" if value == 0 else "surface0"))
                    painter.drawLine(*line)
