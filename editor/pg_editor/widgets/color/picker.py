"""Окошко цвета. Всё меняется сразу, пока двигаешь; окно сцены при этом открыто."""
import colorsys

from PyQt6.QtCore import QSettings, Qt, pyqtSignal
from PyQt6.QtGui import QColor
from PyQt6.QtWidgets import QDialog, QGridLayout, QHBoxLayout, QLabel, QLineEdit, QToolButton, QVBoxLayout

from ...kit import call, tr
from ..icons import set_icon
from .parts import Channel, Dropper, HueStrip, ShadeField, Swatch, hsv

PALETTE = "colors/palette"
COLUMNS = 10
MOST = 30
START = ("#ffffff", "#808080", "#000000", "#e53935", "#fb8c00", "#fdd835", "#43a047", "#1e88e5", "#8e24aa", "#ec407a")


class ColorPicker(QDialog):
    changed = pyqtSignal(str)

    def __init__(self, color, parent=None):
        super().__init__(parent, Qt.WindowType.Tool)
        self.settings = QSettings("PG Engine", "Editor")
        self.before = QColor(color)
        self.h = 0.0
        self.s = 0.0
        self.v = 1.0
        call(self.setWindowTitle, tr("color.title"))
        self.setFixedWidth(320)
        self.field = ShadeField()
        self.strip = HueStrip()
        self.hex = QLineEdit()
        self.old = QToolButton()
        self.new = QLabel()
        self.field.moved.connect(lambda x, y: self._set(s=x, v=1 - y))
        self.strip.moved.connect(lambda x, _y: self._set(h=min(x, .9999)))
        self.hex.editingFinished.connect(lambda: self.hex.isModified() and self.take(self.hex.text()))
        column = QVBoxLayout(self)
        column.setSpacing(10)
        column.addLayout(self._top())
        for widget in (self.field, self.strip, *self._channels()):
            column.addWidget(widget)
        self.palette_grid = QGridLayout()
        self.palette_grid.setSpacing(4)
        column.addLayout(self.palette_grid)
        self._fill_palette()
        self.show_color(color)

    # --- из чего состоит --------------------------------------------------------------
    def _top(self):
        """Было, стало, пипетка, код цвета."""
        row = QHBoxLayout()
        drop = QToolButton()
        call(self.old.setToolTip, tr("color.before"))
        self.old.setStyleSheet(f"QToolButton {{ background: {self.before.name()}; border-radius: 4px; }}")
        self.old.clicked.connect(lambda: self.take(self.before.name()))
        for widget in (self.old, self.new):
            widget.setFixedSize(44, 28)
            row.addWidget(widget)
        set_icon(drop, "dropper")
        call(drop.setToolTip, tr("color.dropper"))
        drop.clicked.connect(lambda: self.pick_from_screen())
        self.hex.setMaxLength(9)
        row.addWidget(drop)
        row.addWidget(self.hex, 1)
        return row

    def _channels(self):
        def rgb(channel_index):
            def ends(part):
                channels = [self.color.redF(), self.color.greenF(), self.color.blueF()]
                channels[channel_index] = part
                return QColor.fromRgbF(*channels)
            return ends
        self.rgb = [Channel(name, 255, rgb(index)) for index, name in enumerate("RGB")]
        self.hsv = [Channel("H", 359, lambda fraction: hsv(fraction, 1, 1)), Channel("S", 100, lambda fraction: hsv(self.h, fraction, self.v)), Channel("V", 100, lambda fraction: hsv(self.h, self.s, fraction))]
        for channel in self.rgb:
            channel.changed.connect(lambda _v: self.take(QColor(*(channel_row.box.value() for channel_row in self.rgb)).name()))
        for name, channel in zip("hsv", self.hsv):
            channel.changed.connect(lambda number, name=name, most=channel.most: self._set(**{name: number / (360 if most == 359 else most)}))
        return [*self.rgb, *self.hsv]

    # --- цвет -------------------------------------------------------------------------------
    @property
    def color(self):
        return hsv(self.h, self.s, self.v)

    def show_color(self, text):
        """Показать цвет, не сообщая о нём. У серого нет оттенка, поэтому прежний остаётся."""
        color = QColor(text)
        if not color.isValid() or color.name() == self.color.name() and self.hex.text():
            return
        hue, saturation, brightness = colorsys.rgb_to_hsv(color.redF(), color.greenF(), color.blueF())
        self.s = saturation
        self.v = brightness
        if saturation > 0 and brightness > 0:
            self.h = hue
        self._refresh()

    def take(self, text):
        """Выбрали цвет: кодом, из палитры, пипеткой."""
        text = text.strip()
        color = QColor(text if text.startswith("#") else f"#{text}")
        if not color.isValid():
            color = QColor(text)
        if color.isValid():
            self.show_color(color.name())
            self.changed.emit(color.name())
        self._refresh()

    def _set(self, **values):
        for name, value in values.items():
            setattr(self, name, value)
        self._refresh()
        self.changed.emit(self.color.name())

    def _refresh(self):
        color = self.color
        self.field.show_color(self.h, self.s, self.v)
        self.strip.show_hue(self.h)
        self.new.setStyleSheet(f"QLabel {{ background: {color.name()}; border-radius: 4px; }}")
        self.hex.setText(color.name())
        for channel, value in zip([*self.rgb, *self.hsv], (color.red(), color.green(), color.blue(), round(self.h * 360) % 360, round(self.s * 100), round(self.v * 100))):
            channel.show_value(value)

    # --- пипетка и палитра --------------------------------------------------------------------
    def pick_from_screen(self):
        window = self.parent().window() if self.parent() else self
        dropper = Dropper(window)
        dropper.picked.connect(lambda color: self.take(color.name()))
        return dropper

    def colors(self):
        saved = self.settings.value(PALETTE)
        return [color for color in (saved if isinstance(saved, list) else START) if QColor(color).isValid()]

    def remember(self, colors):
        self.settings.setValue(PALETTE, colors[:MOST])
        self._fill_palette()

    def _fill_palette(self):
        while self.palette_grid.count():
            old = self.palette_grid.takeAt(0).widget()
            old.hide()
            old.deleteLater()           # не сразу: сигнал мог прийти от этого квадратика
        colors = self.colors()
        add = QToolButton()
        for index, color in enumerate(colors):
            swatch = Swatch(color)
            swatch.taken.connect(self.take)
            swatch.removed.connect(lambda removed_color: self.remember([x for x in self.colors() if x != removed_color]))
            self.palette_grid.addWidget(swatch, index // COLUMNS, index % COLUMNS)
        add.setText("+")
        add.setFixedSize(24, 24)
        call(add.setToolTip, tr("color.add"))
        add.clicked.connect(lambda: self.remember(list(dict.fromkeys([*self.colors(), self.color.name()]))))
        self.palette_grid.addWidget(add, len(colors) // COLUMNS, len(colors) % COLUMNS)
