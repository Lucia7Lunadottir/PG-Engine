"""Файл звука в «Свойствах»: волна, ▶ и метки петли. Вступление звучит один раз, дальше музыка крутится от метки до метки."""
from pathlib import Path

from PyQt6.QtCore import QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QPainter, QPen
from PyQt6.QtWidgets import QCheckBox, QFormLayout, QHBoxLayout, QLabel, QPushButton, QToolButton, QVBoxLayout, QWidget

from ...kit import call, qt, tr
from ...widgets.icons import set_icon
from ...widgets.number_box import FloatBox

# точек до метки; за сколько секунд до стыка начинать слушать
NEAR = 8
BEFORE = 3.0
LONGEST = 36000.0


class Wave(QWidget):
    sought = pyqtSignal(float)          # доля от нуля до единицы
    loop_moved = pyqtSignal(float, float)       # доли: начало и конец петли

    def __init__(self):
        super().__init__()
        self.peaks = []
        self.part = 0.0
        self.loop = None
        self.grab = None
        self.setMinimumHeight(110)
        self.setMouseTracking(True)
        self.setCursor(Qt.CursorShape.PointingHandCursor)

    def _near(self, x):
        """Какая метка под мышью: 0 — начало, 1 — конец."""
        return next((n for n in (0, 1) if self.loop and abs(self.loop[n] * self.width() - x) <= NEAR), None)

    def mousePressEvent(self, e):
        self.grab = self._near(e.position().x())
        if self.grab is None:
            self.sought.emit(min(1.0, max(0.0, e.position().x() / max(1, self.width()))))

    def mouseMoveEvent(self, e):
        x = min(1.0, max(0.0, e.position().x() / max(1, self.width())))
        if self.grab is None:
            return self.setCursor(Qt.CursorShape.PointingHandCursor if self._near(e.position().x()) is None else Qt.CursorShape.SizeHorCursor)
        start, end = self.loop
        self.loop = (min(x, end - .001), end) if self.grab == 0 else (start, max(x, start + .001))
        self.loop_moved.emit(*self.loop)
        self.update()

    def mouseReleaseEvent(self, _e):
        self.grab = None

    def paintEvent(self, _event):
        p = QPainter(self)
        w = self.width()
        h = self.height()
        p.fillRect(self.rect(), qt.theme_color("crust"))
        color = qt.theme_color("accent")
        pale = qt.theme_color("subtext")
        step = w / max(1, len(self.peaks))
        for n, peak in enumerate(self.peaks):
            high = max(1.0, peak * h * .95)
            inside = not self.loop or self.loop[0] <= n / len(self.peaks) <= self.loop[1]
            p.fillRect(QRectF(n * step, (h - high) / 2, max(1.0, step * .8), high), color if inside else pale)
        for n, at in enumerate(self.loop or ()):
            p.setPen(QPen(qt.theme_color("text"), 2))
            p.drawLine(int(at * w), 0, int(at * w), h)
            p.fillRect(QRectF(at * w if n == 0 else at * w - 10, 0, 10, 14), qt.theme_color("text"))
        if self.part > 0:
            p.fillRect(QRectF(self.part * w - 1, 0, 2, h), qt.theme_color("red"))


class SoundView(QWidget):
    play_wanted = pyqtSignal(str, float, object)        # файл, с какой секунды, петля (начало, конец) или None
    stop_wanted = pyqtSignal()
    look_wanted = pyqtSignal(str)
    loop_changed = pyqtSignal(str, float, float)        # файл, начало и конец петли; нули — петли нет

    def __init__(self, path, loop=(0.0, 0.0)):
        super().__init__()
        self.path = str(path)
        self.length = 0.0
        self.playing = False
        self.loop = loop
        self.setObjectName("inspectorPage")
        title = QLabel(Path(path).name)
        self.about = QLabel()
        self.button = QToolButton()
        self.wave = Wave()
        title.setObjectName("cardTitle")
        self.about.setObjectName("hint")
        call(self.button.setToolTip, tr("sound.listen"))
        self.button.clicked.connect(self.toggle)
        self.wave.sought.connect(lambda part: self.play_wanted.emit(self.path, part * self.length, self._loop()))
        self.wave.loop_moved.connect(lambda a, b: self._set_loop(a * self.length, b * self.length))
        row = QHBoxLayout()
        row.addWidget(self.button)
        row.addWidget(self.about, 1)
        column = QVBoxLayout(self)
        column.setContentsMargins(14, 12, 14, 12)
        column.setSpacing(10)
        for widget in (title, self.wave):
            column.addWidget(widget)
        column.addLayout(row)
        column.addLayout(self._loop_form())
        column.addStretch()
        self.show_at(-1.0)

    def _loop_form(self):
        form = QFormLayout()
        self.on = QCheckBox()
        self.seam = QPushButton()
        self.start = FloatBox(0, LONGEST)
        self.end = FloatBox(0, LONGEST)
        call(self.on.setText, tr("sound.loop"))
        call(self.seam.setText, tr("sound.seam"))
        self.on.clicked.connect(lambda on: self._set_loop(0.0, self.length) if on else self._set_loop(0.0, 0.0))
        self.seam.clicked.connect(lambda: self.play_wanted.emit(self.path, max(self.loop[0], self.loop[1] - BEFORE), self.loop))
        for box in (self.start, self.end):
            box.setDecimals(3)
        self.start.valueChanged.connect(lambda v: self._set_loop(v, self.loop[1]))
        self.end.valueChanged.connect(lambda v: self._set_loop(self.loop[0], v))
        form.addRow(self.on)
        for key, box in (("sound.loop_start", self.start), ("sound.loop_end", self.end)):
            label = QLabel()
            call(label.setText, tr(key))
            form.addRow(label, box)
        form.addRow(self.seam)
        self.form = form
        return form

    # --- петля --------------------------------------------------------------------------
    def _loop(self):
        return self.loop if self.loop[1] > self.loop[0] else None

    def _set_loop(self, start, end):
        start, end = round(max(0.0, start), 3), round(min(end, self.length), 3)
        self.loop = (start, end) if end > start else (0.0, 0.0)
        self._show_loop()
        self.loop_changed.emit(self.path, *self.loop)

    def _show_loop(self):
        on = self._loop() is not None
        self.on.setChecked(on)
        for box, value in ((self.start, self.loop[0]), (self.end, self.loop[1])):
            self.form.setRowVisible(box, on)
            box.blockSignals(True)
            box.setValue(value)
            box.blockSignals(False)
        self.form.setRowVisible(self.seam, on)
        if self.wave.grab is None:
            self.wave.loop = (self.loop[0] / self.length, self.loop[1] / self.length) if on and self.length else None
        self.wave.update()

    # --- звук ------------------------------------------------------------------------------
    def ask(self):
        self.look_wanted.emit(self.path)

    def show_look(self, answer):
        if answer["look"] != self.path:
            return
        self.length = answer["length"]
        self.wave.peaks = answer["peaks"]
        minutes, seconds = divmod(self.length, 60)
        self.about.setText(f"{int(minutes)}:{seconds:05.2f}   {answer['rate'] // 1000} kHz   {answer['channels']} ch" if self.length else str(tr("sound.bad")))
        self.on.setEnabled(self.length > 0)
        self._show_loop()

    def show_at(self, seconds):
        self.playing = seconds >= 0
        set_icon(self.button, "stop" if self.playing else "play")
        self.wave.part = seconds / self.length if self.playing and self.length else 0.0
        self.wave.update()

    def toggle(self):
        if self.playing:
            self.stop_wanted.emit()
        else:
            self.play_wanted.emit(self.path, 0.0, self._loop())
