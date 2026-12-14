"""Лента окна Timeline: шапки дорожек слева, линейка, клипы, ключи-ромбики, бегунок — где что лежит и что делает мышь.
Клип таскают за середину и растягивают за края; ромбики — по времени. Колесо с Ctrl — масштаб, без — прокрутка.
Правая кнопка — меню клипа, дорожки или пустого места. Как это нарисовано — timeline_paint.py."""
from PyQt6.QtCore import QPoint, QPointF, QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QPainter
from PyQt6.QtWidgets import QWidget

from ..core.anim.timeline_model import SPOTS
from ..core.anim import timeline_ops as ops
from .timeline_paint import KEY, TimelinePainter

RULER = 28                  # высота линейки
ROW = 34                    # высота дорожки
NAMES = 290                 # ширина шапок дорожек слева
GRIP = 6
SNAP = 8
BUTTON = 16                 # кнопки в шапке дорожки: «＋ клип», глаз, замок
BUTTONS = ("add", "muted", "locked")


class TimelineView(QWidget):
    """Лента Timeline — рисует сама (paintEvent), правок не делает: говорит сигналами, что сделали мышью,
    а записывает окно Timeline (panels/timeline/panel.py) в TimelineModel."""
    RULER, ROW, NAMES = RULER, ROW, NAMES         # те же числа — рисованию (TimelinePainter)
    scrubbed = pyqtSignal(float)
    picked = pyqtSignal(int, int)               # дорожка, точка (-1 — сама дорожка)
    track_flag = pyqtSignal(int, str)           # в шапке нажали глаз (muted) или замок (locked)
    menu_wanted = pyqtSignal(int, int, float, QPoint)     # правая кнопка: дорожка, точка, секунда, где показать меню
    add_track_wanted = pyqtSignal(QPoint)       # «＋» в углу: меню видов дорожек
    add_wanted = pyqtSignal(int, float)         # двойной щелчок по пустому месту дорожки
    remove_wanted = pyqtSignal(int, int)
    drag_started = pyqtSignal()                 # тянут: запомнить шаг отмены
    placed = pyqtSignal(int, int, object, object)       # дорожка, точка, начало, длина (None — не менялось)
    dropped = pyqtSignal()                      # отпустили

    def __init__(self):
        super().__init__()
        # точек на секунду, с какой секунды видно
        self.model = None
        self.time = 0.0
        self.scale = 80.0
        self.shift = 0.0
        self.chosen = (-1, -1)
        self.drag = None
        self.name_of = lambda _id: ""           # имя объекта сцены по id: даёт окно Timeline
        self.painter = TimelinePainter(self)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.setMouseTracking(True)
        self.setMinimumHeight(RULER + ROW * 3)

    def show_model(self, model):
        """Показать этот Timeline (TimelineModel); высота — по числу дорожек."""
        self.model = model
        self.setMinimumHeight(RULER + ROW * max(3, len(model.tracks) + 1))
        self.update()

    def show_time(self, time):
        """Поставить бегунок на эту секунду."""
        self.time = time
        self.update()

    # --- время и место -------------------------------------------------------------------------
    def x_of(self, time):
        """Секунда → x на ленте (слева место под имена дорожек NAMES)."""
        return NAMES + (time - self.shift) * self.scale

    def time_at(self, x):
        """x на ленте → секунда (не меньше нуля)."""
        return max(0.0, self.shift + (x - NAMES) / self.scale)

    def row_top(self, row):
        """Верх дорожки на ленте."""
        return RULER + ROW * row

    def button_box(self, row, which):
        """Где в шапке дорожки кнопка: add — «＋ клип», muted — глаз, locked — замок (справа налево: замок, глаз, плюс)."""
        right = NAMES - 10 - (len(BUTTONS) - 1 - BUTTONS.index(which)) * (BUTTON + 6)
        return QRectF(right - BUTTON, self.row_top(row) + (ROW - BUTTON) / 2, BUTTON, BUTTON)

    def bound_box(self, row):
        """Где в шапке дорожки поле с её объектом."""
        right = self.button_box(row, BUTTONS[0]).left() - 8
        return QRectF(right - 90, self.row_top(row) + 6, 90, ROW - 12)

    @staticmethod
    def add_track_box():
        """Кнопка «＋» в левом верхнем углу: добавить дорожку."""
        return QRectF(8, 3, RULER - 6, RULER - 6)

    @staticmethod
    def curve_of(item, side):
        """Кривая плавного перехода клипа (доля времени → вес 0…1): своя (blendInCurve, blendOutCurve) или плавная."""
        name = item.get(side) or "Auto"
        return lambda part: ops.blend_weight(name, part)

    def locked(self, row):
        """Дорожка под замком: её клипы не двигаются и не удаляются."""
        return 0 <= row < len(self.model.tracks) and bool(self.model.tracks[row].get("locked"))

    def row_at(self, y):
        """Номер дорожки под y или −1 (линейка, пусто под дорожками)."""
        row = int((y - RULER) // ROW)
        return row if y >= RULER and self.model and 0 <= row < len(self.model.tracks) else -1

    def snapped(self, time, skip):
        """Прилипнуть к бегунку и краям других клипов, если они ближе SNAP точек."""
        marks = [self.time, 0.0]
        for t, track in enumerate(self.model.tracks):
            for i, item in enumerate(self.model.spots(track)):
                if (t, i) != skip:
                    marks += [item.get("start", item.get("time", 0)), item.get("start", 0) + item.get("length", 0)]
        best = min(marks, key=lambda m: abs(m - time))
        return best if abs(best - time) * self.scale <= SNAP else round(time / .05) * .05

    @staticmethod
    def span(item):
        """Начало и конец точки дорожки: у клипа — start и start + length, у ключа и сигнала — одна секунда."""
        start = item.get("start", item.get("time", 0))
        return start, start + item.get("length", 0)

    def hit(self, pos):
        """Что под мышью: (дорожка, точка, часть) — часть: body, left, right; точки нет — -1."""
        row = self.row_at(pos.y())
        if row < 0 or pos.x() < NAMES:
            return row, -1, ""
        track = self.model.tracks[row]
        for i, item in reversed(list(enumerate(self.model.spots(track)))):
            start, end = self.span(item)
            a = self.x_of(start)
            b = self.x_of(end)
            if track["type"] in SPOTS:
                if abs(pos.x() - a) <= KEY + 3:
                    return row, i, "body"
            elif a - GRIP <= pos.x() <= b + GRIP:
                return row, i, "left" if pos.x() <= a + GRIP else "right" if pos.x() >= b - GRIP else "body"
        return row, -1, ""

    # --- мышь и клавиши ------------------------------------------------------------------------
    def mousePressEvent(self, e):
        """Нажали: на линейке — перемотка, на клипе — выбрать и начать тянуть (за край — растягивать)."""
        if e.button() != Qt.MouseButton.LeftButton or not self.model:
            return
        pos = e.position()
        if pos.y() < RULER and pos.x() >= NAMES:
            self.drag = ("time",)
            self.scrubbed.emit(self.time_at(pos.x()))
            return
        if pos.y() < RULER:
            if self.add_track_box().contains(pos):
                self.add_track_wanted.emit(self.mapToGlobal(self.add_track_box().bottomLeft().toPoint()))
            return
        row, item, part = self.hit(pos)
        if row >= 0 and pos.x() < NAMES and self._header_button(row, pos):
            return
        self.chosen = (row, item)
        if row >= 0:
            self.picked.emit(row, item)
        if item >= 0 and not self.locked(row):
            start, end = self.span(self.model.spots(self.model.tracks[row])[item])
            self.drag = (part, row, item, self.time_at(pos.x()) - start, start, end)
            self.drag_started.emit()
        self.update()

    def _header_button(self, row, pos):
        """Нажали кнопку в шапке дорожки: True — да (выбор дорожки при этом не меняется)."""
        which = next((b for b in BUTTONS if self.button_box(row, b).adjusted(-3, -3, 3, 3).contains(pos)), None)
        if which == "add":
            if not self.locked(row):
                self.add_wanted.emit(row, self.snapped(self.time, (-1, -1)))        # новый клип — на бегунке
        elif which:
            self.track_flag.emit(row, which)
        return which is not None

    def contextMenuEvent(self, e):
        """Правая кнопка: выбрать то, что под мышью, и попросить окно показать меню (клипа, дорожки или пустого места)."""
        if not self.model:
            return
        pos = QPointF(e.pos())
        row, item, _part = self.hit(pos)
        self.chosen = (row, item)
        if row >= 0:
            self.picked.emit(row, item)
        self.update()
        self.menu_wanted.emit(row, item, self.snapped(self.time_at(pos.x()), (-1, -1)), e.globalPos())

    def mouseMoveEvent(self, e):
        """Без кнопки — курсор «⇔» над краем клипа; с кнопкой — тянуть то, что начали."""
        pos = e.position()
        if not e.buttons() & Qt.MouseButton.LeftButton or not self.drag:
            part = self.hit(pos)[2] if self.model else ""
            self.setCursor(Qt.CursorShape.SizeHorCursor if part in ("left", "right") else Qt.CursorShape.ArrowCursor)
            return
        if self.drag[0] == "time":
            self.scrubbed.emit(self.time_at(pos.x()))
            return
        part, row, item, grab, start, end = self.drag
        at = self.time_at(pos.x())
        if part == "body":
            self.placed.emit(row, item, self.snapped(at - grab, (row, item)), None)
        elif part == "left":
            begin = min(self.snapped(at, (row, item)), end - .05)
            self.placed.emit(row, item, begin, end - begin)
        else:
            self.placed.emit(row, item, None, max(.05, self.snapped(at, (row, item)) - start))
        self.update()

    def mouseReleaseEvent(self, _e):
        """Отпустили: закончили тянуть клип — сигнал dropped (окно запишет шаг отмены)."""
        if self.drag and self.drag[0] != "time":
            self.dropped.emit()
        self.drag = None

    def mouseDoubleClickEvent(self, e):
        """Двойной щелчок по пустому месту дорожки — новый клип, ключ или сигнал в эту секунду."""
        row, item, _part = self.hit(e.position())
        if row >= 0 and item < 0 and e.position().x() >= NAMES and not self.locked(row):
            self.add_wanted.emit(row, self.snapped(self.time_at(e.position().x()), (-1, -1)))

    def wheelEvent(self, e):
        """Колесо — прокрутка по времени, с Ctrl — масштаб вокруг курсора."""
        steps = e.angleDelta().y() / 120
        if e.modifiers() & Qt.KeyboardModifier.ControlModifier:
            anchor = self.time_at(e.position().x())
            self.scale = min(2000.0, max(5.0, self.scale * 1.2 ** steps))
            self.shift = max(0.0, anchor - (e.position().x() - NAMES) / self.scale)
        else:
            self.shift = max(0.0, self.shift - steps * 60 / self.scale)
        self.update()

    def keyPressEvent(self, e):
        """Delete — удалить выбранный клип."""
        if e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_Backspace) and self.chosen[0] >= 0 and not self.locked(self.chosen[0]):
            self.remove_wanted.emit(*self.chosen)
            self.chosen = (-1, -1)
        else:
            super().keyPressEvent(e)

    def event(self, e):
        """Delete здесь удаляет клип, а не объект сцены: забираем клавишу раньше меню редактора."""
        # Delete удаляет клип, а не объект сцены
        if e.type() == e.Type.ShortcutOverride and e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_Backspace):
            e.accept()
            return True
        return super().event(e)

    # --- рисование -----------------------------------------------------------------------------
    def paintEvent(self, _event):
        """Нарисовать ленту: как — знает TimelinePainter."""
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        self.painter.paint(p)
