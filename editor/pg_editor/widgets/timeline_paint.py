"""Как лента Timeline выглядит: шапки дорожек слева (цветная полоса, значок, имя, объект, кнопки), линейка, клипы,
плавные переходы (Blend) клиньями с кривой, ключи-ромбики, бегунок. Только рисование: где что лежит — у TimelineView."""
from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QColor, QPainterPath, QPen, QPolygonF

from ..core.anim import timeline_ops as ops
from ..core.anim.timeline_model import COLORS, SPOTS
from ..kit import qt
from .icons import picture

# значок вида дорожки (widgets/icons/*.svg)
ICONS = {"Animation": "animation", "Audio": "audio", "Text": "list", "Tween": "move", "Property": "key", "Particles": "sparkle",
         "Vfx": "sparkle", "Activation": "target", "Signal": "flag", "Timeline": "play"}
STEPS = (.05, .1, .25, .5, 1, 2, 5, 10, 30, 60)
KEY = 6
CURVE_POINTS = 12           # из скольких отрезков рисуется кривая перехода


def smooth(x):
    """Кривая перехода по умолчанию — как у движка (TimelineMath.Smooth): плавно в начале и в конце."""
    x = min(1.0, max(0.0, x))
    return x * x * (3 - 2 * x)


def clip_label(track, item):
    """Подпись на клипе: имя анимации, звука, вложенного Timeline, текст или событие; нет — вид дорожки."""
    name = item.get("clip") or item.get("sound") or item.get("timeline") or item.get("text") or item.get("event") or ""
    return name.rsplit("/", 1)[-1] or track["type"]


class TimelinePainter:
    """Рисует ленту для TimelineView. view даёт места: x_of(секунда), row_top(дорожка), места кнопок шапки."""

    def __init__(self, view):
        self.view = view
        self.icons = {}

    def icon(self, name, role="subtext"):
        """Значок в цвете темы; рисуется один раз на цвет."""
        key = (name, role, qt.theme_color(role).name())
        if key not in self.icons:
            self.icons[key] = picture(name, role)
        return self.icons[key]

    def paint(self, p):
        v = self.view
        p.fillRect(v.rect(), qt.theme_color("base"))
        if not v.model:
            p.fillRect(0, 0, v.width(), v.RULER, qt.theme_color("mantle"))
            return
        for row, track in enumerate(v.model.tracks):
            self.lane(p, row, track)
        self.after_end(p)
        self.ruler(p)
        p.fillRect(QRectF(0, v.RULER, v.NAMES, v.height() - v.RULER), qt.theme_color("mantle"))
        for row, track in enumerate(v.model.tracks):
            self.header(p, row, track)
        self.corner(p)
        self.playhead(p)

    # --- линейка и бегунок -----------------------------------------------------------------------
    def ruler(self, p):
        """Линейка секунд: крупные метки с числом (не чаще 70 точек экрана) и четыре мелких между ними."""
        v = self.view
        p.fillRect(QRectF(0, 0, v.width(), v.RULER), qt.theme_color("mantle"))
        step = next((s for s in STEPS if s * v.scale >= 70), STEPS[-1])
        n = int(v.shift / step)
        while (x := v.x_of(n * step)) < v.width():
            for part in range(5):
                at = x + part * step * v.scale / 5
                if at >= v.NAMES:
                    p.setPen(qt.theme_color("surface2" if part == 0 else "surface1"))
                    p.drawLine(QPointF(at, v.RULER - (9 if part == 0 else 4)), QPointF(at, v.RULER))
            if x >= v.NAMES:
                p.setPen(qt.theme_color("subtext"))
                p.drawText(QRectF(x + 4, 2, 70, v.RULER - 10), Qt.AlignmentFlag.AlignLeft | Qt.AlignmentFlag.AlignVCenter, f"{n * step:g}")
            n += 1

    def after_end(self, p):
        """За концом Timeline лента темнее: видно, где он кончается."""
        v = self.view
        end = max(v.NAMES, v.x_of(v.model.length))
        if end < v.width():
            shade = QColor(qt.theme_color("crust"))
            shade.setAlpha(120)
            p.fillRect(QRectF(end, v.RULER, v.width() - end, v.height() - v.RULER), shade)
            p.setPen(QPen(qt.theme_color("surface2"), 1))
            p.drawLine(QPointF(end, v.RULER), QPointF(end, v.height()))

    def playhead(self, p):
        v = self.view
        x = v.x_of(v.time)
        if x < v.NAMES:
            return
        color = qt.theme_color("text")
        p.setPen(QPen(color, 1.5))
        p.drawLine(QPointF(x, 0), QPointF(x, v.height()))
        p.setPen(Qt.PenStyle.NoPen)
        p.setBrush(color)
        p.drawPolygon(QPolygonF([QPointF(x - 6, 0), QPointF(x + 6, 0), QPointF(x + 6, 6), QPointF(x, 13), QPointF(x - 6, 6)]))

    def corner(self, p):
        """Левый верхний угол: «＋» — добавить дорожку."""
        v = self.view
        p.fillRect(QRectF(0, 0, v.NAMES, v.RULER), qt.theme_color("mantle"))
        box = v.add_track_box()
        p.setPen(Qt.PenStyle.NoPen)
        p.setBrush(qt.theme_color("surface0"))
        p.drawRoundedRect(box, 4, 4)
        self.icon("plus", "text").paint(p, box.adjusted(4, 4, -4, -4).toRect())

    # --- дорожка ---------------------------------------------------------------------------------
    def header(self, p, row, track):
        """Шапка дорожки: полоса цвета вида, значок, имя, объект дорожки и кнопки «＋ клип», «выключить», «замок»."""
        v = self.view
        top = v.row_top(row)
        indent = 14 if track.get("override") else 0         # Override — под своей дорожкой Animation, с отступом
        box = QRectF(4 + indent, top + 2, v.NAMES - 8 - indent, v.ROW - 4)
        chosen = row == v.chosen[0]
        p.setPen(QPen(qt.theme_color("accent"), 1.5) if chosen and v.chosen[1] < 0 else Qt.PenStyle.NoPen)
        p.setBrush(qt.theme_color("surface1" if chosen else "surface0"))
        p.drawRoundedRect(box, 5, 5)
        color = QColor(COLORS.get(track["type"], "#888888"))
        p.setPen(Qt.PenStyle.NoPen)
        p.setBrush(color)
        p.drawRoundedRect(QRectF(box.left(), box.top(), 5, box.height()), 2, 2)
        self.icon(ICONS.get(track["type"], "component"), "subtext").paint(p, QRectF(box.left() + 10, top + 8, 18, 18).toRect())
        muted = bool(track.get("muted"))
        p.setPen(qt.theme_color("subtext" if muted else "text"))
        name_box = QRectF(box.left() + 34, top, v.bound_box(row).left() - box.left() - 38, v.ROW)
        name = p.fontMetrics().elidedText(track.get("name") or track["type"], Qt.TextElideMode.ElideRight, int(name_box.width()))
        p.drawText(name_box, Qt.AlignmentFlag.AlignVCenter, name)
        if track["type"] != "Signal":
            self.bound(p, v.bound_box(row), track)
        self.icon("plus", "text").paint(p, v.button_box(row, "add").toRect())
        self.eye(p, v.button_box(row, "muted"), muted)
        self.icon("lock" if track.get("locked") else "unlock", "accent" if track.get("locked") else "surface2").paint(p, v.button_box(row, "locked").toRect())

    def bound(self, p, box, track):
        """Объект дорожки в рамке, как поле привязки: имя объекта или «—», если дорожка на объекте самого Director."""
        p.setPen(QPen(qt.theme_color("surface2"), 1))
        p.setBrush(qt.theme_color("crust"))
        p.drawRoundedRect(box, 4, 4)
        name = self.view.name_of(track.get("target", "")) or "—"
        p.setPen(qt.theme_color("subtext"))
        text = p.fontMetrics().elidedText(name, Qt.TextElideMode.ElideRight, int(box.width() - 10))
        p.drawText(box.adjusted(6, 0, -4, 0), Qt.AlignmentFlag.AlignVCenter, text)

    def eye(self, p, box, muted):
        """Глаз: дорожка играет; перечёркнутый — выключена."""
        color = qt.theme_color("red" if muted else "subtext")
        p.setPen(QPen(color, 1.5))
        p.setBrush(Qt.BrushStyle.NoBrush)
        middle = box.center()
        shape = QPainterPath(QPointF(box.left() + 1, middle.y()))
        shape.quadTo(QPointF(middle.x(), box.top() + 1), QPointF(box.right() - 1, middle.y()))
        shape.quadTo(QPointF(middle.x(), box.bottom() - 1), QPointF(box.left() + 1, middle.y()))
        p.drawPath(shape)
        p.setBrush(color)
        p.drawEllipse(middle, 2.2, 2.2)
        if muted:
            p.drawLine(QPointF(box.left() + 2, box.bottom() - 2), QPointF(box.right() - 2, box.top() + 2))

    def lane(self, p, row, track):
        """Полоса дорожки на ленте и всё, что на ней лежит."""
        v = self.view
        top = v.row_top(row)
        if row == v.chosen[0]:
            p.fillRect(QRectF(v.NAMES, top, v.width() - v.NAMES, v.ROW), qt.theme_color("surface0"))
        p.setPen(qt.theme_color("crust"))
        p.drawLine(QPointF(v.NAMES, top + v.ROW), QPointF(v.width(), top + v.ROW))
        color = QColor(COLORS.get(track["type"], "#888888"))
        p.save()
        p.setClipRect(QRectF(v.NAMES, top, v.width() - v.NAMES, v.ROW))
        fades = ops.blends(track)
        spots = list(enumerate(v.model.spots(track)))
        if track["type"] in SPOTS:
            for i, item in spots:
                self.key(p, top, item, color, (row, i) == v.chosen)
        else:
            # в три прохода: тела, потом переходы, потом рамки и имена — на перекрытии двух клипов видны оба перехода
            for i, item in spots:
                self.body(p, top, track, item, color, (row, i) == v.chosen)
            for i, item in spots:
                self.fades(p, top, item, fades[i])
            for i, item in spots:
                self.frame(p, top, track, item, (row, i) == v.chosen, fades[i])
        p.restore()

    def box(self, top, item):
        """Где клип лежит на ленте."""
        v = self.view
        start, end = v.span(item)
        return QRectF(v.x_of(start), top + 3, max(4.0, (end - start) * v.scale), v.ROW - 6)

    def key(self, p, top, item, color, chosen):
        """Ключ или сигнал: ромбик на своей секунде."""
        v = self.view
        x, mid = v.x_of(item.get("time", 0)), top + v.ROW / 2
        p.setPen(QPen(qt.theme_color("text"), 1.5) if chosen else Qt.PenStyle.NoPen)
        p.setBrush(color)
        p.drawPolygon(QPolygonF([QPointF(x, mid - KEY), QPointF(x + KEY, mid), QPointF(x, mid + KEY), QPointF(x - KEY, mid)]))

    def body(self, p, top, track, item, color, chosen):
        """Тело клипа: серая плашка (выбранный — светлее) с линией цвета дорожки внизу."""
        box = self.box(top, item)
        body = QColor(qt.theme_color("surface2"))
        if chosen:
            body = body.lighter(150)
        body.setAlpha(130 if track.get("muted") else 255)
        p.setPen(Qt.PenStyle.NoPen)
        p.setBrush(body)
        p.drawRoundedRect(box, 3, 3)
        line = QColor(color)
        line.setAlpha(110 if track.get("muted") else 255)
        p.fillRect(QRectF(box.left(), box.bottom() - 3, box.width(), 3), line)

    def fades(self, p, top, item, fades):
        """Клинья плавного появления и ухода клипа."""
        box = self.box(top, item)
        for width, from_left in ((fades[0], True), (fades[1], False)):
            if width > 0:
                self.fade(p, box, min(box.width(), width * self.view.scale), from_left, item)

    def frame(self, p, top, track, item, chosen, fades):
        """Рамка клипа (у выбранного — яркая) и его имя между переходами."""
        v = self.view
        box = self.box(top, item)
        p.setPen(QPen(qt.theme_color("text"), 2) if chosen else QPen(qt.theme_color("crust"), 1))
        p.setBrush(Qt.BrushStyle.NoBrush)
        p.drawRoundedRect(box, 3, 3)
        inside = box.adjusted(max(6.0, fades[0] * v.scale + 4), 0, -max(4.0, fades[1] * v.scale + 4), -3)
        if inside.width() > 24:
            p.setPen(qt.theme_color("text"))
            text = p.fontMetrics().elidedText(clip_label(track, item), Qt.TextElideMode.ElideRight, int(inside.width()))
            p.drawText(inside, Qt.AlignmentFlag.AlignCenter, text)

    def fade(self, p, box, width, from_left, item):
        """Плавный переход на краю клипа: затенённый клин (пока клип не в полную силу) и кривая, по которой растёт его вес."""
        curve = self.view.curve_of(item, "blendInCurve" if from_left else "blendOutCurve")
        points = []
        for n in range(CURVE_POINTS + 1):
            part = n / CURVE_POINTS
            x = box.left() + width * part if from_left else box.right() - width * part
            points.append(QPointF(x, box.bottom() - 3 - (box.height() - 3) * curve(part)))
        corner = QPointF(box.left() if from_left else box.right(), box.top())
        shade = QColor(qt.theme_color("crust"))
        shade.setAlpha(150)
        p.setPen(Qt.PenStyle.NoPen)
        p.setBrush(shade)
        p.drawPolygon(QPolygonF([corner, *points]))
        p.setPen(QPen(qt.theme_color("text"), 1.4))
        p.setBrush(Qt.BrushStyle.NoBrush)
        p.drawPolyline(QPolygonF(points))
