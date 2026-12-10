"""Кривые выбранной дорожки, как Graph Editor в Blender: ключи и ручки тянутся мышью."""
from PyQt6.QtCore import QPointF, QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QColor, QPainter, QPainterPath, QPen
from PyQt6.QtWidgets import QMenu, QWidget

from ..core import anim_clip as ac
from ..kit import qt, tr

LEFT, EDGE, TOP, KEY, ARM = 54, 16, 22, 6, 46       # ARM — длина ручки в точках
COLORS = ("#e5626e", "#6fbf73", "#5c9ded")
MODES = (("", "flat"), ("auto", "auto"), ("linear", "linear"), ("step", "step"), ("free", "free"))


def parts(value):
    """Строка (выбор, файл) — ступенька без высоты: на графике ключи в одну линию."""
    return value if isinstance(value, list) else [0.0] if isinstance(value, str) else [value]


class CurveSpace(QWidget):
    """Где на виджете какое время и значение."""

    def __init__(self, edit):
        """edit — ClipEditing: он пишет в документ."""
        super().__init__()
        self.edit, self.target, self.length, self.time = edit, None, 1.0, 0.0
        self.low, self.high = -1.0, 1.0
        self.chosen, self.grab, self.view_fixed = None, None, False         # chosen — время ключа

    # --- показать ------------------------------------------------------------------------
    @property
    def keys(self):
        keys = self.edit.keys(self.target)
        return keys if self.target and self.target[0] != "Event" else []

    def show_track(self, target, length):
        if target != self.target:
            self.target, self.chosen, self.view_fixed = target, None, False
        self.length = max(.01, length)
        if self.chosen is not None and all(abs(k[0] - self.chosen) > 1e-4 for k in self.keys):
            self.chosen = None
        if not self.view_fixed and self.grab is None:
            self.fit()
        self.update()

    def show_time(self, time):
        self.time = time
        self.update()

    def fit(self):
        """Показать кривую целиком."""
        values = [v for k in self.keys for v in parts(k[1])]
        values += [v for n in range(len(self.keys) - 1) for s in range(9) for v in parts(ac.curve(self.keys, n, self._between(n, s / 8), self._smooth()))]
        low, high = min(values, default=-1.0), max(values, default=1.0)
        room = max((high - low) * .15, .1)
        self.low, self.high = low - room, high + room

    def _smooth(self):
        return self.edit.clip["smooth"] if self.edit.clip else True

    def _between(self, n, part):
        a, b = self.keys[n][0], self.keys[n + 1][0]
        return a + (b - a) * part

    # --- место <-> время и значение ---------------------------------------------------------
    def x_of(self, time):
        return LEFT + EDGE + time / self.length * max(1, self.width() - LEFT - 2 * EDGE)

    def time_at(self, x):
        return min(1.0, max(0.0, (x - LEFT - EDGE) / max(1, self.width() - LEFT - 2 * EDGE))) * self.length

    def y_of(self, value):
        return TOP + (self.high - value) / (self.high - self.low) * max(1, self.height() - TOP - 8)

    def value_at(self, y):
        return self.high - (y - TOP) / max(1, self.height() - TOP - 8) * (self.high - self.low)

    def _scale(self):
        """Точек на секунду и точек на единицу."""
        return max(1, self.width() - LEFT - 2 * EDGE) / self.length, max(1, self.height() - TOP - 8) / (self.high - self.low)

    def point(self, n, part):
        return QPointF(self.x_of(self.keys[n][0]), self.y_of(parts(self.keys[n][1])[part]))

    def arm(self, n, part, side):
        """Конец ручки ключа: side −1 — слева, 1 — справа."""
        sx, sy = self._scale()
        slope = ac.slopes(self.keys, n)[0 if side < 0 else 1][part]
        way = QPointF(sx, -slope * sy)
        length = max(1e-6, (way.x() ** 2 + way.y() ** 2) ** .5)
        return self.point(n, part) + way * (side * ARM / length)


class CurveView(CurveSpace):
    scrubbed = pyqtSignal(float)
    edited = pyqtSignal()

    def __init__(self, edit):
        super().__init__(edit)
        self.drags = 0
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.setMouseTracking(True)
        self.setMinimumHeight(140)

    def _find(self, at):
        """Что под мышью: ("arm", ключ, составляющая, сторона) или ("key", ключ, составляющая)."""
        for n, key in enumerate(self.keys):
            if self.chosen is not None and abs(key[0] - self.chosen) < 1e-4 and len(key) > 2 and isinstance(key[2], dict):
                for part in range(len(parts(key[1]))):
                    for side in (-1, 1):
                        if (self.arm(n, part, side) - at).manhattanLength() <= KEY + 5:
                            return "arm", n, part, side
        for n, key in enumerate(self.keys):
            for part in range(len(parts(key[1]))):
                if (self.point(n, part) - at).manhattanLength() <= KEY + 5:
                    return "key", n, part
        return None

    # --- мышь и клавиши -----------------------------------------------------------------------
    def mousePressEvent(self, e):
        self.setFocus()
        found = self._find(e.position())
        if e.button() == Qt.MouseButton.RightButton:
            if found:
                self.chosen = self.keys[found[1]][0]
                self.menu().exec(e.globalPosition().toPoint())
            return
        if e.button() == Qt.MouseButton.MiddleButton:
            self.grab, self.view_fixed = ("pan", e.position(), self.low, self.high), True
            return
        self.drags += 1
        self.grab = found or ("scrub",)
        if found:
            self.chosen = self.keys[found[1]][0]
            self.scrubbed.emit(self.chosen)
        else:
            self.chosen = None
            self.scrubbed.emit(self.time_at(e.position().x()))
        self.update()

    def mouseMoveEvent(self, e):
        if self.grab is None:
            found = self._find(e.position())
            self.setCursor(Qt.CursorShape.SizeAllCursor if found else Qt.CursorShape.ArrowCursor)
            return
        at = e.position()
        if self.grab[0] == "scrub":
            self.scrubbed.emit(self.time_at(at.x()))
        elif self.grab[0] == "pan":
            _pan, start, low, high = self.grab
            shift = (at.y() - start.y()) / max(1, self.height() - TOP - 8) * (high - low)
            self.low, self.high = low + shift, high + shift
        elif self.grab[0] == "key":
            self._drag_key(at, e.modifiers())
        else:
            self._drag_arm(at)
        self.update()

    def _drag_key(self, at, modifiers):
        _key, n, part = self.grab
        key, value = self.keys[n], self.value_at(at.y())
        low = self.keys[n - 1][0] + ac.SAME * 1.5 if n else 0.0
        high = self.keys[n + 1][0] - ac.SAME * 1.5 if n + 1 < len(self.keys) else self.length
        # Shift — только вверх-вниз, Ctrl — только вбок
        time = key[0] if modifiers & Qt.KeyboardModifier.ShiftModifier else min(high, max(low, self.time_at(at.x())))
        if modifiers & Qt.KeyboardModifier.ControlModifier:
            value = parts(key[1])[part]
        values = list(parts(key[1]))
        values[part] = round(value, 4)
        self.chosen = round(time, 4)
        self.edit.drag_key(self.target, key[0], self.chosen, values if isinstance(key[1], list) else values[0], ("curve", self.drags))
        self.scrubbed.emit(self.chosen)
        self.edited.emit()

    def _drag_arm(self, at):
        _arm, n, part, side = self.grab
        sx, sy = self._scale()
        way = at - self.point(n, part)
        if way.x() * side < 2:
            return
        slope = round(-way.y() / sy / (way.x() / sx), 4)
        key = self.keys[n]
        back, out = ac.slopes(self.keys, n)
        back, out = list(back), list(out)
        back[part] = out[part] = slope                          # ручки лежат на одной прямой: кривая без излома
        one = isinstance(key[1], list)
        self.edit.set_mode(self.target, key[0], {"in": back if one else back[0], "out": out if one else out[0]}, ("arm", self.drags))
        self.edited.emit()

    def mouseReleaseEvent(self, _e):
        self.grab = None
        if not self.view_fixed:
            self.fit()
        self.update()

    def mouseDoubleClickEvent(self, e):
        """Новый ключ на кривой."""
        if e.button() == Qt.MouseButton.LeftButton and self.keys and not self._find(e.position()):
            time = self.time_at(e.position().x())
            self.edit.set_value(self.target, time, ac.sample(self.edit.clip, *self.target, time))
            self.edited.emit()

    def wheelEvent(self, e):
        k, middle = 1.2 ** (-e.angleDelta().y() / 120), self.value_at(e.position().y())
        self.low, self.high, self.view_fixed = middle + (self.low - middle) * k, middle + (self.high - middle) * k, True
        self.update()

    def event(self, e):
        if e.type() == e.Type.ShortcutOverride and e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_F):
            e.accept()
            return True
        return super().event(e)

    def keyPressEvent(self, e):
        if e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_Backspace) and self.chosen is not None:
            time, self.chosen = self.chosen, None
            self.edit.drop_key(self.target, time)
            self.edited.emit()
        elif e.key() == Qt.Key.Key_F:
            self.view_fixed = False
            self.fit()
            self.update()
        else:
            super().keyPressEvent(e)

    def menu(self):
        menu, n = QMenu(self), next(n for n, k in enumerate(self.keys) if abs(k[0] - self.chosen) < 1e-4)
        now = self.keys[n][2] if len(self.keys[n]) > 2 else ""
        for mode, name in MODES:
            action = menu.addAction(str(tr(f"anim.curve_{name}")), lambda m=mode: self.set_mode(m))
            action.setCheckable(True)
            action.setChecked(mode == now or mode == "free" and isinstance(now, dict))
        return menu

    def set_mode(self, mode):
        n = next(n for n, k in enumerate(self.keys) if abs(k[0] - self.chosen) < 1e-4)
        if mode == "free":                                      # начинаем с того, что видно сейчас
            back, out = ac.slopes(self.keys, n)
            one = isinstance(self.keys[n][1], list)
            mode = {"in": back if one else back[0], "out": out if one else out[0]}
        self.edit.set_mode(self.target, self.chosen, mode)
        self.edited.emit()

    # --- рисование --------------------------------------------------------------------------------
    def paintEvent(self, _event):
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        p.fillRect(self.rect(), qt.theme_color("base"))
        if not self.keys:
            p.setPen(qt.theme_color("subtext"))
            return p.drawText(self.rect(), Qt.AlignmentFlag.AlignCenter, str(tr("anim.curve_none")))
        self._grid(p)
        for part in range(len(parts(self.keys[0][1]))):
            self._line(p, part, QColor(COLORS[part]) if len(parts(self.keys[0][1])) > 1 else qt.theme_color("accent"))
        x = self.x_of(self.time)
        p.setPen(QPen(qt.theme_color("accent"), 2))
        p.drawLine(QPointF(x, 0), QPointF(x, self.height()))

    def _grid(self, p):
        step = 10.0 ** -3
        while (self.high - self.low) / step > 6:
            step *= 2 if f"{step:e}"[0] in "15" else 2.5
        value = int(self.low / step) * step
        while value <= self.high:
            y = self.y_of(value)
            p.setPen(qt.theme_color("surface1"))
            p.drawLine(QPointF(LEFT, y), QPointF(self.width(), y))
            p.setPen(qt.theme_color("subtext"))
            p.drawText(QRectF(0, y - 10, LEFT - 8, 20), Qt.AlignmentFlag.AlignRight | Qt.AlignmentFlag.AlignVCenter, f"{value:.3g}")
            value += step

    def _line(self, p, part, color):
        keys, path = self.keys, QPainterPath(QPointF(self.x_of(0), self.y_of(parts(self.keys[0][1])[part])))
        path.lineTo(self.point(0, part))
        for n in range(len(keys) - 1):
            steps = max(8, int((self.x_of(keys[n + 1][0]) - self.x_of(keys[n][0])) / 5))
            if len(keys[n]) > 2 and (keys[n][2] == "step" or isinstance(keys[n][2], dict) and keys[n][2].get("step")):
                path.lineTo(QPointF(self.x_of(keys[n + 1][0]), self.y_of(parts(keys[n][1])[part])))
                path.lineTo(self.point(n + 1, part))
                continue
            for s in range(1, steps + 1):
                time = self._between(n, s / steps)
                path.lineTo(QPointF(self.x_of(time), self.y_of(parts(ac.curve(keys, n, time, self._smooth()))[part])))
        path.lineTo(QPointF(self.x_of(self.length), self.y_of(parts(keys[-1][1])[part])))
        p.setBrush(Qt.BrushStyle.NoBrush)
        p.setPen(QPen(color, 2))
        p.drawPath(path)
        for n, key in enumerate(keys):
            mine, at = self.chosen is not None and abs(key[0] - self.chosen) < 1e-4, self.point(n, part)
            if mine and len(key) > 2 and isinstance(key[2], dict):
                p.setPen(QPen(qt.theme_color("subtext"), 1))
                for side in (-1, 1):
                    end = self.arm(n, part, side)
                    p.drawLine(at, end)
                    p.drawEllipse(end, 4, 4)
            p.setPen(QPen(qt.theme_color("crust"), 1))
            p.setBrush(qt.theme_color("text") if mine else color)
            p.drawEllipse(at, KEY, KEY)
            p.setBrush(Qt.BrushStyle.NoBrush)
