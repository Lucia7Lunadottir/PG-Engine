"""Окно сцены: камера, сетка, выбор и перемещение объектов.

Пока рисует схему через QPainter. Настоящая картинка придёт сюда от C#-движка;
камера, выбор и стрелки перемещения останутся те же.
"""
import math

from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QColor, QMatrix4x4, QPainter, QPen, QPolygonF, QQuaternion, QVector3D
from PyQt6.QtWidgets import QWidget

from ..kit import qt, tr

AXES = {"X": (QVector3D(1, 0, 0), "#f0616d"), "Y": (QVector3D(0, 1, 0), "#7bd88f"), "Z": (QVector3D(0, 0, 1), "#5ca8ff")}
NEAR = 0.1
CUBE = [QVector3D(x, y, z) for x in (-.5, .5) for y in (-.5, .5) for z in (-.5, .5)]
EDGES = [(a, b) for a in range(8) for b in range(a + 1, 8) if bin(a ^ b).count("1") == 1]
MARKS = (("Crowd", "◎"), ("Camera", "▣"), ("Light", "☀"), ("VolumetricFog", "☁"))


class OrbitCamera:
    def __init__(self):
        self.target, self.yaw, self.pitch, self.distance = QVector3D(0, 1, 0), 35.0, 25.0, 12.0

    def position(self):
        yaw, pitch = math.radians(self.yaw), math.radians(self.pitch)
        return self.target + QVector3D(math.sin(yaw) * math.cos(pitch), math.sin(pitch),
                                       math.cos(yaw) * math.cos(pitch)) * self.distance

    def view(self):
        m = QMatrix4x4()
        m.lookAt(self.position(), self.target, QVector3D(0, 1, 0))
        return m

    def orbit(self, dx, dy):
        self.yaw -= dx * .4
        self.pitch = max(-89.0, min(89.0, self.pitch + dy * .4))

    def pan(self, dx, dy, height):
        k = 2 * self.distance * math.tan(math.radians(30)) / max(1, height)
        rows = self.view()
        right, up = rows.row(0).toVector3D(), rows.row(1).toVector3D()
        self.target += right * (-dx * k) + up * (dy * k)

    def zoom(self, steps):
        self.distance = max(.5, min(2000.0, self.distance * .88 ** steps))


class Viewport(QWidget):
    section = "scene"

    def __init__(self, doc):
        super().__init__()
        self.doc, self.camera = doc, OrbitCamera()
        self.drag, self.last, self.gesture = None, None, 0
        self.setMinimumSize(320, 240)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        doc.changed.connect(lambda s, _ids: s == "scene" and self.update())
        doc.selected.connect(lambda _s: self.update())
        doc.loaded.connect(self.update)

    # --- математика -----------------------------------------------------
    def world(self, item_id):
        """Мировая матрица объекта с учётом всех родителей."""
        result, scene = QMatrix4x4(), self.doc.data["scene"]
        chain = []
        while item_id in scene:
            chain.append(scene[item_id]["components"]["Transform"])
            item_id = scene[item_id]["parent"]
        for t in reversed(chain):
            result.translate(*map(float, t["Position"]))
            result.rotate(QQuaternion.fromEulerAngles(*map(float, t["Rotation"])))
            result.scale(*map(float, t["Scale"]))
        return result

    def origin(self, item_id):
        return self.world(item_id).map(QVector3D(0, 0, 0))

    def visible_in_tree(self, item_id):
        scene = self.doc.data["scene"]
        while item_id in scene:
            if not scene[item_id]["active"]:
                return False
            item_id = scene[item_id]["parent"]
        return True

    def to_screen(self, eye):
        k = self.height() / 2 / math.tan(math.radians(30)) / -eye.z()
        return QPointF(self.width() / 2 + eye.x() * k, self.height() / 2 - eye.y() * k)

    def project(self, point):
        eye = self.camera.view().map(point)
        return self.to_screen(eye) if eye.z() < -NEAR else None

    def segment(self, a, b, view):
        """Отрезок на экране; часть позади камеры отрезается."""
        a, b = view.map(a), view.map(b)
        if a.z() > -NEAR and b.z() > -NEAR:
            return None
        if a.z() > -NEAR:
            a, b = b, a
        if b.z() > -NEAR:
            b = a + (b - a) * ((-NEAR - a.z()) / (b.z() - a.z()))
        return self.to_screen(a), self.to_screen(b)

    def gizmo(self):
        """{ось: (начало, конец на экране, длина в мире)} для выделенного объекта."""
        chosen = self.doc.selection["scene"]
        if not chosen or chosen[-1] not in self.doc.data["scene"]:
            return {}
        start = self.origin(chosen[-1])
        length = max(.3, (start - self.camera.position()).length() * .14)
        a = self.project(start)
        result = {}
        for name, (axis, _color) in AXES.items():
            b = self.project(start + axis * length)
            if a and b:
                result[name] = (a, b, length)
        return result

    # --- рисование --------------------------------------------------------
    def paintEvent(self, _event):
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        p.fillRect(self.rect(), qt.theme_color("crust"))
        view = self.camera.view()
        self._grid(p, view)
        scene = self.doc.data["scene"]
        chosen = self.doc.selection["scene"]
        for item_id, entity in scene.items():
            if self.visible_in_tree(item_id):
                self._entity(p, view, item_id, entity, item_id in chosen)
        for name, (a, b, _len) in self.gizmo().items():
            color = QColor(AXES[name][1])
            p.setPen(QPen(color, 3))
            p.drawLine(a, b)
            p.setBrush(color)
            p.drawEllipse(b, 6, 6)
            p.drawText(b + QPointF(9, 4), name)
        p.setPen(qt.text_color("subtext"))
        p.drawText(self.rect().adjusted(14, 10, -14, -12),
                   Qt.AlignmentFlag.AlignBottom | Qt.AlignmentFlag.AlignLeft | Qt.TextFlag.TextWordWrap,
                   str(tr("viewport.hint")))

    def _grid(self, p, view):
        step = 10 ** max(0, math.floor(math.log10(max(1, self.camera.distance / 8))))
        cx = round(self.camera.target.x() / step) * step
        cz = round(self.camera.target.z() / step) * step
        for i in range(-20, 21):
            for a, b, at in ((QVector3D(cx + i * step, 0, cz - 20 * step), QVector3D(cx + i * step, 0, cz + 20 * step), cx + i * step),
                             (QVector3D(cx - 20 * step, 0, cz + i * step), QVector3D(cx + 20 * step, 0, cz + i * step), cz + i * step)):
                line = self.segment(a, b, view)
                if line:
                    p.setPen(qt.theme_color("surface2" if at == 0 else "surface0"))
                    p.drawLine(*line)

    def _entity(self, p, view, item_id, entity, chosen):
        matrix, parts = self.world(item_id), entity["components"]
        color = qt.theme_color("accent") if chosen else qt.theme_color("subtext")
        if "MeshRenderer" in parts:
            own = QColor(parts["MeshRenderer"]["Color"])
            points = [matrix.map(v) for v in CUBE]
            flat = [view.map(v) for v in points]
            if all(v.z() < -NEAR for v in flat):
                hull = [self.to_screen(v) for v in flat]
                fill = QColor(own)
                fill.setAlpha(70)
                p.setPen(Qt.PenStyle.NoPen)
                p.setBrush(fill)
                for face in ((0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)):
                    p.drawPolygon(QPolygonF([hull[i] for i in face]))
            p.setPen(QPen(color if chosen else own, 2.4 if chosen else 1.4))
            for a, b in EDGES:
                line = self.segment(points[a], points[b], view)
                if line:
                    p.drawLine(*line)
        if "Crowd" in parts:
            self._ring(p, view, matrix, parts["Crowd"]["Radius"], color)
        at = self.project(matrix.map(QVector3D(0, 0, 0)))
        if at:
            mark = next((m for c, m in MARKS if c in parts), "•")
            p.setPen(color)
            if "MeshRenderer" not in parts or "Crowd" in parts:
                p.drawText(QRectF(at.x() - 14, at.y() - 14, 28, 28), Qt.AlignmentFlag.AlignCenter, mark)
            p.drawText(at + QPointF(12, -12), entity["name"])

    def _ring(self, p, view, matrix, radius, color):
        center = matrix.map(QVector3D(0, 0, 0))
        pts = [center + QVector3D(math.cos(a) * radius, 0, math.sin(a) * radius)
               for a in (math.tau * i / 48 for i in range(49))]
        p.setPen(QPen(color, 1.4, Qt.PenStyle.DashLine))
        for a, b in zip(pts, pts[1:]):
            line = self.segment(a, b, view)
            if line:
                p.drawLine(*line)

    # --- мышь ---------------------------------------------------------------
    def pick(self, pos):
        best, best_distance = None, 26
        for item_id in self.doc.data["scene"]:
            at = self.project(self.origin(item_id)) if self.visible_in_tree(item_id) else None
            if at and (d := math.hypot(at.x() - pos.x(), at.y() - pos.y())) < best_distance:
                best, best_distance = item_id, d
        return best

    def axis_at(self, pos):
        best, best_distance = None, 10
        for name, (a, b, _len) in self.gizmo().items():
            d, length2 = b - a, (b.x() - a.x()) ** 2 + (b.y() - a.y()) ** 2
            if length2 < 100:            # ось смотрит прямо в камеру
                continue
            t = QPointF.dotProduct(pos - a, d) / length2
            if .25 < t < 1.15:           # у самого центра щелчок выбирает объект
                near = a + d * t
                distance = math.hypot(near.x() - pos.x(), near.y() - pos.y())
                if distance < best_distance:
                    best, best_distance = name, distance
        return best

    def mousePressEvent(self, e):
        self.last = e.position()
        if e.button() == Qt.MouseButton.RightButton:
            self.drag = "orbit"
        elif e.button() == Qt.MouseButton.MiddleButton:
            self.drag = "pan"
        elif e.button() == Qt.MouseButton.LeftButton:
            axis = self.axis_at(e.position())
            if axis:
                self.drag = axis
                self.gesture += 1
                return
            hit = self.pick(e.position())
            if e.modifiers() & Qt.KeyboardModifier.ControlModifier and hit:
                chosen = list(self.doc.selection["scene"])
                chosen.remove(hit) if hit in chosen else chosen.append(hit)
                self.doc.select("scene", chosen)
            else:
                self.doc.select("scene", [hit] if hit else [])

    def mouseMoveEvent(self, e):
        if not self.drag or self.last is None:
            return
        delta, self.last = e.position() - self.last, e.position()
        if self.drag == "orbit":
            self.camera.orbit(delta.x(), delta.y())
        elif self.drag == "pan":
            self.camera.pan(delta.x(), delta.y(), self.height())
        else:
            self._move(self.drag, delta)
        self.update()

    def _move(self, name, delta):
        if name not in (lines := self.gizmo()):
            return
        a, b, length = lines[name]
        d = b - a
        length2 = QPointF.dotProduct(d, d)
        if length2 < 100:
            return
        shift = AXES[name][0] * (QPointF.dotProduct(delta, d) / length2 * length)
        chosen = self.doc.selection["scene"]
        changes = {}
        for item_id in chosen:
            if any(item_id in self.doc.descendants([o]) for o in chosen if o != item_id):
                continue              # поедет вместе с родителем
            item = self.doc.copy("scene", item_id)
            inverse, ok = self.world(item["parent"]).inverted()
            if not ok:                # у родителя масштаб 0
                continue
            local = inverse.mapVector(shift)
            t = item["components"]["Transform"]
            t["Position"] = [round(v + s, 5) for v, s in zip(t["Position"], (local.x(), local.y(), local.z()))]
            changes[item_id] = item
        self.doc.edit(tr("edit.move"), "scene", changes, merge=("move", self.gesture))

    def mouseReleaseEvent(self, _e):
        self.drag = None

    def wheelEvent(self, e):
        self.camera.zoom(e.angleDelta().y() / 120)
        self.update()

    def focus_selection(self):
        chosen = self.doc.selection["scene"]
        if chosen:
            self.camera.target = self.origin(chosen[-1])
            self.camera.distance = 6.0
            self.update()
