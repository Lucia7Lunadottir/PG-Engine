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
        usual = [cls.names.get(font_name, "") for font_name in ("NotoSans-Regular", "NotoSansRunic-Regular", "NotoSansSymbols-Regular", "NotoSansSymbols2-Regular")]
        if wanted in QFontDatabase.families():
            return [wanted, *usual]
        return [cls.names.get("NotoSerif-Regular", ""), *usual] if "serif" in wanted.lower() and "sans" not in wanted.lower() else usual


def color(values, opacity=1.0):
    red, green, blue, alpha = (min(1.0, max(0.0, value)) for value in values)
    return QColor.fromRgbF(red, green, blue, alpha * opacity)


class PagePicture(QGraphicsItem):
    def __init__(self):
        super().__init__()
        self.draws = []
        self.area = QRectF(0, 0, 1280, 800)
        self.pictures = {}
        self.tints = {}
        self.tinted = None

    def show_page(self, draws, width, height):
        self.prepareGeometryChange()
        self.draws = draws
        self.area = QRectF(0, 0, width, height)
        self.update()

    def boundingRect(self):
        return self.area

    def paint(self, painter, _option, _widget=None):
        for draw in self.draws:
            painter.save()
            painter.setClipRect(QRectF(*draw["clip"]), Qt.ClipOperation.IntersectClip)
            if draw["turn"]:
                scale_x, shear_y, shear_x, scale_y, x, y = draw["turn"]
                painter.setTransform(QTransform(scale_x, shear_y, shear_x, scale_y, x, y), True)
            if draw["text"]:
                self._words(painter, draw)
            elif draw["soft"]:
                self._shadow(painter, draw)
            else:
                self._box(painter, draw)
            painter.restore()

    @staticmethod
    def _shape(box, radius):
        path = QPainterPath()
        radius = min(radius, box.width() / 2, box.height() / 2)
        path.addRoundedRect(box, radius, radius)
        return path

    def _box(self, painter, draw):
        box = QRectF(*draw["box"])
        half = draw["border"] / 2
        shape = self._shape(box, draw["radius"])
        if draw["image"]:
            painter.setClipPath(shape, Qt.ClipOperation.IntersectClip)
            if len(self.pictures) > MOST_PICTURES and draw["image"] not in self.pictures:
                self.pictures.clear()               # живые превью узлов графа приходят всё новыми файлами: не копить их вечно
                self.tints.clear()
            picture = self.pictures.setdefault(draw["image"], None) or QPixmap(draw["image"])
            self.pictures[draw["image"]] = picture
            painter.setOpacity(draw["color"][3])
            u0, v0, u1, v1 = draw["part"]
            width = picture.width()
            height = picture.height()
            self._tinted(painter, picture, draw["color"])
            if draw["slice"]:
                self._sliced(painter, box, self.tinted, draw["slice"], draw.get("slice_scale", 1) or 1)
            else:
                painter.drawPixmap(box, self.tinted, QRectF(u0 * width, v0 * height, (u1 - u0) * width, (v1 - v0) * height))
            return
        painter.fillPath(shape, self._gradient(draw, box) if draw["gradient"] else QBrush(color(draw["color"])))
        if half:
            painter.setPen(QPen(color(draw["edge"]), draw["border"]))
            painter.drawPath(self._shape(box.adjusted(half, half, -half, -half), draw["radius"] - half))

    def _tinted(self, unused_painter, picture, tint):
        """Картинка, умноженная на цвет."""
        key = (picture.cacheKey(), tuple(round(channel, 3) for channel in tint[:3]))
        if key not in self.tints:
            made = QPixmap(picture)
            if min(tint[:3]) < .999 and not made.isNull():
                painter = QPainter(made)
                painter.setCompositionMode(QPainter.CompositionMode.CompositionMode_Multiply)
                painter.fillRect(made.rect(), color([*tint[:3], 1]))
                painter.setCompositionMode(QPainter.CompositionMode.CompositionMode_DestinationIn)
                painter.drawPixmap(0, 0, picture)
                painter.end()
            self.tints[key] = made
        self.tinted = self.tints[key]

    @staticmethod
    def _sliced(painter, box, picture, border, shrink=1):
        """Углы не растягиваются: девять кусков. Кусок картинки — по краю border, на экране край меньше в shrink раз
        (Pixels Per Unit Multiplier в Unity)."""
        width = picture.width()
        height = picture.height()
        border_size = min(border, width / 2, height / 2)
        on_screen = border / shrink
        bx = min(on_screen, box.width() / 2)
        by = min(on_screen, box.height() / 2)
        xs = (box.left(), box.left() + bx, box.right() - bx, box.right())
        ys = (box.top(), box.top() + by, box.bottom() - by, box.bottom())
        us = (0, border_size, width - border_size, width)
        vs = (0, border_size, height - border_size, height)
        for other_index in range(3):
            for index in range(3):
                painter.drawPixmap(QRectF(xs[index], ys[other_index], xs[index + 1] - xs[index], ys[other_index + 1] - ys[other_index]), picture, QRectF(us[index], vs[other_index], us[index + 1] - us[index], vs[other_index + 1] - vs[other_index]))

    @staticmethod
    def _gradient(draw, box):
        gradient = draw["gradient"]
        if gradient["radial"]:
            cx, cy = gradient["center"]
            rx = max(cx, 1 - cx) * math.sqrt(2) * box.width()
            ry = max(cy, 1 - cy) * math.sqrt(2) * box.height()
            fill = QRadialGradient(QPointF(0, 0), 1)
        else:
            angle = math.radians(gradient["angle"])
            sin, cos = math.sin(angle), math.cos(angle)
            half = (abs(box.width() * sin) + abs(box.height() * cos)) / 2
            way = QPointF(sin * half, -cos * half)
            fill = QLinearGradient(box.center() - way, box.center() + way)
        for stop in gradient["stops"]:
            fill.setColorAt(min(1.0, max(0.0, stop["at"])), color(stop["color"], draw["opacity"]))
        brush = QBrush(fill)
        if gradient["radial"]:
            brush.setTransform(QTransform(rx, 0, 0, ry, box.x() + cx * box.width(), box.y() + cy * box.height()))
        return brush

    def _shadow(self, painter, draw):
        box = QRectF(*draw["box"])
        soft = draw["soft"]
        for step in range(SHADOW_STEPS):
            grow = soft * (1 - 2 * (step + .5) / SHADOW_STEPS)
            painter.fillPath(self._shape(box.adjusted(-grow, -grow, grow, grow), draw["radius"] + max(0, grow)), color(draw["color"], 1 / SHADOW_STEPS))

    @staticmethod
    def _words(painter, draw):
        font = QFont()
        font.setFamilies(Fonts.family(draw["font"]))
        font.setPixelSize(max(1, round(draw["size"])))
        font.setBold(draw["bold"])
        font.setItalic(draw["italic"])
        font.setHintingPreference(QFont.HintingPreference.PreferNoHinting)
        font.setLetterSpacing(QFont.SpacingType.AbsoluteSpacing, draw["spacing"])
        painter.setFont(font)
        painter.setPen(color(draw["color"]))
        painter.drawText(QPointF(draw["box"][0], draw["box"][1] + draw["size"] * .82), draw["text"])
