"""Рисует страницу по списку от движка. Шрифты те же, что в игре."""
import math

from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QBrush, QColor, QFont, QFontDatabase, QLinearGradient, QPainter, QPainterPath, QPen, QPixmap, QRadialGradient, QTransform
from PyQt6.QtWidgets import QGraphicsItem

from ...kit import ROOT

FONTS = ROOT.parents[1] / "engine/src/PG.Rendering/Fonts"
SHADOW_STEPS = 8
MOST_PICTURES = 400         # столько картинок помним; больше — забываем все и читаем заново


class Fonts:
    """Шрифты движка, подключённые к редактору один раз. Какие семейства подходят к имени, тоже запоминается: список
    шрифтов системы (QFontDatabase.families) дорогой, а спрашивали его на каждую надпись — окно «Проект» с сотней файлов
    рисовалось 9 кадров в секунду (замер 16.12: 73 % времени кадра)."""
    names = {}
    found = {}                  # имя шрифта из страницы -> семейства по порядку

    @classmethod
    def family(cls, wanted):
        if wanted not in cls.found:
            cls.found[wanted] = cls._family(wanted)
        return cls.found[wanted]

    @classmethod
    def _family(cls, wanted):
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
        self.draws = []
        self.area = QRectF(0, 0, 1280, 800)
        self.pictures = {}
        self.tints = {}
        self.tinted = None

    def show_page(self, draws, w, h):
        self.prepareGeometryChange()
        self.draws = draws
        self.area = QRectF(0, 0, w, h)
        self.update()

    def boundingRect(self):
        return self.area

    def paint(self, p, _option, _widget=None):
        for d in self.draws:
            p.save()
            p.setClipRect(QRectF(*d["clip"]), Qt.ClipOperation.IntersectClip)
            if d["turn"]:
                a, b, c, e, x, y = d["turn"]
                p.setTransform(QTransform(a, b, c, e, x, y), True)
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
        box = QRectF(*d["box"])
        half = d["border"] / 2
        shape = self._shape(box, d["radius"])
        if d["image"]:
            p.setClipPath(shape, Qt.ClipOperation.IntersectClip)
            if len(self.pictures) > MOST_PICTURES and d["image"] not in self.pictures:
                self.pictures.clear()               # живые превью узлов графа приходят всё новыми файлами: не копить их вечно
                self.tints.clear()
            picture = self.pictures.setdefault(d["image"], None) or QPixmap(d["image"])
            self.pictures[d["image"]] = picture
            p.setOpacity(d["color"][3])
            u0, v0, u1, v1 = d["part"]
            w = picture.width()
            h = picture.height()
            self._tinted(p, picture, d["color"])
            if d["slice"]:
                self._sliced(p, box, self.tinted, d["slice"])
            else:
                p.drawPixmap(box, self.tinted, QRectF(u0 * w, v0 * h, (u1 - u0) * w, (v1 - v0) * h))
            return
        p.fillPath(shape, self._gradient(d, box) if d["gradient"] else QBrush(color(d["color"])))
        if half:
            p.setPen(QPen(color(d["edge"]), d["border"]))
            p.drawPath(self._shape(box.adjusted(half, half, -half, -half), d["radius"] - half))

    def _tinted(self, p, picture, tint):
        """Картинка, умноженная на цвет."""
        key = (picture.cacheKey(), tuple(round(v, 3) for v in tint[:3]))
        if key not in self.tints:
            made = QPixmap(picture)
            if min(tint[:3]) < .999 and not made.isNull():
                q = QPainter(made)
                q.setCompositionMode(QPainter.CompositionMode.CompositionMode_Multiply)
                q.fillRect(made.rect(), color([*tint[:3], 1]))
                q.setCompositionMode(QPainter.CompositionMode.CompositionMode_DestinationIn)
                q.drawPixmap(0, 0, picture)
                q.end()
            self.tints[key] = made
        self.tinted = self.tints[key]

    @staticmethod
    def _sliced(p, box, picture, border):
        """Углы не растягиваются: девять кусков."""
        w = picture.width()
        h = picture.height()
        b = min(border, w / 2, h / 2)
        bx = min(border, box.width() / 2)
        by = min(border, box.height() / 2)
        xs = (box.left(), box.left() + bx, box.right() - bx, box.right())
        ys = (box.top(), box.top() + by, box.bottom() - by, box.bottom())
        us = (0, b, w - b, w)
        vs = (0, b, h - b, h)
        for j in range(3):
            for i in range(3):
                p.drawPixmap(QRectF(xs[i], ys[j], xs[i + 1] - xs[i], ys[j + 1] - ys[j]), picture, QRectF(us[i], vs[j], us[i + 1] - us[i], vs[j + 1] - vs[j]))

    @staticmethod
    def _gradient(d, box):
        g = d["gradient"]
        if g["radial"]:
            cx, cy = g["center"]
            rx = max(cx, 1 - cx) * math.sqrt(2) * box.width()
            ry = max(cy, 1 - cy) * math.sqrt(2) * box.height()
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
        box = QRectF(*d["box"])
        soft = d["soft"]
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
