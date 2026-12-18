"""Заставка при запуске: лого, что сейчас грузится, полоса. Рисуется кодом, цвета — из темы редактора (её просьба 10.12);
без темы — прежние фиолетовый с золотом."""
import math

from PyQt6.QtCore import QPointF, QRectF, Qt, QTimer
from PyQt6.QtGui import QColor, QFont, QGuiApplication, QIcon, QLinearGradient, QPainter, QPainterPath, QPen, QPixmap, QPolygonF, QRadialGradient
from PyQt6.QtWidgets import QApplication, QWidget

from ..kit import ROOT, tr
from .logo_colors import main_colour, recoloured

LOGO = ROOT.parents[1] / "Logo.png"
WIDTH = 680
HEIGHT = 400
EDGE = 18
# роль цвета на заставке -> (цвет темы, запасной без темы)
ROLES = {"dark": ("crust", "#1b0f33"), "deep": ("surface0", "#2f1a5c"), "glow": ("accent2", "#8244c5"), "bar": ("accent", "#ffd000"),
         "title": ("text", "#ffffff"), "words": ("subtext", "#dcc8ff")}
LONGEST = 15000                 # мс: дольше движок не ждём, редактор нужнее


def app_icon(theme=None):
    """Значок редактора: лого, шестиугольник — цветом темы (её просьба 10.12), без темы — как в файле."""
    logo = QPixmap(str(LOGO))
    return QIcon(recoloured(logo, main_colour(theme)) if theme else logo)


def hexagon(x, y, size):
    """Как на лого: остриём вверх."""
    return QPolygonF([QPointF(x + size * math.sin(math.radians(60 * step)), y - size * math.cos(math.radians(60 * step))) for step in range(6)])


class Splash(QWidget):
    def __init__(self, theme=None):
        """theme — цвета темы редактора (EditorThemes.theme)."""
        super().__init__(None, Qt.WindowType.SplashScreen | Qt.WindowType.FramelessWindowHint)
        self.colors = {role: QColor((theme or {}).get(key, usual)) for role, (key, usual) in ROLES.items()}
        self.theme = theme
        self.setAttribute(Qt.WidgetAttribute.WA_TranslucentBackground)
        self.setFixedSize(WIDTH, HEIGHT)
        self.part = 0.0
        self.shown = 0.0
        self.text = ""
        self.logo = QPixmap(str(LOGO))
        self.window_ = None
        self.ready = False
        if theme:
            main = main_colour(theme)
            self.logo = recoloured(self.logo, main)                     # шестиугольник лого — главным цветом темы
            other = theme.get("accent2") if main.name() == QColor(theme.get("accent", "")).name() else theme.get("accent")
            self.colors.update(glow=main, bar=QColor(other or main))      # свечение — им же, полоса — к другому цвету темы
        if screen := QGuiApplication.primaryScreen():
            self.move(screen.geometry().center() - self.rect().center())
        self.timer = QTimer(self)
        self.timer.setInterval(16)
        self.timer.timeout.connect(self._flow)
        self.timer.start()

    def step(self, part, key):
        """Дошли до этой доли; key — что делаем дальше."""
        self.part = part
        self.text = str(tr(key))
        self.shown = max(self.shown, part - .12)        # пока идёт тяжёлая работа, таймер молчит
        self.repaint()
        QApplication.processEvents()

    def _flow(self):
        """Полоса догоняет плавно."""
        if abs(self.part - self.shown) > .001:
            self.shown += (self.part - self.shown) * .12
            self.update()

    # --- когда открыть окно --------------------------------------------------------------
    def wait_for(self, window):
        """Показать окно, когда движок готов или его не будет вовсе."""
        self.window_ = window
        engine = window.engine
        if engine is None or engine.alive or not engine.host.exists():
            return self.finish()
        engine.ready.connect(lambda _device: self.finish())
        engine.lost.connect(lambda _key: self.finish())
        QTimer.singleShot(LONGEST, self.finish)

    def finish(self):
        if self.ready:
            return
        self.ready = True
        self.timer.stop()
        self.window_.show()
        self.window_.raise_()
        self.close()
        self.deleteLater()

    # --- картинка ---------------------------------------------------------------------------
    def paintEvent(self, _event):
        painter = QPainter(self)
        painter.setRenderHints(QPainter.RenderHint.Antialiasing | QPainter.RenderHint.SmoothPixmapTransform)
        shape = QPainterPath()
        shape.addRoundedRect(QRectF(self.rect()), EDGE, EDGE)
        painter.setClipPath(shape)
        self._background(painter)
        painter.drawPixmap(QRectF(64, 96, 168, 168).toRect(), self.logo)
        self._words(painter)
        self._bar(painter)

    def _background(self, painter):
        fill = QLinearGradient(0, 0, WIDTH, HEIGHT)
        fill.setColorAt(0, self.colors["deep"])
        fill.setColorAt(1, self.colors["dark"])
        painter.fillRect(self.rect(), fill)
        glow = QRadialGradient(148, 180, 300)
        glow.setColorAt(0, self._alpha("glow", 110))
        glow.setColorAt(1, self._alpha("glow", 0))
        painter.fillRect(self.rect(), glow)
        size = 46
        for row in range(-1, 8):                # соты справа, к краю заметнее
            for column in range(6, 11):
                x = (column + (row % 2) / 2) * size * math.sqrt(3)
                y = row * size * 1.5
                fade = max(0.0, (x - WIDTH * .55) / (WIDTH * .45))
                painter.setPen(QPen(self._alpha("bar", int(60 * fade)), 1.5))
                painter.setBrush(self._alpha("glow", int(34 * fade)) if (row * 5 + column * 3) % 4 == 0 else Qt.BrushStyle.NoBrush)
                painter.drawPolygon(hexagon(x, y, size - 3))

    def _alpha(self, role, alpha):
        """Цвет темы с прозрачностью."""
        color = QColor(self.colors[role])
        color.setAlpha(alpha)
        return color

    def _words(self, painter):
        font = QFont(painter.font())
        font.setPixelSize(58)
        font.setWeight(QFont.Weight.Bold)
        painter.setFont(font)
        painter.setPen(self.colors["title"])
        painter.drawText(QRectF(268, 118, WIDTH - 280, 80), Qt.AlignmentFlag.AlignVCenter, "PG Engine")
        font.setPixelSize(17)
        font.setWeight(QFont.Weight.Normal)
        painter.setFont(font)
        painter.setPen(self.colors["words"])
        painter.drawText(QRectF(272, 194, WIDTH - 290, 30), Qt.AlignmentFlag.AlignVCenter, str(tr("splash.about")))
        font.setPixelSize(14)
        painter.setFont(font)
        painter.drawText(QRectF(64, HEIGHT - 84, WIDTH - 128, 24), Qt.AlignmentFlag.AlignVCenter, self.text)

    def _bar(self, painter):
        line = QRectF(64, HEIGHT - 52, WIDTH - 128, 8)
        painter.setPen(Qt.PenStyle.NoPen)
        painter.setBrush(self._alpha("title", 28))
        painter.drawRoundedRect(line, 4, 4)
        full = QRectF(line.left(), line.top(), max(8.0, line.width() * min(1.0, self.shown)), line.height())
        gold = QLinearGradient(full.left(), 0, full.right() + 1, 0)
        gold.setColorAt(0, self.colors["glow"])
        gold.setColorAt(1, self.colors["bar"])
        painter.setBrush(gold)
        painter.drawRoundedRect(full, 4, 4)
