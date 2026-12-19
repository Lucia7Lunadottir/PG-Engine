"""Картинки шаблонов карт: лицо, рубашка, сукно стола, карты-места, фишка. Рисуются при создании проекта (QPainter),
ничего не скачивается. Размер карты — 280 × 400 точек при PixelsPerUnit 200: 1,4 × 2 метра."""
from pathlib import Path

from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QBrush, QColor, QFont, QImage, QLinearGradient, QPainter, QPainterPath, QPen, QRadialGradient

CARD_WIDTH, CARD_HEIGHT = 280, 400
CARD_PIXELS_PER_UNIT = 200
TABLE_WIDTH, TABLE_HEIGHT = 900, 500             # 18 × 10 метров при PixelsPerUnit 50
TABLE_PIXELS_PER_UNIT = 50
SUITS = {"Hearts": ("♥", "#c8324a"), "Diamonds": ("♦", "#d4572a"), "Clubs": ("♣", "#26303f"), "Spades": ("♠", "#26303f")}


class Canvas:
    """Прозрачная картинка с рисовальщиком: with Canvas(w, h) as painter: …; потом save()."""

    def __init__(self, width, height):
        self.image = QImage(width, height, QImage.Format.Format_ARGB32_Premultiplied)
        self.image.fill(Qt.GlobalColor.transparent)
        self.painter = None

    def __enter__(self):
        self.painter = QPainter(self.image)
        self.painter.setRenderHints(QPainter.RenderHint.Antialiasing | QPainter.RenderHint.TextAntialiasing)
        return self.painter

    def __exit__(self, *_error):
        self.painter.end()

    def save(self, path):
        Path(path).parent.mkdir(parents=True, exist_ok=True)
        self.image.save(str(path))


def _rounded(rect, radius):
    path = QPainterPath()
    path.addRoundedRect(rect, radius, radius)
    return path


class CardArt:
    """Всё, что рисуется на картах. Каждый метод пишет один файл и возвращает путь от папки проекта."""

    FOLDER = "Textures/Cards"

    def __init__(self, project):
        self.project = Path(project)

    def _save(self, canvas, name):
        relative = f"{self.FOLDER}/{name}.png"
        canvas.save(self.project / relative)
        return relative

    @staticmethod
    def _paper(painter, fill="#f6f0e2", edge="#c9b98f"):
        """Бумага карты: тень, скруглённые углы, тонкая золотая рамка внутри."""
        body = QRectF(6, 6, CARD_WIDTH - 12, CARD_HEIGHT - 12)
        painter.fillPath(_rounded(body.translated(0, 4), 22), QColor(0, 0, 0, 70))
        gradient = QLinearGradient(0, 0, 0, CARD_HEIGHT)
        gradient.setColorAt(0, QColor(fill).lighter(104))
        gradient.setColorAt(1, QColor(fill).darker(104))
        painter.fillPath(_rounded(body, 22), QBrush(gradient))
        painter.setPen(QPen(QColor(edge), 3))
        painter.drawPath(_rounded(body.adjusted(12, 12, -12, -12), 14))

    def face(self, rank, suit):
        mark, color = SUITS[suit]
        canvas = Canvas(CARD_WIDTH, CARD_HEIGHT)
        with canvas as painter:
            self._paper(painter)
            painter.setPen(QColor(color))
            corner = QFont("DejaVu Sans", 30, QFont.Weight.Bold)
            painter.setFont(corner)
            painter.drawText(QRectF(26, 24, 70, 44), Qt.AlignmentFlag.AlignCenter, rank)
            painter.drawText(QRectF(26, 64, 70, 40), Qt.AlignmentFlag.AlignCenter, mark)
            painter.save()
            painter.translate(CARD_WIDTH, CARD_HEIGHT)
            painter.rotate(180)
            painter.drawText(QRectF(26, 24, 70, 44), Qt.AlignmentFlag.AlignCenter, rank)
            painter.drawText(QRectF(26, 64, 70, 40), Qt.AlignmentFlag.AlignCenter, mark)
            painter.restore()
            painter.setFont(QFont("DejaVu Sans", 120))
            painter.drawText(QRectF(0, 90, CARD_WIDTH, 220), Qt.AlignmentFlag.AlignCenter, mark)
        return self._save(canvas, f"{suit} {rank}")

    def back(self):
        canvas = Canvas(CARD_WIDTH, CARD_HEIGHT)
        with canvas as painter:
            self._paper(painter, "#3b3f8f", "#e6c66e")
            inner = QRectF(30, 30, CARD_WIDTH - 60, CARD_HEIGHT - 60)
            painter.setClipPath(_rounded(inner, 12))
            painter.setPen(QPen(QColor(230, 198, 110, 110), 2))
            for step in range(-CARD_HEIGHT, CARD_WIDTH + CARD_HEIGHT, 26):        # ромбы — две сетки наискосок
                painter.drawLine(QPointF(step, 0), QPointF(step + CARD_HEIGHT, CARD_HEIGHT))
                painter.drawLine(QPointF(step, CARD_HEIGHT), QPointF(step + CARD_HEIGHT, 0))
            painter.setClipping(False)
            painter.setBrush(QColor("#e6c66e"))
            painter.setPen(QPen(QColor("#3b3f8f"), 6))
            painter.drawEllipse(QPointF(CARD_WIDTH / 2, CARD_HEIGHT / 2), 44, 44)
        return self._save(canvas, "Back")

    def table(self, play_zone=None):
        """Сукно: светлее в середине, темнее к краям. play_zone — (лево, низ, право, верх) в метрах: светлая рамка, куда кладут карты."""
        canvas = Canvas(TABLE_WIDTH, TABLE_HEIGHT)
        with canvas as painter:
            gradient = QRadialGradient(QPointF(TABLE_WIDTH / 2, TABLE_HEIGHT / 2), TABLE_WIDTH * .62)
            gradient.setColorAt(0, QColor("#2f7454"))
            gradient.setColorAt(1, QColor("#123425"))
            painter.fillRect(canvas.image.rect(), QBrush(gradient))
            if play_zone:
                left, bottom, right, top = play_zone
                rect = QRectF(self._x(left), self._y(top), self._x(right) - self._x(left), self._y(bottom) - self._y(top))
                painter.fillPath(_rounded(rect, 18), QColor(255, 255, 255, 16))
                painter.setPen(QPen(QColor(236, 214, 150, 90), 3, Qt.PenStyle.DashLine))
                painter.drawPath(_rounded(rect, 18))
        return self._save(canvas, "Table")

    @staticmethod
    def _x(meters):
        return (meters + TABLE_WIDTH / TABLE_PIXELS_PER_UNIT / 2) * TABLE_PIXELS_PER_UNIT

    @staticmethod
    def _y(meters):
        return (TABLE_HEIGHT / TABLE_PIXELS_PER_UNIT / 2 - meters) * TABLE_PIXELS_PER_UNIT

    def place(self, name, emblem, color):
        """Карта-место: цветная рамка и значок (флаг, дерево, волны, башня, пещера, звезда)."""
        canvas = Canvas(CARD_WIDTH, CARD_HEIGHT)
        with canvas as painter:
            self._paper(painter, "#f3ead6", color)
            painter.fillPath(_rounded(QRectF(30, 30, CARD_WIDTH - 60, 230), 14), QColor(color).lighter(165))
            painter.setPen(QPen(QColor(color).darker(140), 8, Qt.PenStyle.SolidLine, Qt.PenCapStyle.RoundCap, Qt.PenJoinStyle.RoundJoin))
            painter.setBrush(QColor(color))
            EMBLEMS[emblem](painter, QPointF(CARD_WIDTH / 2, 145))
            painter.setPen(QColor(color).darker(160))
            painter.setFont(QFont("DejaVu Sans", 24, QFont.Weight.Bold))
            painter.drawText(QRectF(20, 280, CARD_WIDTH - 40, 70), Qt.AlignmentFlag.AlignCenter, name)
        return self._save(canvas, name)

    def token(self):
        canvas = Canvas(128, 128)
        with canvas as painter:
            painter.setBrush(QColor(0, 0, 0, 80))
            painter.setPen(Qt.PenStyle.NoPen)
            painter.drawEllipse(QPointF(64, 70), 50, 50)
            gradient = QRadialGradient(QPointF(50, 46), 60)
            gradient.setColorAt(0, QColor("#ffd1f0"))
            gradient.setColorAt(1, QColor("#b44e9c"))
            painter.setBrush(QBrush(gradient))
            painter.setPen(QPen(QColor("#fff3c4"), 6))
            painter.drawEllipse(QPointF(64, 62), 48, 48)
        return self._save(canvas, "Token")


def _flag(painter, center):
    painter.drawLine(QPointF(center.x() - 40, center.y() + 70), QPointF(center.x() - 40, center.y() - 70))
    painter.drawPolygon([QPointF(center.x() - 40, center.y() - 70), QPointF(center.x() + 55, center.y() - 40), QPointF(center.x() - 40, center.y() - 10)])


def _tree(painter, center):
    painter.drawLine(QPointF(center.x(), center.y() + 75), QPointF(center.x(), center.y() + 30))
    for top, half in ((-80, 40), (-45, 58), (-5, 72)):
        painter.drawPolygon([QPointF(center.x(), center.y() + top), QPointF(center.x() + half, center.y() + top + 70), QPointF(center.x() - half, center.y() + top + 70)])


def _waves(painter, center):
    painter.setBrush(Qt.BrushStyle.NoBrush)
    for row in (-40, 0, 40):
        path = QPainterPath(QPointF(center.x() - 80, center.y() + row))
        for step in range(4):
            x = center.x() - 80 + step * 40
            path.quadTo(QPointF(x + 10, center.y() + row - 22), QPointF(x + 20, center.y() + row))
            path.quadTo(QPointF(x + 30, center.y() + row + 22), QPointF(x + 40, center.y() + row))
        painter.drawPath(path)


def _tower(painter, center):
    left, right, bottom = center.x() - 60, center.x() + 60, center.y() + 75
    path = QPainterPath(QPointF(left, bottom))
    path.lineTo(left, center.y() - 50)
    for index in range(5):
        x = left + index * 30
        path.lineTo(x, center.y() - 75)
        path.lineTo(x + 15, center.y() - 75)
        path.lineTo(x + 15, center.y() - 50)
        path.lineTo(min(x + 30, right), center.y() - 50)
    path.lineTo(right, bottom)
    path.closeSubpath()
    painter.drawPath(path)
    painter.setBrush(QColor("#3a2a1a"))
    painter.drawRoundedRect(QRectF(center.x() - 18, center.y() + 20, 36, 55), 16, 16)


def _cave(painter, center):
    painter.drawPolygon([QPointF(center.x() - 90, center.y() + 75), QPointF(center.x() - 30, center.y() - 70), QPointF(center.x() + 20, center.y() - 40),
                         QPointF(center.x() + 50, center.y() - 75), QPointF(center.x() + 90, center.y() + 75)])
    painter.setBrush(QColor("#22180f"))
    painter.drawChord(QRectF(center.x() - 40, center.y() + 5, 80, 140), 0, 180 * 16)


def _star(painter, center):
    import math
    points = [QPointF(center.x() + math.sin(index * math.pi / 5) * (80 if index % 2 == 0 else 34),
                      center.y() - math.cos(index * math.pi / 5) * (80 if index % 2 == 0 else 34)) for index in range(10)]
    painter.drawPolygon(points)


def _house(painter, center):
    x, y = center.x(), center.y()
    painter.drawRect(QRectF(x - 60, y - 10, 120, 85))
    painter.drawPolygon([QPointF(x - 80, y - 5), QPointF(x, y - 80), QPointF(x + 80, y - 5)])
    painter.setBrush(QColor("#f7e3a1"))
    painter.drawRect(QRectF(x - 45, y + 10, 30, 28))
    painter.setBrush(QColor("#5a3a22"))
    painter.drawRect(QRectF(x + 10, y + 20, 30, 55))


def _window(painter, center):
    x, y = center.x(), center.y()
    painter.setBrush(QColor("#bfe3ff"))
    painter.drawRect(QRectF(x - 60, y - 70, 120, 140))
    painter.drawLine(QPointF(x, y - 70), QPointF(x, y + 70))
    painter.drawLine(QPointF(x - 60, y), QPointF(x + 60, y))


def _door(painter, center):
    x, y = center.x(), center.y()
    painter.drawRoundedRect(QRectF(x - 45, y - 80, 90, 160), 40, 40)
    painter.setBrush(QColor("#f2c14e"))
    painter.drawEllipse(QPointF(x + 25, y + 5), 9, 9)


def _bricks(painter, center):
    x, y = center.x(), center.y()
    for row in range(5):
        shift = 0 if row % 2 == 0 else 22
        for column in range(4):
            left = x - 90 + shift + column * 44
            if left + 40 <= x + 92:
                painter.drawRect(QRectF(left, y - 75 + row * 30, 40, 26))


def _chair(painter, center):
    x, y = center.x(), center.y()
    painter.drawRect(QRectF(x - 45, y - 80, 18, 150))
    painter.drawRect(QRectF(x - 45, y, 100, 18))
    painter.drawRect(QRectF(x + 37, y, 18, 70))
    painter.drawRect(QRectF(x - 45, y - 80, 70, 18))


def _handle(painter, center):
    x, y = center.x(), center.y()
    painter.drawEllipse(QPointF(x - 40, y), 26, 26)
    painter.drawRoundedRect(QRectF(x - 40, y - 12, 120, 24), 12, 12)


def _padlock(painter, center):
    x, y = center.x(), center.y()
    painter.setBrush(Qt.BrushStyle.NoBrush)
    painter.drawArc(QRectF(x - 38, y - 80, 76, 90), 0, 180 * 16)
    painter.drawLine(QPointF(x - 38, y - 35), QPointF(x - 38, y - 10))
    painter.drawLine(QPointF(x + 38, y - 35), QPointF(x + 38, y - 10))
    painter.setBrush(QColor("#d4a12a"))
    painter.drawRoundedRect(QRectF(x - 60, y - 15, 120, 95), 14, 14)
    painter.setBrush(QColor("#3a2a1a"))
    painter.drawEllipse(QPointF(x, y + 25), 10, 10)


EMBLEMS = {"house": _house, "window": _window, "door": _door, "bricks": _bricks, "chair": _chair, "handle": _handle, "padlock": _padlock,
           "flag": _flag, "tree": _tree, "waves": _waves, "tower": _tower, "cave": _cave, "star": _star}
