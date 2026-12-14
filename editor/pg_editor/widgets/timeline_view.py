"""Лента окна Timeline: дорожки слева, линейка, клипы-плашки, ключи-ромбики, сигналы-флажки, бегунок.
Клип таскают за середину и растягивают за края; ромбики и флажки — по времени. Колесо с Ctrl — масштаб, без — прокрутка."""
from PyQt6.QtCore import QPointF, QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QColor, QPainter, QPen, QPolygonF
from PyQt6.QtWidgets import QWidget

from ..core.anim.timeline_model import COLORS, SPOTS
from ..kit import qt

RULER = 26
ROW = 30
NAMES = 170
GRIP = 6
KEY = 6
SNAP = 8
STEPS = (.05, .1, .25, .5, 1, 2, 5, 10, 30, 60)


class TimelineView(QWidget):
    """Лента Timeline — рисует сама (paintEvent), правок не делает: говорит сигналами, что сделали мышью,
    а записывает окно Timeline (panels/timeline/panel.py) в TimelineModel."""
    scrubbed = pyqtSignal(float)
    picked = pyqtSignal(int, int)               # дорожка, точка (-1 — сама дорожка)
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
        row, item, part = self.hit(pos)
        self.chosen = (row, item)
        if row >= 0:
            self.picked.emit(row, item)
        if item >= 0:
            start, end = self.span(self.model.spots(self.model.tracks[row])[item])
            self.drag = (part, row, item, self.time_at(pos.x()) - start, start, end)
            self.drag_started.emit()
        self.update()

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
        if row >= 0 and item < 0 and e.position().x() >= NAMES:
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
        if e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_Backspace) and self.chosen[0] >= 0:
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
        """Нарисовать: фон, линейку, дорожки с клипами, бегунок."""
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        p.fillRect(self.rect(), qt.theme_color("base"))
        p.fillRect(0, 0, self.width(), RULER, qt.theme_color("mantle"))
        if not self.model:
            return
        self._ruler(p)
        for row, track in enumerate(self.model.tracks):
            self._track(p, row, track)
        p.fillRect(QRectF(0, 0, NAMES, RULER), qt.theme_color("mantle"))
        x = self.x_of(self.time)
        if x >= NAMES:
            p.setPen(QPen(qt.theme_color("accent"), 2))
            p.drawLine(QPointF(x, 0), QPointF(x, self.height()))
            p.setBrush(qt.theme_color("accent"))
            p.drawPolygon(QPolygonF([QPointF(x - 6, 0), QPointF(x + 6, 0), QPointF(x, 9)]))

    def _ruler(self, p):
        """Линейка секунд: шаг меток подбирается под масштаб (не чаще 60 точек экрана)."""
        step = next((s for s in STEPS if s * self.scale >= 60), STEPS[-1])
        n = int(self.shift / step)
        while (x := self.x_of(n * step)) < self.width():
            if x >= NAMES:
                p.setPen(qt.theme_color("surface1"))
                p.drawLine(QPointF(x, RULER - 7), QPointF(x, self.height()))
                p.setPen(qt.theme_color("subtext"))
                p.drawText(QRectF(x - 30, 2, 60, RULER - 10), Qt.AlignmentFlag.AlignCenter, f"{n * step:g}")
            n += 1
        end = self.x_of(self.model.length)
        if NAMES <= end < self.width():
            p.setPen(QPen(qt.theme_color("red"), 1, Qt.PenStyle.DashLine))
            p.drawLine(QPointF(end, RULER), QPointF(end, self.height()))

    def _track(self, p, row, track):
        """Одна дорожка: полоса, имя слева цветом её вида, все её точки."""
        top = RULER + ROW * row
        color = QColor(COLORS.get(track["type"], "#888888"))
        if row == self.chosen[0]:
            p.fillRect(QRectF(0, top, self.width(), ROW), qt.theme_color("surface0"))
        p.setPen(qt.theme_color("crust"))
        p.drawLine(0, int(top + ROW), self.width(), int(top + ROW))
        p.fillRect(QRectF(0, top + 4, 4, ROW - 8), color)
        p.setPen(qt.theme_color("subtext" if track.get("muted") else "text"))
        p.drawText(QRectF(10, top, NAMES - 14, ROW), Qt.AlignmentFlag.AlignVCenter, track.get("name") or track["type"])
        p.setClipRect(QRectF(NAMES, top, self.width() - NAMES, ROW))
        for i, item in enumerate(self.model.spots(track)):
            self._item(p, top, track, item, color, (row, i) == self.chosen)
        p.setClipping(False)

    def _item(self, p, top, track, item, color, chosen):
        """Одна точка дорожки: клип — плашка с именем, ключ — ромбик, сигнал — флажок."""
        start, end = self.span(item)
        a = self.x_of(start)
        b = self.x_of(end)
        mid = top + ROW / 2
        if track["type"] in SPOTS:
            p.setPen(QPen(qt.theme_color("text"), 1.5) if chosen else Qt.PenStyle.NoPen)
            p.setBrush(color)
            p.drawPolygon(QPolygonF([QPointF(a, mid - KEY), QPointF(a + KEY, mid), QPointF(a, mid + KEY), QPointF(a - KEY, mid)]))
            return
        box = QRectF(a, top + 3, max(4.0, b - a), ROW - 6)
        fill = QColor(color)
        fill.setAlpha(150 if track.get("muted") else 220)
        p.setPen(QPen(qt.theme_color("text"), 2) if chosen else QPen(fill.darker(160), 1))
        p.setBrush(fill)
        p.drawRoundedRect(box, 4, 4)
        for side, size in (("blendIn", item.get("blendIn", 0)), ("blendOut", item.get("blendOut", 0))):
            if size > 0:
                w = min(box.width(), size * self.scale)
                edge = box.left() if side == "blendIn" else box.right()
                tip = edge + w if side == "blendIn" else edge - w
                p.setPen(QPen(fill.darker(200), 1))
                p.drawLine(QPointF(edge, box.bottom()), QPointF(tip, box.top()))
        p.setPen(QColor("#1d1a24"))
        p.drawText(box.adjusted(6, 0, -4, 0), Qt.AlignmentFlag.AlignVCenter, self.label(track, item))

    @staticmethod
    def label(track, item):
        """Подпись на клипе: имя анимации, звука, текст или событие; нет — вид дорожки."""
        name = item.get("clip") or item.get("sound") or item.get("text") or item.get("event") or ""
        return name.rsplit("/", 1)[-1] or track["type"]
