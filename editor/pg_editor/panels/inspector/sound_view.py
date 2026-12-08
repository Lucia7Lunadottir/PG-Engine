"""Файл звука в «Свойствах»: картинка волны, ▶ и длина."""
from pathlib import Path

from PyQt6.QtCore import QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QPainter
from PyQt6.QtWidgets import QHBoxLayout, QLabel, QToolButton, QVBoxLayout, QWidget

from ...kit import call, qt, tr
from ...widgets.icons import set_icon


class Wave(QWidget):
    sought = pyqtSignal(float)          # доля от нуля до единицы

    def __init__(self):
        super().__init__()
        self.peaks, self.part = [], 0.0
        self.setMinimumHeight(110)
        self.setCursor(Qt.CursorShape.PointingHandCursor)

    def mousePressEvent(self, e):
        self.sought.emit(min(1.0, max(0.0, e.position().x() / max(1, self.width()))))

    def paintEvent(self, _event):
        p, w, h = QPainter(self), self.width(), self.height()
        p.fillRect(self.rect(), qt.theme_color("crust"))
        color, step = qt.theme_color("accent"), w / max(1, len(self.peaks))
        for n, peak in enumerate(self.peaks):
            high = max(1.0, peak * h * .95)
            p.fillRect(QRectF(n * step, (h - high) / 2, max(1.0, step * .8), high), color)
        if self.part > 0:
            p.fillRect(QRectF(self.part * w - 1, 0, 2, h), qt.theme_color("text"))


class SoundView(QWidget):
    play_wanted = pyqtSignal(str, float)
    stop_wanted = pyqtSignal()
    look_wanted = pyqtSignal(str)

    def __init__(self, path):
        super().__init__()
        self.path, self.length, self.playing = str(path), 0.0, False
        self.setObjectName("inspectorPage")
        title, self.about, self.button, self.wave = QLabel(Path(path).name), QLabel(), QToolButton(), Wave()
        title.setObjectName("cardTitle")
        self.about.setObjectName("hint")
        call(self.button.setToolTip, tr("sound.listen"))
        self.button.clicked.connect(self.toggle)
        self.wave.sought.connect(lambda part: self.play_wanted.emit(self.path, part * self.length))
        row = QHBoxLayout()
        row.addWidget(self.button)
        row.addWidget(self.about, 1)
        column = QVBoxLayout(self)
        column.setContentsMargins(14, 12, 14, 12)
        column.setSpacing(10)
        for widget in (title, self.wave):
            column.addWidget(widget)
        column.addLayout(row)
        column.addStretch()
        self.show_at(-1.0)

    def ask(self):
        self.look_wanted.emit(self.path)

    def show_look(self, answer):
        if answer["look"] != self.path:
            return
        self.length, self.wave.peaks = answer["length"], answer["peaks"]
        minutes, seconds = divmod(self.length, 60)
        self.about.setText(f"{int(minutes)}:{seconds:05.2f}   {answer['rate'] // 1000} kHz   {answer['channels']} ch" if self.length else str(tr("sound.bad")))
        self.wave.update()

    def show_at(self, seconds):
        self.playing = seconds >= 0
        set_icon(self.button, "stop" if self.playing else "play")
        self.wave.part = seconds / self.length if self.playing and self.length else 0.0
        self.wave.update()

    def toggle(self):
        if self.playing:
            self.stop_wanted.emit()
        else:
            self.play_wanted.emit(self.path, 0.0)
