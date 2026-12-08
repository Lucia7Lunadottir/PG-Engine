"""Из чего собрано окошко цвета: поле, полоска оттенков, ползунок, квадратики палитры, пипетка."""
from PyQt6.QtCore import QPointF, QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QColor, QImage, QLinearGradient, QPainter, QPen
from PyQt6.QtWidgets import QHBoxLayout, QLabel, QSpinBox, QToolButton, QWidget


def hsv(h, s, v):
    return QColor.fromHsvF(min(max(h, 0.0), .9999), min(max(s, 0.0), 1.0), min(max(v, 0.0), 1.0))


class _Dragged(QWidget):
    """Куда нажали или потянули — туда и выбор. Место — доли от нуля до единицы."""
    moved = pyqtSignal(float, float)

    def _at(self, e):
        part = lambda at, size: min(1.0, max(0.0, at / max(1, size - 1)))     # noqa: E731
        self.moved.emit(part(e.position().x(), self.width()), part(e.position().y(), self.height()))

    def mousePressEvent(self, e):
        if e.button() == Qt.MouseButton.LeftButton:
            self._at(e)

    def mouseMoveEvent(self, e):
        if e.buttons() & Qt.MouseButton.LeftButton:
            self._at(e)


class ShadeField(_Dragged):
    """Вправо — сочнее, вверх — светлее."""

    def __init__(self):
        super().__init__()
        self.hue, self.s, self.v = 0.0, 0.0, 1.0
        self.setFixedHeight(180)
        self.setCursor(Qt.CursorShape.CrossCursor)

    def show_color(self, hue, s, v):
        self.hue, self.s, self.v = hue, s, v
        self.update()

    def paintEvent(self, _event):
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        across = QLinearGradient(0, 0, self.width(), 0)
        across.setColorAt(0, QColor("white"))
        across.setColorAt(1, hsv(self.hue, 1, 1))
        p.fillRect(self.rect(), across)
        down = QLinearGradient(0, 0, 0, self.height())
        down.setColorAt(0, QColor(0, 0, 0, 0))
        down.setColorAt(1, QColor("black"))
        p.fillRect(self.rect(), down)
        at = QPointF(self.s * (self.width() - 1), (1 - self.v) * (self.height() - 1))
        for color, size in (("black", 8), ("white", 7)):
            p.setPen(QPen(QColor(color), 2))
            p.drawEllipse(at, size, size)


class HueStrip(_Dragged):
    def __init__(self):
        super().__init__()
        self.hue = 0.0
        self.setFixedHeight(20)

    def show_hue(self, hue):
        self.hue = hue
        self.update()

    def paintEvent(self, _event):
        p, rainbow = QPainter(self), QLinearGradient(0, 0, self.width(), 0)
        for n in range(7):
            rainbow.setColorAt(n / 6, hsv(n / 6, 1, 1))
        p.fillRect(self.rect(), rainbow)
        x = self.hue * (self.width() - 1)
        p.setPen(QPen(QColor("black"), 1))
        p.setBrush(QColor("white"))
        p.drawRect(QRectF(x - 3, 0, 6, self.height() - 1))


class Channel(QWidget):
    """Ползунок одного канала; полоса показывает, каким станет цвет."""
    changed = pyqtSignal(int)

    def __init__(self, name, most, ends):
        """ends(доля) — цвет в этом месте полосы."""
        super().__init__()
        self.most, self.ends, self.bar, self.box = most, ends, _Bar(self), QSpinBox()
        self.box.setRange(0, most)
        self.box.setKeyboardTracking(False)
        self.box.setButtonSymbols(QSpinBox.ButtonSymbols.NoButtons)
        self.box.setFixedWidth(52)
        row, label = QHBoxLayout(self), QLabel(name)
        row.setContentsMargins(0, 0, 0, 0)
        label.setFixedWidth(14)
        for widget, stretch in ((label, 0), (self.bar, 1), (self.box, 0)):
            row.addWidget(widget, stretch)
        self.box.valueChanged.connect(self.changed)
        self.bar.moved.connect(lambda x, _y: self.box.setValue(round(x * most)))

    def show_value(self, value):
        self.box.blockSignals(True)
        self.box.setValue(value)
        self.box.blockSignals(False)
        self.bar.update()


class _Bar(_Dragged):
    def __init__(self, owner):
        super().__init__()
        self.owner = owner
        self.setFixedHeight(16)

    def paintEvent(self, _event):
        p, fill = QPainter(self), QLinearGradient(0, 0, self.width(), 0)
        for n in range(7):
            fill.setColorAt(n / 6, self.owner.ends(n / 6))
        p.fillRect(self.rect(), fill)
        x = self.owner.box.value() / self.owner.most * (self.width() - 1)
        p.setPen(QPen(QColor("black"), 1))
        p.setBrush(QColor("white"))
        p.drawRect(QRectF(x - 2, 0, 4, self.height() - 1))


class Swatch(QToolButton):
    """Квадратик палитры: щелчок — взять, правая кнопка — убрать."""
    taken = pyqtSignal(str)
    removed = pyqtSignal(str)

    def __init__(self, color):
        super().__init__()
        self.color = color
        self.setFixedSize(24, 24)
        self.setToolTip(color)
        self.setStyleSheet(f"Swatch {{ background: {color}; border: 1px solid rgba(128,128,128,120); border-radius: 4px; }}")
        self.clicked.connect(lambda: self.taken.emit(self.color))

    def contextMenuEvent(self, e):
        self.removed.emit(self.color)
        e.accept()


class Dropper(QWidget):
    """Пипетка: ложится поверх окна редактора, щелчок берёт цвет из-под мыши. Esc — передумали."""
    picked = pyqtSignal(QColor)

    def __init__(self, window):
        self.picture: QImage = window.grab().toImage()
        super().__init__(window)
        self.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        self.setGeometry(window.rect())
        self.setCursor(Qt.CursorShape.CrossCursor)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.show()
        self.raise_()
        self.setFocus()

    def color_at(self, pos):
        k = self.picture.devicePixelRatio()
        x, y = int(pos.x() * k), int(pos.y() * k)
        return self.picture.pixelColor(x, y) if self.picture.valid(x, y) else QColor()

    def mousePressEvent(self, e):
        color = self.color_at(e.position())
        self.close()
        if e.button() == Qt.MouseButton.LeftButton and color.isValid():
            self.picked.emit(color)

    def keyPressEvent(self, e):
        if e.key() == Qt.Key.Key_Escape:
            self.close()
