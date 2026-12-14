"""Одна группа микшера: громкость, полоска уровня, эффекты."""
import math

from PyQt6.QtCore import QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QColor, QLinearGradient, QPainter
from PyQt6.QtWidgets import QComboBox, QFrame, QGridLayout, QHBoxLayout, QLabel, QMenu, QToolButton, QVBoxLayout, QWidget

from ...core import audio_mixer as mix
from ...kit import call, qt, tr
from ...widgets.safe_slider import SafeSlider

STEPS = 1000


def decibels(volume):
    return "−∞" if volume <= .001 else f"{20 * math.log10(volume):+.1f}".replace("-", "−")


class Meter(QWidget):
    """Насколько громко сейчас: зелёное — хорошо, красное — перегруз."""

    def __init__(self):
        super().__init__()
        self.level = 0.0
        self.setFixedWidth(10)

    def show_level(self, level):
        self.level = level
        self.update()

    def paintEvent(self, _event):
        p = QPainter(self)
        h = self.height()
        p.fillRect(self.rect(), qt.theme_color("crust"))
        # 60 децибел на всю высоту: так видно и тихое
        part = max(0.0, min(1.0, 1 + 20 * math.log10(max(self.level, 1e-4)) / 60))
        fill = QLinearGradient(0, h, 0, 0)
        for at, color in ((0, "#3fae5a"), (.75, "#c9c23a"), (.95, "#d8443c")):
            fill.setColorAt(at, QColor(color))
        p.fillRect(QRectF(0, h * (1 - part), self.width(), h * part), fill)


class Knob(SafeSlider):
    """Горизонтальный ползунок дробного числа. Двойной щелчок — как было."""
    turned = pyqtSignal(float)

    def __init__(self, low, high, usual):
        super().__init__(Qt.Orientation.Horizontal)
        self.low = low
        self.high = high
        self.usual = usual
        self.setRange(0, STEPS)
        self.valueChanged.connect(lambda v: self.turned.emit(self._value(v)))

    def _steep(self):
        return self.high / max(self.low, 1) > 50        # герцы: ухо слышит их в разах

    def _value(self, step):
        t = step / STEPS
        return self.low * (self.high / self.low) ** t if self._steep() else self.low + (self.high - self.low) * t

    def show_value(self, value):
        value = min(self.high, max(self.low, value))
        t = math.log(value / self.low) / math.log(self.high / self.low) if self._steep() else (value - self.low) / (self.high - self.low)
        self.blockSignals(True)
        self.setValue(round(t * STEPS))
        self.blockSignals(False)

    def mouseDoubleClickEvent(self, _e):
        self.turned.emit(self.usual)

    def wheelEvent(self, e):
        e.ignore()


class Strip(QFrame):
    def __init__(self, doc, name):
        super().__init__()
        self.doc = doc
        self.name = name
        self.knobs = {}
        self.setObjectName("card")
        self.setFixedWidth(190)
        title = QLabel(name)
        self.number = QLabel()
        title.setObjectName("cardTitle")
        self.fader = SafeSlider(Qt.Orientation.Vertical)
        self.meter = Meter()
        self.fader.setRange(0, 1500)
        self.fader.setMinimumHeight(90)
        self.fader.valueChanged.connect(lambda v: self._change({"volume": v / 1000}, "volume"))
        self.fader.mouseDoubleClickEvent = lambda _e: self._change({"volume": 1.0})
        self.mute = self._switch("M", "mute")
        self.solo = self._switch("S", "solo")
        self.more = QToolButton()
        self.more.setText("＋")
        call(self.more.setToolTip, tr("mixer.effect"))
        self.more.clicked.connect(self._menu)
        self._lay_out(title)

    def _lay_out(self, title):
        head = QHBoxLayout()
        side = QVBoxLayout()
        middle = QHBoxLayout()
        head.addWidget(title, 1)
        head.addWidget(self.more)
        side.addWidget(self.number)
        side.addWidget(self.mute)
        if self.name != mix.MASTER:
            side.addWidget(self.solo)
        side.addStretch()
        middle.addWidget(self.meter)
        middle.addWidget(self.fader)
        middle.addLayout(side, 1)
        self.effects = QGridLayout()
        self.effects.setVerticalSpacing(4)
        column = QVBoxLayout(self)
        column.setContentsMargins(10, 8, 10, 10)
        column.setSpacing(8)
        column.addLayout(head)
        column.addLayout(middle, 1)
        column.addLayout(self.effects)

    def _switch(self, text, field):
        button = QToolButton()
        button.setText(text)
        button.setObjectName("tool")
        button.setCheckable(True)
        call(button.setToolTip, tr(f"mixer.{field}"))
        button.clicked.connect(lambda on: self._change({field: on}))
        return button

    @property
    def group(self):
        return self.doc.data["mixer"].get(self.name)

    def _change(self, values, merge=None):
        if self.group:
            mix.change(self.doc, self.name, values, ("mixer", self.name, merge) if merge else None)

    # --- показать ---------------------------------------------------------------------
    def refresh(self):
        g = self.group
        self.fader.blockSignals(True)
        self.fader.setValue(round(g["volume"] * 1000))
        self.fader.blockSignals(False)
        self.number.setText(f"{decibels(g['volume'])} dB")
        self.mute.setChecked(g["mute"])
        self.solo.setChecked(g["solo"])
        shown = tuple(e for e in mix.EFFECTS if mix.is_on(g, e))
        if shown != tuple(dict.fromkeys(e for e, _f in self.knobs)):
            self._build(shown)
        for (_effect, field), knob in self.knobs.items():
            knob.show_value(g[field])
        if "duck" in shown:
            self._fill_duck()

    def _build(self, shown):
        while self.effects.count():
            old = self.effects.takeAt(0).widget()
            old.hide()
            old.deleteLater()
        self.knobs = {}
        row = 0
        for effect in shown:
            label = QLabel()
            off = QToolButton()
            call(label.setText, tr(f"mixer.{effect}"))
            off.setText("×")
            off.clicked.connect(lambda _=False, e=effect: self.turn(e, False))
            self.effects.addWidget(label, row, 0)
            self.effects.addWidget(off, row, 1)
            row += 1
            if effect == "duck":
                self.duck = QComboBox()
                self.duck.activated.connect(lambda i: self._change({"duck_by": self.duck.itemText(i)}))
                self.effects.addWidget(self.duck, row, 0, 1, 2)
                row += 1
            for field, low, high, usual in mix.EFFECTS[effect]:
                knob = self.knobs[effect, field] = Knob(low, high, usual)
                call(knob.setToolTip, tr(f"mixer.{field}"))
                knob.turned.connect(lambda v, f=field: self._change({f: v}, f))
                self.effects.addWidget(knob, row, 0, 1, 2)
                row += 1

    def _fill_duck(self):
        others = [n for n in mix.names(self.doc.data["mixer"]) if n not in (self.name, mix.MASTER)]
        self.duck.clear()
        self.duck.addItems(others)
        self.duck.setCurrentIndex(max(0, self.duck.findText(self.group["duck_by"])))

    # --- эффекты ------------------------------------------------------------------------
    def turn(self, effect, on):
        if effect == "duck":
            others = [n for n in mix.names(self.doc.data["mixer"]) if n not in (self.name, mix.MASTER)]
            return self._change({"duck_by": ("Voice" if "Voice" in others else others[0]) if on and others else ""})
        fields = mix.EFFECTS[effect]
        self._change({f: usual for f, _l, _h, usual in fields} if on else {fields[0][0]: 0.0})

    def build_menu(self):
        menu = QMenu(self)
        g = self.group
        for effect in mix.EFFECTS:
            action = menu.addAction(str(tr(f"mixer.{effect}")), lambda e=effect: self.turn(e, not mix.is_on(self.group, e)))
            action.setCheckable(True)
            action.setChecked(mix.is_on(g, effect))
        if self.name != mix.MASTER:
            menu.addSeparator()
            zones = menu.addAction(str(tr("mixer.zones")), lambda: self._change({"zones": not self.group["zones"]}))
            zones.setCheckable(True)
            zones.setChecked(g["zones"])
            menu.addAction(str(tr("mixer.remove")), lambda: mix.remove(self.doc, self.name))
        return menu

    def _menu(self):
        self.build_menu().exec(self.more.mapToGlobal(self.more.rect().bottomLeft()))
