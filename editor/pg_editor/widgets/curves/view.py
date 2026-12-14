"""Кривые выбранной дорожки, как Graph Editor в Blender (её 10.12: «анимация не готова»).

Мышь: ключ — выделить и тянуть (Shift — добавить к выделенным; тянутся все выделенные; Shift при переносе — только
вверх-вниз, Ctrl — только вбок); пустое место — бегунок времени, а потянула — рамка выделения; усик — наклон;
средняя кнопка — двигать вид; колесо — масштаб значений, Ctrl+колесо — времени; двойной щелчок — новый ключ.
Клавиши: Delete — удалить выделенные, F или Home — показать всё, A — выделить все ключи.
Подписи X Y Z справа сверху — показать и спрятать составляющую."""
from PyQt6.QtCore import QRectF, Qt, pyqtSignal
from PyQt6.QtWidgets import QMenu

from ...core.anim import anim_clip as ac
from ...kit import tr
from .move import GroupMove
from .painter import CurvePainter, channel_boxes
from .space import KEY, CurveSpace

MODES = (("", "flat"), ("auto", "auto"), ("linear", "linear"), ("step", "step"), ("free", "free"))
BOX_FROM = 4                    # столько точек надо потянуть по пустому месту, чтобы пошла рамка, а не бегунок


class CurveView(CurveSpace):
    scrubbed = pyqtSignal(float)
    edited = pyqtSignal()

    def __init__(self, edit):
        super().__init__(edit)
        self.drags, self.box, self.painter = 0, None, CurvePainter(self)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.setMouseTracking(True)
        self.setMinimumHeight(140)

    def _find(self, at):
        """Что под мышью: ("arm", ключ, составляющая, сторона) или ("key", ключ, составляющая)."""
        shown = self.visible()
        for n, key in enumerate(self.keys):
            if self.chosen is not None and abs(key[0] - self.chosen) < 1e-4 and len(key) > 2 and isinstance(key[2], dict):
                for part in shown:
                    for side in (-1, 1):
                        if (self.arm(n, part, side) - at).manhattanLength() <= KEY + 5:
                            return "arm", n, part, side
        for n, _key in enumerate(self.keys):
            for part in shown:
                if (self.point(n, part) - at).manhattanLength() <= KEY + 5:
                    return "key", n, part
        return None

    # --- мышь ----------------------------------------------------------------------------------------
    def mousePressEvent(self, e):
        self.setFocus()
        at = e.position()
        found = self._find(e.position())
        if e.button() == Qt.MouseButton.LeftButton and self._channel(at):
            return
        if e.button() == Qt.MouseButton.RightButton:
            if found:
                self.chosen = self.keys[found[1]][0]
                self.menu().exec(e.globalPosition().toPoint())
            return
        if e.button() == Qt.MouseButton.MiddleButton:
            self.held = ("pan", at, self.start, self.low, self.high)
            self.view_fixed = True
            return
        self.drags += 1
        shift = bool(e.modifiers() & Qt.KeyboardModifier.ShiftModifier)
        if found and found[0] == "key":
            self._press_key(found, at, shift)
        elif found:
            self.held = found
        else:
            if not shift:
                self.selection.clear()
            self.chosen, self.held = None, ("scrub", at)
            self.scrubbed.emit(self.time_at(at.x()))
        self.update()

    def _press_key(self, found, at, shift):
        time = self.keys[found[1]][0]
        if shift:
            self.selection.toggle(time, found[2])
        elif not self.selection.has(time, found[2]):
            self.selection.only(time, found[2])
        self.chosen = time
        self.held = ("keys", at, GroupMove(self, ("curve", self.drags)), round(time, 4)) if self.selection.points else None
        self.scrubbed.emit(time)

    def _channel(self, at):
        """Щелчок по подписи X, Y или Z: спрятать или показать составляющую."""
        for part, rect in channel_boxes(self):
            if rect.contains(at):
                self.hidden ^= {part}
                self.update()
                return True
        return False

    def mouseMoveEvent(self, e):
        if self.held is None:
            self.setCursor(Qt.CursorShape.SizeAllCursor if self._find(e.position()) else Qt.CursorShape.ArrowCursor)
            return
        at = e.position()
        kind = self.held[0]
        if kind == "scrub":
            self._scrub_or_box(at)
        elif kind == "box":
            self.box = QRectF(self.held[1], at).normalized()
        elif kind == "pan":
            _pan, start, time, low, high = self.held
            self.pan(time, low, high, at.x() - start.x(), at.y() - start.y())
        elif kind == "keys":
            self._move_keys(at, e.modifiers())
        else:
            self._drag_arm(at)
        self.update()

    def _scrub_or_box(self, at):
        start = self.held[1]
        if (at - start).manhattanLength() > BOX_FROM and start.y() > 22:      # потянула по пустому месту — рамка
            self.held = ("box", start)
            self.box = QRectF(start, at).normalized()
        else:
            self.scrubbed.emit(self.time_at(at.x()))

    def _move_keys(self, at, modifiers):
        _keys, start, move, grabbed = self.held
        # Shift — только вверх-вниз, Ctrl — только вбок
        dt = 0.0 if modifiers & Qt.KeyboardModifier.ShiftModifier else self.time_at(at.x()) - self.time_at(start.x())
        dv = 0.0 if modifiers & Qt.KeyboardModifier.ControlModifier else self.value_at(at.y()) - self.value_at(start.y())
        move.to(dt, dv)
        self.chosen = move.now.get(grabbed, self.chosen)        # усики и меню — у ключа под мышью, где он теперь
        self.scrubbed.emit(self.chosen)
        self.edited.emit()

    def _drag_arm(self, at):
        _arm, n, part, side = self.held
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

    def mouseReleaseEvent(self, e):
        if self.held and self.held[0] == "keys":
            self.selection.moved(self.held[2].now)
        elif self.held and self.held[0] == "box" and self.box is not None:
            self._select_box(bool(e.modifiers() & Qt.KeyboardModifier.ShiftModifier))
        self.held = None
        self.box = None
        if not self.view_fixed:
            self.fit()
        self.update()

    def _select_box(self, add):
        if not add:
            self.selection.clear()
        for n, key in enumerate(self.keys):
            for part in self.visible():
                if self.box.contains(self.point(n, part)):
                    self.selection.add(key[0], part)
        times = self.selection.times()
        self.chosen = times[0] if len(times) == 1 else None

    def mouseDoubleClickEvent(self, e):
        """Новый ключ на кривой."""
        if e.button() == Qt.MouseButton.LeftButton and self.keys and not self._find(e.position()):
            time = self.time_at(e.position().x())
            self.edit.set_value(self.target, time, ac.sample(self.edit.clip, *self.target, time))
            self.edited.emit()

    def wheelEvent(self, e):
        k = 1.2 ** (-e.angleDelta().y() / 120)
        if e.modifiers() & Qt.KeyboardModifier.ControlModifier:
            self.zoom_time(e.position().x(), k)
        else:
            middle = self.value_at(e.position().y())
            self.low, self.high = middle + (self.low - middle) * k, middle + (self.high - middle) * k
        self.view_fixed = True
        self.update()

    # --- клавиши --------------------------------------------------------------------------------------
    def event(self, e):
        if e.type() == e.Type.ShortcutOverride and e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_F, Qt.Key.Key_Home, Qt.Key.Key_A):
            e.accept()
            return True
        return super().event(e)

    def keyPressEvent(self, e):
        if e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_Backspace):
            self._drop_chosen()
        elif e.key() in (Qt.Key.Key_F, Qt.Key.Key_Home):
            self.view_fixed = False
            self.fit()
            self.update()
        elif e.key() == Qt.Key.Key_A:
            for key in self.keys:
                for part in self.visible():
                    self.selection.add(key[0], part)
            self.update()
        else:
            super().keyPressEvent(e)

    def _drop_chosen(self):
        """Удалить выделенные ключи; ничего не выделено — тот, с которым работают."""
        times = self.selection.times() or ([self.chosen] if self.chosen is not None else [])
        for time in times:
            self.edit.drop_key(self.target, time)
        self.selection.clear()
        self.chosen = None
        if times:
            self.edited.emit()

    # --- меню ключа -----------------------------------------------------------------------------------
    def menu(self):
        menu, n = QMenu(self), next(n for n, k in enumerate(self.keys) if abs(k[0] - self.chosen) < 1e-4)
        now = self.keys[n][2] if len(self.keys[n]) > 2 else ""
        for mode, name in MODES:
            action = menu.addAction(str(tr(f"anim.curve_{name}")), lambda m=mode: self.set_mode(m))
            action.setCheckable(True)
            action.setChecked(mode == now or mode == "free" and isinstance(now, dict))
        return menu

    def set_mode(self, mode):
        """Вид кривой — у всех выделенных ключей (или у того, с которым работают)."""
        times = self.selection.times() or [self.chosen]
        for time in times:
            n = next(n for n, k in enumerate(self.keys) if abs(k[0] - time) < 1e-4)
            value = mode
            if mode == "free":                                  # начинаем с того, что видно сейчас
                back, out = ac.slopes(self.keys, n)
                one = isinstance(self.keys[n][1], list)
                value = {"in": back if one else back[0], "out": out if one else out[0]}
            self.edit.set_mode(self.target, time, value, ("mode", self.drags))
        self.edited.emit()

    def paintEvent(self, _event):
        self.painter.paint(self.box)
