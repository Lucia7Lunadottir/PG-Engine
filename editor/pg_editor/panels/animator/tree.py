"""Анимации состояния: одна или Blend Tree. У дерева по двум параметрам — поле с точками, их двигают мышью."""
from PyQt6.QtCore import QPointF, Qt, pyqtSignal
from PyQt6.QtGui import QColor, QPainter, QPen
from PyQt6.QtWidgets import QFormLayout, QHBoxLayout, QLabel, QPushButton, QToolButton, QVBoxLayout, QWidget

from ...core.anim import controller as ctl
from ...core.schema import Field
from ...kit import call, qt, tr
from ...widgets.combos import choice, number
from ...widgets.reference_fields import ClipEditor

DOT = 6
EDGE = 18


class TreeField(QWidget):
    """Клипы — точки на поле. Точку тянут мышью, новое место сообщается, когда её отпустили."""
    moved = pyqtSignal(int, float, float)

    def __init__(self, places):
        super().__init__()
        self.places = [tuple(p) for p in places]
        self.held = -1
        self.reach = max([1.0, *(abs(v) for p in self.places for v in p)])
        self.setFixedHeight(200)

    def _scale(self):
        return (min(self.width(), self.height()) / 2 - EDGE) / self.reach

    def spot(self, place):
        return QPointF(self.width() / 2 + place[0] * self._scale(), self.height() / 2 - place[1] * self._scale())

    def paintEvent(self, _event):
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        p.fillRect(self.rect(), qt.theme_color("crust"))
        middle = self.spot((0, 0)).toPoint()
        p.setPen(QPen(qt.theme_color("surface1"), 1))
        p.drawLine(0, middle.y(), self.width(), middle.y())
        p.drawLine(middle.x(), 0, middle.x(), self.height())
        for n, place in enumerate(self.places):
            at = self.spot(place)
            p.setPen(Qt.PenStyle.NoPen)
            p.setBrush(QColor("#4aa3ff") if n != self.held else qt.theme_color("accent"))
            p.drawEllipse(at, DOT, DOT)
            p.setPen(qt.theme_color("text"))
            p.drawText(at + QPointF(DOT + 3, -DOT), str(n + 1))

    def mousePressEvent(self, e):
        far = [(self.spot(p) - e.position()).manhattanLength() for p in self.places]
        near = min(range(len(far)), key=far.__getitem__, default=-1)
        self.held = near if near >= 0 and far[near] < DOT * 3 else -1
        self.update()

    def mouseMoveEvent(self, e):
        if self.held < 0:
            return
        at = e.position()
        limit = self.reach * 1.2
        x = (at.x() - self.width() / 2) / self._scale()
        y = (self.height() / 2 - at.y()) / self._scale()
        self.places[self.held] = tuple(round(max(-limit, min(limit, v)), 2) for v in (x, y))
        self.update()

    def mouseReleaseEvent(self, _event):
        held, self.held = self.held, -1
        if held >= 0:
            self.moved.emit(held, *self.places[held])
        self.update()


class MotionBox(QWidget):
    edited = pyqtSignal(dict)           # что поменять в состоянии

    def __init__(self, data, parameters, context):
        super().__init__()
        self.data = data
        self.motions = data["motions"]
        self.context = context
        self.plane = data["tree"] != ctl.TREES[0] and len(self.motions) > 1
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        title = self._label("animator.tree" if len(self.motions) > 1 else "animator.motion")
        title.setObjectName("cardTitle")
        column.addWidget(title)
        if len(self.motions) > 1:
            column.addLayout(self._tree(parameters))
        if self.plane:
            self.field = TreeField([(m["x"], m["y"]) for m in self.motions])
            self.field.moved.connect(lambda n, x, y: self._change(n, x=x, y=y))
            column.addWidget(self.field)
        for n in range(len(self.motions)):
            column.addLayout(self._motion(n))
        add = QPushButton()
        call(add.setText, tr("animator.add_motion"))
        add.clicked.connect(self._add)
        column.addWidget(add)

    def _label(self, key):
        label = QLabel()
        call(label.setText, tr(key))
        return label

    def _tree(self, parameters):
        form = QFormLayout()
        options = ["", *parameters]
        kind = choice([tr(f"animator.tree_{k}") for k in ctl.TREES], tr(f"animator.tree_{self.data['tree']}"), lambda _text: self.edited.emit({"tree": ctl.TREES[kind.currentIndex()]}))
        form.addRow(self._label("animator.tree_kind"), kind)
        for key, name in (("animator.parameter_x", "blend"), ("animator.parameter_y", "blendY")) if self.plane else (("animator.parameter", "blend"),):
            form.addRow(self._label(key), choice(options, self.data[name], lambda v, name=name: self.edited.emit({name: v})))
        return form

    def _change(self, n, **values):
        self.edited.emit({"motions": [{**m, **values} if k == n else m for k, m in enumerate(self.motions)]})

    def _add(self):
        top = max((m["threshold"] for m in self.motions), default=-1.0)
        self.edited.emit({"motions": [*self.motions, ctl.motion(threshold=top + 1)]})

    def _motion(self, n):
        motion = self.motions[n]
        box = QVBoxLayout()
        row = QHBoxLayout()
        clip = ClipEditor(Field("Clip", "clip", ""))
        clip.attach(self.context)
        clip.set_value(motion["clip"])
        clip.edited.connect(lambda v: self._change(n, clip=v))
        box.addWidget(clip)
        if len(self.motions) == 1:
            return box
        places = (("X", "x"), ("Y", "y")) if self.plane else ((tr("animator.threshold"), "threshold"),)
        if self.plane:
            row.addWidget(QLabel(str(n + 1)))
        for text, name in (*places, (tr("animator.speed"), "speed")):
            label = QLabel()
            call(label.setText, text)
            row.addWidget(label)
            row.addWidget(number(motion[name], lambda v, name=name: self._change(n, **{name: v})), 1)
        remove = QToolButton()
        remove.setText("✕")
        remove.clicked.connect(lambda: self.edited.emit({"motions": [m for k, m in enumerate(self.motions) if k != n]}))
        row.addWidget(remove)
        box.addLayout(row)
        return box
