"""Рисует страницу по списку от движка. Шрифты те же, что в игре."""
import math

from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QBrush, QColor, QFont, QFontDatabase, QLinearGradient, QPainterPath, QPen, QPixmap, QRadialGradient, QTransform
from PyQt6.QtWidgets import QGraphicsItem

from ...kit import ROOT

FONTS = ROOT.parents[1] / "engine/src/PG.Rendering/Fonts"
SHADOW_STEPS = 8


class Fonts:
    """Шрифты движка, подключённые к редактору один раз."""
    names = {}

    @classmethod
    def family(cls, wanted):
        if not cls.names:
            for path in sorted(FONTS.glob("*.ttf")):
                number = QFontDatabase.addApplicationFont(str(path))
                cls.names[path.stem] = (QFontDatabase.applicationFontFamilies(number) or [""])[0]
        usual = [cls.names.get(n, "") for n in ("NotoSans-Regular", "NotoSansRunic-Regular", "NotoSansSymbols-Regular", "NotoSansSymbols2-Regular")]
        if wanted in QFontDatabase.families():
            return [wanted, *usual]
        return [cls.names.get("NotoSerif-Regular", ""), *usual] if "serif" in wanted.lower() and "sans" not in wanted.lower() else usual


def color(values, opacity=1.0):
    r, g, b, a = (min(1.0, max(0.0, v)) for v in values)
    return QColor.fromRgbF(r, g, b, a * opacity)


class PagePicture(QGraphicsItem):
    def __init__(self):
        super().__init__()
        self.draws, self.area, self.pictures = [], QRectF(0, 0, 1280, 800), {}

    def show_page(self, draws, w, h):
        self.prepareGeometryChange()
        self.draws, self.area = draws, QRectF(0, 0, w, h)
        self.update()

    def boundingRect(self):
        return self.area

    def paint(self, p, _option, _widget=None):
        for d in self.draws:
            p.save()
            p.setClipRect(QRectF(*d["clip"]), Qt.ClipOperation.IntersectClip)
            if d["text"]:
                self._words(p, d)
            elif d["soft"]:
                self._shadow(p, d)
            else:
                self._box(p, d)
            p.restore()

    @staticmethod
    def _shape(box, radius):
        path = QPainterPath()
        radius = min(radius, box.width() / 2, box.height() / 2)
        path.addRoundedRect(box, radius, radius)
        return path

    def _box(self, p, d):
        box, half = QRectF(*d["box"]), d["border"] / 2
        shape = self._shape(box, d["radius"])
        if d["image"]:
            p.setClipPath(shape, Qt.ClipOperation.IntersectClip)
            picture = self.pictures.setdefault(d["image"], None) or QPixmap(d["image"])
            self.pictures[d["image"]] = picture
            p.setOpacity(d["color"][3])
            p.drawPixmap(box, picture, QRectF(picture.rect()))
            return
        p.fillPath(shape, self._gradient(d, box) if d["gradient"] else QBrush(color(d["color"])))
        if half:
            p.setPen(QPen(color(d["edge"]), d["border"]))
            p.drawPath(self._shape(box.adjusted(half, half, -half, -half), d["radius"] - half))

    @staticmethod
    def _gradient(d, box):
        g = d["gradient"]
        if g["radial"]:
            cx, cy = g["center"]
            rx, ry = max(cx, 1 - cx) * math.sqrt(2) * box.width(), max(cy, 1 - cy) * math.sqrt(2) * box.height()
            fill = QRadialGradient(QPointF(0, 0), 1)
        else:
            a = math.radians(g["angle"])
            sin, cos = math.sin(a), math.cos(a)
            half = (abs(box.width() * sin) + abs(box.height() * cos)) / 2
            way = QPointF(sin * half, -cos * half)
            fill = QLinearGradient(box.center() - way, box.center() + way)
        for stop in g["stops"]:
            fill.setColorAt(min(1.0, max(0.0, stop["at"])), color(stop["color"], d["opacity"]))
        brush = QBrush(fill)
        if g["radial"]:
            brush.setTransform(QTransform(rx, 0, 0, ry, box.x() + cx * box.width(), box.y() + cy * box.height()))
        return brush

    def _shadow(self, p, d):
        box, soft = QRectF(*d["box"]), d["soft"]
        for n in range(SHADOW_STEPS):
            grow = soft * (1 - 2 * (n + .5) / SHADOW_STEPS)
            p.fillPath(self._shape(box.adjusted(-grow, -grow, grow, grow), d["radius"] + max(0, grow)), color(d["color"], 1 / SHADOW_STEPS))

    @staticmethod
    def _words(p, d):
        font = QFont()
        font.setFamilies(Fonts.family(d["font"]))
        font.setPixelSize(max(1, round(d["size"])))
        font.setBold(d["bold"])
        font.setItalic(d["italic"])
        font.setHintingPreference(QFont.HintingPreference.PreferNoHinting)
        font.setLetterSpacing(QFont.SpacingType.AbsoluteSpacing, d["spacing"])
        p.setFont(font)
        p.setPen(color(d["color"]))
        p.drawText(QPointF(d["box"][0], d["box"][1] + d["size"] * .82), d["text"])
