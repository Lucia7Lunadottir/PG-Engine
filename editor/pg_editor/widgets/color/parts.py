"""Из чего собрано окошко цвета: поле, полоска оттенков, ползунок, квадратики палитры, пипетка."""
from PyQt6.QtCore import QPointF, QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QColor, QImage, QLinearGradient, QPainter, QPen
from PyQt6.QtWidgets import QHBoxLayout, QLabel, QSpinBox, QToolButton, QWidget


def hsv(hue, saturation, brightness):
    """Цвет из оттенка, насыщенности и яркости (каждое 0…1)."""
    return QColor.fromHsvF(min(max(hue, 0.0), .9999), min(max(saturation, 0.0), 1.0), min(max(brightness, 0.0), 1.0))


class _Dragged(QWidget):
    """Куда нажали или потянули — туда и выбор. Место — доли от нуля до единицы."""
    moved = pyqtSignal(float, float)

    def _at(self, event):
        """Где мышь в долях ширины и высоты (0…1) — сигналом moved."""
        part = lambda at, size: min(1.0, max(0.0, at / max(1, size - 1)))     # noqa: E731
        self.moved.emit(part(event.position().x(), self.width()), part(event.position().y(), self.height()))

    def mousePressEvent(self, event):
        """Нажали левой — взять цвет в этой точке."""
        if event.button() == Qt.MouseButton.LeftButton:
            self._at(event)

    def mouseMoveEvent(self, event):
        """Тянут с нажатой левой — брать цвет по ходу."""
        if event.buttons() & Qt.MouseButton.LeftButton:
            self._at(event)


class ShadeField(_Dragged):
    """Вправо — сочнее, вверх — светлее."""

    def __init__(self):
        super().__init__()
        self.hue = 0.0
        self.s = 0.0
        self.v = 1.0
        self.setFixedHeight(180)
        self.setCursor(Qt.CursorShape.CrossCursor)

    def show_color(self, hue, saturation, brightness):
        """Показать оттенок поля и кружок на месте насыщенности и яркости."""
        self.hue = hue
        self.s = saturation
        self.v = brightness
        self.update()

    def paintEvent(self, _event):
        """Квадрат: вправо насыщеннее, вверх ярче; кружок — выбранный цвет."""
        painter = QPainter(self)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        across = QLinearGradient(0, 0, self.width(), 0)
        across.setColorAt(0, QColor("white"))
        across.setColorAt(1, hsv(self.hue, 1, 1))
        painter.fillRect(self.rect(), across)
        down = QLinearGradient(0, 0, 0, self.height())
        down.setColorAt(0, QColor(0, 0, 0, 0))
        down.setColorAt(1, QColor("black"))
        painter.fillRect(self.rect(), down)
        at = QPointF(self.s * (self.width() - 1), (1 - self.v) * (self.height() - 1))
        for color, size in (("black", 8), ("white", 7)):
            painter.setPen(QPen(QColor(color), 2))
            painter.drawEllipse(at, size, size)


class HueStrip(_Dragged):
    """Полоска оттенков (радуга): щелчок или перетаскивание выбирает оттенок."""
    def __init__(self):
        super().__init__()
        self.hue = 0.0
        self.setFixedHeight(20)

    def show_hue(self, hue):
        """Поставить метку на этот оттенок."""
        self.hue = hue
        self.update()

    def paintEvent(self, _event):
        """Радуга и метка выбранного оттенка."""
        painter = QPainter(self)
        rainbow = QLinearGradient(0, 0, self.width(), 0)
        for step in range(7):
            rainbow.setColorAt(step / 6, hsv(step / 6, 1, 1))
        painter.fillRect(self.rect(), rainbow)
        x = self.hue * (self.width() - 1)
        painter.setPen(QPen(QColor("black"), 1))
        painter.setBrush(QColor("white"))
        painter.drawRect(QRectF(x - 3, 0, 6, self.height() - 1))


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
        row = QHBoxLayout(self)
        label = QLabel(name)
        row.setContentsMargins(0, 0, 0, 0)
        label.setFixedWidth(14)
        for widget, stretch in ((label, 0), (self.bar, 1), (self.box, 0)):
            row.addWidget(widget, stretch)
        self.box.valueChanged.connect(self.changed)
        self.bar.moved.connect(lambda x, _y: self.box.setValue(round(x * most)))

    def show_value(self, value):
        """Показать число канала, не отправляя правку, и перерисовать его полоску."""
        self.box.blockSignals(True)
        self.box.setValue(value)
        self.box.blockSignals(False)
        self.bar.update()


class _Bar(_Dragged):
    """Полоска канала (R, G, B, A…): от нуля до максимума при остальных каналах как сейчас."""
    def __init__(self, owner):
        super().__init__()
        self.owner = owner
        self.setFixedHeight(16)

    def paintEvent(self, _event):
        """Нарисовать полоску канала и метку на его значении."""
        painter = QPainter(self)
        fill = QLinearGradient(0, 0, self.width(), 0)
        for step in range(7):
            fill.setColorAt(step / 6, self.owner.ends(step / 6))
        painter.fillRect(self.rect(), fill)
        x = self.owner.box.value() / self.owner.most * (self.width() - 1)
        painter.setPen(QPen(QColor("black"), 1))
        painter.setBrush(QColor("white"))
        painter.drawRect(QRectF(x - 2, 0, 4, self.height() - 1))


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

    def contextMenuEvent(self, event):
        """Правая кнопка по квадратику — убрать цвет из палитры."""
        self.removed.emit(self.color)
        event.accept()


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
        """Цвет снимка окна в этой точке (с учётом масштаба экрана) или пустой цвет за краем."""
        pixel_ratio = self.picture.devicePixelRatio()
        x = int(pos.x() * pixel_ratio)
        y = int(pos.y() * pixel_ratio)
        return self.picture.pixelColor(x, y) if self.picture.valid(x, y) else QColor()

    def mousePressEvent(self, event):
        """Щёлкнули — взять цвет под мышью (левой кнопкой) и закрыть пипетку."""
        color = self.color_at(event.position())
        self.close()
        if event.button() == Qt.MouseButton.LeftButton and color.isValid():
            self.picked.emit(color)

    def keyPressEvent(self, event):
        """Escape — закрыть пипетку без цвета."""
        if event.key() == Qt.Key.Key_Escape:
            self.close()
