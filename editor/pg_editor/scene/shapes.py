"""Фигуры в мире, которые инструмент показывает поверх «Сцены»: линии, точки, подписи. Инструмент их только описывает
(shapes), а рисует движок — если он рисует «Сцену» (её решение 16.12: всё поверх «Сцены» — движком), иначе редактор (paint).

Нужно тем, чей счёт пока в редакторе рядом с документом: кисти земли и леса, линейка, зоны, кости."""
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QColor, QPen


def _xyz(v):
    return [round(v.x(), 4), round(v.y(), 4), round(v.z(), 4)]


class Shapes:
    def __init__(self):
        self.lines = []             # {"points": [[x, y, z]…], "color", "thick"}
        self.dots = []              # {"at": [x, y, z], "radius", "fill", "edge"}
        self.texts = []             # {"at": [x, y, z], "text", "color", "dx", "dy"} — сдвиг в точках окна

    def line(self, points, color, thick=2.0):
        self.lines.append({"points": [_xyz(p) for p in points], "color": QColor(color).name(QColor.NameFormat.HexArgb), "thick": thick})

    def dot(self, at, radius, fill, edge=None):
        self.dots.append({"at": _xyz(at), "radius": radius, "fill": QColor(fill).name(QColor.NameFormat.HexArgb),
                          "edge": QColor(edge).name(QColor.NameFormat.HexArgb) if edge is not None else ""})

    def text(self, at, text, color, dx=0.0, dy=0.0):
        self.texts.append({"at": _xyz(at), "text": text, "color": QColor(color).name(QColor.NameFormat.HexArgb), "dx": dx, "dy": dy})

    def message(self):
        return {"lines": self.lines, "dots": self.dots, "texts": self.texts}

    # --- без движка: рисует редактор --------------------------------------------------------------
    def paint(self, p, projector):
        from PyQt6.QtGui import QVector3D
        point = lambda v: QVector3D(*v)                  # noqa: E731
        for line in self.lines:
            p.setPen(QPen(_argb(line["color"]), line["thick"]))
            for segment in projector.polyline([point(v) for v in line["points"]]):
                p.drawLine(*segment)
        for dot in self.dots:
            if (at := projector.point(point(dot["at"]))) is not None:
                p.setPen(QPen(_argb(dot["edge"]), 1) if dot["edge"] else QPen(_argb(dot["fill"]), 0))
                p.setBrush(_argb(dot["fill"]))
                p.drawEllipse(QPointF(at), dot["radius"], dot["radius"])
        for text in self.texts:
            if (at := projector.point(point(text["at"]))) is not None:
                p.setPen(_argb(text["color"]))
                p.drawText(at + QPointF(text["dx"], text["dy"]), text["text"])


def _argb(name):
    return QColor(name)
