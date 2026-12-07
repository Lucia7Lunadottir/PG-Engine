"""Маленькие картинки вместо значков: текстуры и материалы видно прямо в «Проекте»."""
import json
from pathlib import Path

from PyQt6.QtCore import QObject, QPointF, QRunnable, QSize, Qt, QThreadPool, pyqtSignal
from PyQt6.QtGui import QColor, QIcon, QImage, QImageReader, QPainter, QPixmap, QRadialGradient

SIZE = 96
PICTURES = {"png", "jpg", "jpeg", "bmp", "tga"}
MATERIALS = {"pgmat"}


def _picture(path):
    reader = QImageReader(str(path))
    size = reader.size()
    if size.isValid() and max(size.width(), size.height()) > SIZE:
        reader.setScaledSize(size.scaled(QSize(SIZE, SIZE), Qt.AspectRatioMode.KeepAspectRatio))
    return reader.read()


def _ball(path):
    """Шарик цвета материала. Текстура ложится на него кругом."""
    values = json.loads(Path(path).read_text(encoding="utf-8"))
    image = QImage(SIZE, SIZE, QImage.Format.Format_ARGB32_Premultiplied)
    image.fill(Qt.GlobalColor.transparent)
    p = QPainter(image)
    p.setRenderHint(QPainter.RenderHint.Antialiasing)
    color = QColor(values.get("Color", "#ffffff"))
    p.setPen(Qt.PenStyle.NoPen)
    p.setBrush(color)
    p.drawEllipse(6, 6, SIZE - 12, SIZE - 12)
    light = QRadialGradient(QPointF(SIZE * .36, SIZE * .32), SIZE * .62)
    shine = round(200 * (1 - min(1.0, max(0.0, float(values.get("Roughness", .6))))))
    light.setColorAt(0, QColor(255, 255, 255, shine))
    light.setColorAt(.35, QColor(255, 255, 255, 0))
    light.setColorAt(1, QColor(0, 0, 0, 150))
    p.setBrush(light)
    p.drawEllipse(6, 6, SIZE - 12, SIZE - 12)
    p.end()
    return image


class _Signals(QObject):
    ready = pyqtSignal(str, QImage)


class _Job(QRunnable):
    def __init__(self, path, signals):
        super().__init__()
        self.path, self.signals = path, signals

    def run(self):
        try:
            image = (_ball if Path(self.path).suffix[1:].lower() in MATERIALS else _picture)(self.path)
            self.signals.ready.emit(self.path, image)
        except (OSError, ValueError, TypeError, AttributeError, RuntimeError):     # испорченный файл останется со значком
            pass


class Thumbnails(QObject):
    """Читает файлы в другом потоке: большая папка не подвешивает редактор."""
    ready = pyqtSignal(str)

    def __init__(self, parent=None):
        super().__init__(parent)
        self.pool, self.known, self.signals = QThreadPool(self), {}, _Signals()
        self.pool.setMaxThreadCount(2)
        self.signals.ready.connect(self._done)

    def icon(self, info):
        """QIcon или None, пока картинка не готова."""
        if info.suffix().lower() not in PICTURES | MATERIALS:
            return None
        path, stamp = info.filePath(), info.lastModified().toMSecsSinceEpoch()
        old = self.known.get(path)
        if old is None or old[0] != stamp:
            self.known[path] = stamp, old[1] if old else None
            self.pool.start(_Job(path, self.signals))
        return self.known[path][1]

    def _done(self, path, image):
        if not image.isNull() and path in self.known:
            self.known[path] = self.known[path][0], QIcon(QPixmap.fromImage(image))
            self.ready.emit(path)
