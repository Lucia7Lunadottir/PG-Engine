"""Лента времени: линейка, дорожки с ключами-ромбиками, бегунок."""
from PyQt6.QtCore import QPointF, QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QPainter, QPen, QPolygonF
from PyQt6.QtWidgets import QWidget

from ..kit import qt

RULER = 26
ROW = 24
NAMES = 150
EDGE = 14
KEY = 6
STEPS = (.05, .1, .25, .5, 1, 2, 5, 10, 30, 60)


class Timeline(QWidget):
    """Лента окна «Анимация» (клип одной модели): дорожки свойств и костей, ключи-ромбики, бегунок.
    Сама ничего не пишет — сигналами говорит, куда перемотали, какой ключ сдвинули или удалили."""
    scrubbed = pyqtSignal(float)
    key_moved = pyqtSignal(int, float, float)       # дорожка, откуда, куда
    key_removed = pyqtSignal(int, float)
    row_picked = pyqtSignal(int)

    def __init__(self):
        super().__init__()
        # rows: [(название, [время ключей])]
        self.rows = []
        self.length = 1.0
        self.time = 0.0
        # (дорожка, время ключа); куда его тянут
        self.chosen = None
        self.drag = None
        self.row = -1
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.setMinimumHeight(RULER + ROW * 2)

    def show_clip(self, rows, length):
        """Показать дорожки клипа: rows — [(название, [время ключей])], length — длина клипа в секундах."""
        self.rows = rows
        self.length = max(.01, length)
        if self.chosen and (self.chosen[0] >= len(rows) or self.chosen[1] not in rows[self.chosen[0]][1]):
            self.chosen = None
        self.setMinimumHeight(RULER + ROW * max(2, len(rows)))
        self.update()

    def show_time(self, time):
        """Поставить бегунок на эту секунду."""
        self.time = time
        self.update()

    # --- время и место ------------------------------------------------------------
    def x_of(self, time):
        """Секунда → x на ленте (слева место под названия NAMES)."""
        return NAMES + EDGE + time / self.length * (self.width() - NAMES - 2 * EDGE)

    def time_at(self, x):
        """x на ленте → секунда (в пределах клипа)."""
        part = (x - NAMES - EDGE) / max(1, self.width() - NAMES - 2 * EDGE)
        return min(1.0, max(0.0, part)) * self.length

    def y_of(self, row):
        """Середина дорожки номер row по высоте."""
        return RULER + ROW * row + ROW / 2

    def key_at(self, pos):
        """Ключ под точкой: (дорожка, время) или None."""
        for row, (_name, keys) in enumerate(self.rows):
            for time in keys:
                if abs(pos.x() - self.x_of(time)) <= KEY + 3 and abs(pos.y() - self.y_of(row)) <= ROW / 2:
                    return row, time
        return None

    # --- мышь и клавиши -------------------------------------------------------------
    def mousePressEvent(self, e):
        """Нажали: дорожка становится выбранной; на ключе — выбрать его и перемотать к нему, иначе — перемотать сюда."""
        if e.button() != Qt.MouseButton.LeftButton:
            return
        row = int((e.position().y() - RULER) // ROW)
        if 0 <= row < len(self.rows) and e.position().y() >= RULER:
            self.row = row
            self.row_picked.emit(row)
        self.chosen = self.key_at(e.position())
        if self.chosen:
            self.scrubbed.emit(self.chosen[1])
        elif e.position().x() > NAMES:
            self.scrubbed.emit(self.time_at(e.position().x()))
        self.update()

    def mouseMoveEvent(self, e):
        """Тянут: выбранный ключ — по времени, иначе — бегунок."""
        if not e.buttons() & Qt.MouseButton.LeftButton:
            return
        if self.chosen:
            self.drag = self.time_at(e.position().x())
            self.update()
        else:
            self.scrubbed.emit(self.time_at(e.position().x()))

    def mouseReleaseEvent(self, _e):
        """Отпустили ключ на новом месте — сигнал key_moved (окно запишет, с Ctrl+Z)."""
        if self.chosen and self.drag is not None:
            row, old = self.chosen
            new, self.drag, self.chosen = round(self.drag, 3), None, None
            self.key_moved.emit(row, old, new)
        self.drag = None
        self.update()

    def keyPressEvent(self, e):
        """Delete — удалить выбранный ключ (сигнал key_removed)."""
        if e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_Backspace) and self.chosen:
            (row, time), self.chosen = self.chosen, None
            self.key_removed.emit(row, time)
        else:
            super().keyPressEvent(e)

    def event(self, e):
        """Delete здесь удаляет ключ, а не объект сцены: забираем клавишу раньше меню."""
        # Delete удаляет ключ, а не объект сцены
        if e.type() == e.Type.ShortcutOverride and e.key() == Qt.Key.Key_Delete:
            e.accept()
            return True
        return super().event(e)

    # --- рисование ----------------------------------------------------------------------
    def paintEvent(self, _event):
        """Нарисовать фон, линейку, дорожки с ключами и бегунок."""
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        p.fillRect(self.rect(), qt.theme_color("base"))
        p.fillRect(0, 0, self.width(), RULER, qt.theme_color("mantle"))
        self._ruler(p)
        for row, (name, keys) in enumerate(self.rows):
            self._track(p, row, name, keys)
        x = self.x_of(self.time)
        p.setPen(QPen(qt.theme_color("accent"), 2))
        p.drawLine(QPointF(x, 0), QPointF(x, self.height()))
        p.setBrush(qt.theme_color("accent"))
        p.drawPolygon(QPolygonF([QPointF(x - 6, 0), QPointF(x + 6, 0), QPointF(x, 9)]))

    def _ruler(self, p):
        """Линейка секунд: шаг меток под длину клипа и ширину окна."""
        room = max(1, self.width() - NAMES - 2 * EDGE)
        step = next((s for s in STEPS if s / self.length * room >= 60), STEPS[-1])
        for n in range(int(self.length / step + 1e-6) + 1):
            x = self.x_of(n * step)
            p.setPen(qt.theme_color("surface1"))
            p.drawLine(QPointF(x, RULER - 7), QPointF(x, self.height()))
            p.setPen(qt.theme_color("subtext"))
            p.drawText(QRectF(x - 30, 2, 60, RULER - 10), Qt.AlignmentFlag.AlignCenter, f"{n * step:g}")

    def _track(self, p, row, name, keys):
        """Одна дорожка: название слева и её ключи; выбранная дорожка подсвечена."""
        top = RULER + ROW * row
        if row == self.row:
            p.fillRect(QRectF(0, top, self.width(), ROW), qt.theme_color("surface0"))
        p.setPen(qt.theme_color("crust"))
        p.drawLine(0, top + ROW, self.width(), top + ROW)
        p.setPen(qt.theme_color("text"))
        p.drawText(QRectF(8, top, NAMES - 12, ROW), Qt.AlignmentFlag.AlignVCenter, name)
        for time in keys:
            mine = self.chosen == (row, time)
            x = self.x_of(self.drag if mine and self.drag is not None else time)
            y = self.y_of(row)
            p.setPen(Qt.PenStyle.NoPen)
            p.setBrush(qt.theme_color("accent" if mine else "subtext"))
            p.drawPolygon(QPolygonF([QPointF(x, y - KEY), QPointF(x + KEY, y), QPointF(x, y + KEY), QPointF(x - KEY, y)]))
