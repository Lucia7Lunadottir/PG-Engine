"""Где на виджете кривых какое время и значение. Видно окно: по времени от start на span секунд, по значению low…high."""
from PyQt6.QtCore import QPointF
from PyQt6.QtWidgets import QWidget

from ...core.anim import anim_clip as ac
from .selection import KeySelection

# TOP — полоса времени сверху; ARM — длина ручки в точках
LEFT = 54
EDGE = 16
TOP = 22
KEY = 6
ARM = 46
COLORS = ("#e5626e", "#6fbf73", "#5c9ded")


def parts(value):
    """Строка (выбор, файл) — ступенька без высоты: на графике ключи в одну линию."""
    return value if isinstance(value, list) else [0.0] if isinstance(value, str) else [value]


class CurveSpace(QWidget):
    def __init__(self, edit):
        """edit — ClipEditing: он пишет в документ."""
        super().__init__()
        self.edit = edit
        self.target = None
        self.length = 1.0
        self.time = 0.0
        self.low = -1.0
        self.high = 1.0
        self.start = 0.0
        self.span = 1.0
        # chosen — время ключа, с которым работают усики и меню
        self.chosen = None
        self.held = None
        self.view_fixed = False
        # hidden — выключенные составляющие (0 X, 1 Y, 2 Z)
        self.selection = KeySelection()
        self.hidden = set()

    # --- показать ------------------------------------------------------------------------
    @property
    def keys(self):
        keys = self.edit.keys(self.target)
        return keys if self.target and self.target[0] != "Event" else []

    def visible(self):
        """Составляющие, которые видны и ловят мышь."""
        count = len(parts(self.keys[0][1])) if self.keys else 0
        return [part for part in range(count) if part not in self.hidden]

    def show_track(self, target, length):
        if target != self.target:
            self.target = target
            self.chosen = None
            self.view_fixed = False
            self.selection.clear()
        self.length = max(.01, length)
        if self.held is None:                   # пока ключи тянут, их время в выделении ещё прежнее
            self.selection.keep(self.keys)
        if self.chosen is not None and all(abs(k[0] - self.chosen) > 1e-4 for k in self.keys):
            self.chosen = None
        if not self.view_fixed and self.held is None:
            self.fit()
        self.update()

    def show_time(self, time):
        self.time = time
        self.update()

    def fit(self):
        """Показать кривую целиком: весь клип по времени, все видимые составляющие по значению."""
        self.start = 0.0
        self.span = self.length
        shown = self.visible() or [0]
        values = [parts(k[1])[p] for k in self.keys for p in shown]
        values += [parts(ac.curve(self.keys, n, self._between(n, s / 8), self._smooth()))[p]
                   for n in range(len(self.keys) - 1) for s in range(9) for p in shown]
        low = min(values, default=-1.0)
        high = max(values, default=1.0)
        room = max((high - low) * .15, .1)
        self.low = low - room
        self.high = high + room

    def _smooth(self):
        return self.edit.clip["smooth"] if self.edit.clip else True

    def _between(self, n, part):
        a = self.keys[n][0]
        b = self.keys[n + 1][0]
        return a + (b - a) * part

    # --- место <-> время и значение ---------------------------------------------------------
    def _width(self):
        return max(1, self.width() - LEFT - 2 * EDGE)

    def x_of(self, time):
        return LEFT + EDGE + (time - self.start) / self.span * self._width()

    def time_at(self, x):
        return min(self.length, max(0.0, self.start + (x - LEFT - EDGE) / self._width() * self.span))

    def y_of(self, value):
        return TOP + (self.high - value) / (self.high - self.low) * max(1, self.height() - TOP - 8)

    def value_at(self, y):
        return self.high - (y - TOP) / max(1, self.height() - TOP - 8) * (self.high - self.low)

    def _scale(self):
        """Точек на секунду и точек на единицу."""
        return self._width() / self.span, max(1, self.height() - TOP - 8) / (self.high - self.low)

    def zoom_time(self, around, k):
        """Колесо с Ctrl: время крупнее или мельче вокруг этого места."""
        middle = self.start + (around - LEFT - EDGE) / self._width() * self.span
        old = self.span
        self.span = min(self.length, max(self.length / 200, old * k))
        self.start = min(max(0.0, middle - (middle - self.start) * self.span / old), self.length - self.span)

    def pan(self, start, low, high, shift_x, shift_y):
        """Средняя кнопка: окно едет за мышью — по времени и по значению (start, low, high — каким было в начале)."""
        h = max(1, self.height() - TOP - 8)
        self.start = min(max(0.0, start - shift_x / self._width() * self.span), self.length - self.span)
        dv = shift_y / h * (high - low)
        self.low = low + dv
        self.high = high + dv

    def point(self, n, part):
        return QPointF(self.x_of(self.keys[n][0]), self.y_of(parts(self.keys[n][1])[part]))

    def arm(self, n, part, side):
        """Конец ручки ключа: side −1 — слева, 1 — справа."""
        sx, sy = self._scale()
        slope = ac.slopes(self.keys, n)[0 if side < 0 else 1][part]
        way = QPointF(sx, -slope * sy)
        length = max(1e-6, (way.x() ** 2 + way.y() ** 2) ** .5)
        return self.point(n, part) + way * (side * ARM / length)
