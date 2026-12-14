"""Маленькие картинки вместо значков: текстуры и материалы видно прямо в «Проекте»."""
import json
from pathlib import Path

from PyQt6.QtCore import QObject, QRunnable, QSize, Qt, QThreadPool, pyqtSignal
from PyQt6.QtGui import QIcon, QImage, QImageReader, QPixmap

from ..core.assets import material_preview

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
    """Шарик из этого материала: с картинкой, свечением и шейдером."""
    return material_preview.ball(json.loads(Path(path).read_text(encoding="utf-8")), path, size=SIZE)


class _Signals(QObject):
    ready = pyqtSignal(str, QImage)


class _Job(QRunnable):
    def __init__(self, path, signals):
        super().__init__()
        self.path = path
        self.signals = signals

    def run(self):
        try:
            image = (_ball if Path(self.path).suffix[1:].lower() in MATERIALS else _picture)(self.path)
            self.signals.ready.emit(self.path, image)
        except (OSError, ValueError, TypeError, AttributeError, RuntimeError, LookupError):     # испорченный файл останется со значком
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
        path = info.filePath()
        stamp = info.lastModified().toMSecsSinceEpoch()
        old = self.known.get(path)
        if old is None or old[0] != stamp:
            self.known[path] = stamp, old[1] if old else None
            self.pool.start(_Job(path, self.signals))
        return self.known[path][1]

    def _done(self, path, image):
        if not image.isNull() and path in self.known:
            self.known[path] = self.known[path][0], QIcon(QPixmap.fromImage(image))
            self.ready.emit(path)
