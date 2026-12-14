"""Рисует кривые: сетку значений, линии составляющих, ключи (выделенные — светлые), усики, рамку выделения, подписи X Y Z."""
from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QColor, QPainter, QPainterPath, QPen

from ...core.anim import anim_clip as ac
from ...kit import qt, tr
from .space import COLORS, KEY, LEFT, parts

LABEL = 22                      # ширина подписи «X» справа сверху


def channel_boxes(view):
    """Где подписи составляющих: щелчок по ним прячет и показывает (как глазок канала в Blender)."""
    count = len(parts(view.keys[0][1])) if view.keys else 0
    if count < 2:
        return []
    right = view.width() - 8
    return [(part, QRectF(right - (count - part) * LABEL, 2, LABEL - 2, 18)) for part in range(count)]


class CurvePainter:
    def __init__(self, view):
        self.view = view

    def paint(self, box=None):
        v = self.view
        p = QPainter(v)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        p.fillRect(v.rect(), qt.theme_color("base"))
        if not v.keys:
            p.setPen(qt.theme_color("subtext"))
            return p.drawText(v.rect(), Qt.AlignmentFlag.AlignCenter, str(tr("anim.curve_none")))
        self._grid(p)
        count = len(parts(v.keys[0][1]))
        for part in v.visible():
            self._line(p, part, QColor(COLORS[part]) if count > 1 else qt.theme_color("accent"))
        self._channels(p)
        x = v.x_of(v.time)
        p.setPen(QPen(qt.theme_color("accent"), 2))
        p.drawLine(QPointF(x, 0), QPointF(x, v.height()))
        if box is not None:
            p.setPen(QPen(qt.theme_color("accent"), 1, Qt.PenStyle.DashLine))
            p.setBrush(qt.theme_color("accent", 30))
            p.drawRect(box)

    def _channels(self, p):
        for part, rect in channel_boxes(self.view):
            on = part not in self.view.hidden
            p.setPen(Qt.PenStyle.NoPen)
            p.setBrush(QColor(COLORS[part]) if on else qt.theme_color("surface1"))
            p.drawRoundedRect(rect, 4, 4)
            p.setPen(qt.theme_color("crust") if on else qt.theme_color("subtext"))
            p.drawText(rect, Qt.AlignmentFlag.AlignCenter, "XYZ"[part])

    def _grid(self, p):
        v = self.view
        step = 10.0 ** -3
        while (v.high - v.low) / step > 6:
            step *= 2 if f"{step:e}"[0] in "15" else 2.5
        value = int(v.low / step) * step
        while value <= v.high:
            y = v.y_of(value)
            p.setPen(qt.theme_color("surface1"))
            p.drawLine(QPointF(LEFT, y), QPointF(v.width(), y))
            p.setPen(qt.theme_color("subtext"))
            p.drawText(QRectF(0, y - 10, LEFT - 8, 20), Qt.AlignmentFlag.AlignRight | Qt.AlignmentFlag.AlignVCenter, f"{value:.3g}")
            value += step

    def _line(self, p, part, color):
        v = self.view
        keys = v.keys
        path = QPainterPath(QPointF(v.x_of(0), v.y_of(parts(v.keys[0][1])[part])))
        path.lineTo(v.point(0, part))
        for n in range(len(keys) - 1):
            steps = max(8, int((v.x_of(keys[n + 1][0]) - v.x_of(keys[n][0])) / 5))
            if len(keys[n]) > 2 and (keys[n][2] == "step" or isinstance(keys[n][2], dict) and keys[n][2].get("step")):
                path.lineTo(QPointF(v.x_of(keys[n + 1][0]), v.y_of(parts(keys[n][1])[part])))
                path.lineTo(v.point(n + 1, part))
                continue
            for s in range(1, steps + 1):
                time = v._between(n, s / steps)
                path.lineTo(QPointF(v.x_of(time), v.y_of(parts(ac.curve(keys, n, time, v._smooth()))[part])))
        path.lineTo(QPointF(v.x_of(v.length), v.y_of(parts(keys[-1][1])[part])))
        p.setBrush(Qt.BrushStyle.NoBrush)
        p.setPen(QPen(color, 2))
        p.drawPath(path)
        for n, key in enumerate(keys):
            self._key(p, n, key, part, color)

    def _key(self, p, n, key, part, color):
        v = self.view
        active = v.chosen is not None and abs(key[0] - v.chosen) < 1e-4
        at = v.point(n, part)
        if active and len(key) > 2 and isinstance(key[2], dict):
            p.setPen(QPen(qt.theme_color("subtext"), 1))
            for side in (-1, 1):
                end = v.arm(n, part, side)
                p.drawLine(at, end)
                p.drawEllipse(end, 4, 4)
        p.setPen(QPen(qt.theme_color("crust"), 1))
        p.setBrush(qt.theme_color("text") if v.selection.has(key[0], part) or active else color)
        p.drawEllipse(at, KEY, KEY)
        p.setBrush(Qt.BrushStyle.NoBrush)
