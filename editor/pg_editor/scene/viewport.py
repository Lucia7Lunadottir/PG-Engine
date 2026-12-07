"""Окно сцены: рисует мир и передаёт мышь инструменту. Камера — правая, средняя кнопка и колесо."""
import math

from PyQt6.QtCore import QPointF, Qt, pyqtSignal
from PyQt6.QtGui import QPainter, QVector3D
from PyQt6.QtWidgets import QWidget

from ..core import transforms as tf
from ..kit import qt, tr
from .camera import OrbitCamera
from .drawers import DRAWERS as SIMPLE_DRAWERS
from .terrain_drawer import TerrainDrawer
from .tools import TOOLS
from .tools.base import ToolContext

GRID_LINES = 20
DRAWERS = {"Terrain": TerrainDrawer(), **SIMPLE_DRAWERS}


class Viewport(QWidget):
    file_dropped = pyqtSignal(str, object)      # путь, точка земли или None

    def __init__(self, doc):
        super().__init__()
        self.doc, self.camera = doc, OrbitCamera()
        self.context = ToolContext(doc, self.camera, lambda: (self.width(), self.height()))
        self.tools = {t.name: t(self.context) for t in TOOLS}
        self.tool, self.button, self.last = self.tools["move"], None, None
        self.setMinimumSize(320, 240)
        self.setMouseTracking(True)
        self.setAcceptDrops(True)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        doc.changed.connect(lambda section, _ids: section == "scene" and self.update())
        doc.selected.connect(lambda _section: self.update())
        doc.loaded.connect(self._reset)

    def _reset(self):
        self.tool.cancel()
        self.update()

    def use(self, name):
        self.tool.cancel()
        self.tool = self.tools[name]
        self.update()

    def look_from(self, name):
        self.camera.look_from(name)
        self.update()

    def focus_selection(self):
        chosen = self.doc.selection["scene"]
        if chosen and not self.doc.data["scene"][chosen[-1]]["folder"]:
            self.camera.target, self.camera.distance = tf.origin(self.doc.data["scene"], chosen[-1]), 6.0
            self.update()

    # --- мышь ---------------------------------------------------------------
    def mousePressEvent(self, e):
        if self.button is not None:             # вторая кнопка посреди действия не мешает первой
            return
        self.button, self.last = e.button(), e.position()
        if e.button() == Qt.MouseButton.LeftButton:
            self.tool.press(e.position(), bool(e.modifiers() & Qt.KeyboardModifier.ControlModifier))
        self.update()

    def mouseMoveEvent(self, e):
        if self.button in (Qt.MouseButton.RightButton, Qt.MouseButton.MiddleButton):
            d, self.last = e.position() - self.last, e.position()
            if self.button == Qt.MouseButton.RightButton:
                self.camera.orbit(d.x(), d.y())
            else:
                self.camera.pan(d.x(), d.y(), self.height())
        else:
            self.tool.move(e.position())
        self.update()

    def mouseReleaseEvent(self, e):
        if e.button() != self.button:
            return
        if e.button() == Qt.MouseButton.LeftButton:
            self.tool.release(e.position())
        self.button = None
        self.update()

    def wheelEvent(self, e):
        self.camera.zoom(e.angleDelta().y() / 120)
        self.update()

    # --- файлы, брошенные из панели проекта ---
    def dragEnterEvent(self, e):
        if e.mimeData().hasUrls():
            e.acceptProposedAction()

    def dropEvent(self, e):
        for url in e.mimeData().urls():
            if url.isLocalFile():
                self.file_dropped.emit(url.toLocalFile(), self.context.ground(e.position()))
        e.setDropAction(Qt.DropAction.CopyAction)       # файл остаётся на месте
        e.accept()

    # --- рисование --------------------------------------------------------------
    def paintEvent(self, _event):
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        p.fillRect(self.rect(), qt.theme_color("crust"))
        projector = self.context.projector()
        self._grid(p, projector)
        # ландшафт первым: остальное стоит на нём
        for item_id, entity in sorted(self.doc.data["scene"].items(), key=lambda e: "Terrain" not in e[1]["components"]):
            if not entity["folder"] and tf.visible(self.doc.data["scene"], item_id):
                self._entity(p, projector, item_id, entity)
        self.tool.paint(p)
        self._hint(p)

    def _hint(self, p):
        text = f"{tr(f'tool.{self.tool.name}.hint')}\n{tr('viewport.hint')}"
        flags = Qt.AlignmentFlag.AlignBottom | Qt.AlignmentFlag.AlignLeft | Qt.TextFlag.TextWordWrap
        area = self.rect().adjusted(24, 10, -24, -22)
        p.setPen(Qt.PenStyle.NoPen)
        p.setBrush(qt.theme_color("crust", 190))
        p.drawRoundedRect(p.boundingRect(area, flags, text).adjusted(-12, -8, 12, 8), 10, 10)
        p.setPen(qt.theme_color("text"))
        p.drawText(area, flags, text)

    def _entity(self, p, projector, item_id, entity):
        matrix = tf.world_matrix(self.doc.data["scene"], item_id)
        highlight = qt.theme_color("accent") if item_id in self.doc.selection["scene"] else None
        for name, drawer in DRAWERS.items():
            if name in entity["components"]:
                drawer.draw(p, projector, matrix, entity["components"][name], highlight)
        at = projector.point(matrix.map(tf.ZERO))
        if at and highlight:                    # имена всех сразу сливались бы в кашу
            p.setPen(highlight)
            p.drawText(at + QPointF(14, -14), entity["name"])

    def _grid(self, p, projector):
        step = 10 ** max(0, math.floor(math.log10(max(1, self.camera.distance / 8))))
        cx, cz = (round(v / step) * step for v in (self.camera.target.x(), self.camera.target.z()))
        reach = GRID_LINES * step
        for i in range(-GRID_LINES, GRID_LINES + 1):
            x, z = cx + i * step, cz + i * step
            for value, a, b in ((x, (x, cz - reach), (x, cz + reach)), (z, (cx - reach, z), (cx + reach, z))):
                if line := projector.segment(QVector3D(a[0], 0, a[1]), QVector3D(b[0], 0, b[1])):
                    p.setPen(qt.theme_color("surface2" if value == 0 else "surface0"))
                    p.drawLine(*line)
