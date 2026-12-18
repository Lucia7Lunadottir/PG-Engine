"""Превью узлов Shader Graph: когда их пересчитать и показывать ли. Картинки кладутся файлами в кэш — окно графа на C#
показывает их по пути (как миниатюры в «Проекте»)."""
import atexit
import shutil
import tempfile
from pathlib import Path
from time import monotonic

from PyQt6.QtCore import QObject, QSettings, QTimer, pyqtSignal

from ..core.assets import graph_preview

KEY = "graph/previews"
# мс: после правки; между кадрами, если в графе есть время
SOON = 60
TICK = 100
MOVING = {"Time", "Tiling"}


class GraphPreviews(QObject):
    changed = pyqtSignal()              # картинки другие: окну — перечитать

    def __init__(self, parent, shown, file, visible):
        """shown — GraphShown раздела; file — функция: открытый файл; visible — функция: видна ли вкладка графа."""
        super().__init__(parent)            # живёт, пока жива связка графа: таймер не сработает после закрытия окна
        self.shown = shown
        self.file = file
        self.visible = visible
        self.project = None
        self.textures = graph_preview.Textures()
        self.settings = QSettings("PG Engine", "Editor")
        self.on = self.settings.value(KEY, True, type=bool)
        self.born = monotonic()
        self.pictures = {}              # id узла -> файл картинки
        self.round = 0                  # номер пересчёта: в имени файла, иначе окно показало бы картинку из своего кэша
        self.later = QTimer(self)
        self.later.setSingleShot(True)
        self.later.timeout.connect(self.refresh)
        shown.doc.changed.connect(lambda section, _ids: section == shown.section and self.soon())
        shown.doc.loaded.connect(self.soon)
        # своя папка у каждого запущенного редактора: второй редактор (или тесты) не сотрёт картинки первого
        self.folder = Path(tempfile.mkdtemp(prefix="pg-graph-previews-"))
        atexit.register(shutil.rmtree, self.folder, True)

    def soon(self):
        if not self.later.isActive():
            self.later.start(SOON)

    def turn(self, on):
        """Галочка «Превью»: запомнить и пересчитать."""
        self.on = bool(on)
        self.settings.setValue(KEY, self.on)
        self.refresh()

    def refresh(self):
        """Пересчитать картинки всех узлов открытого графа и записать их в кэш."""
        old = set(self.pictures.values())
        self.pictures = self._drawn() if self.on else {}
        for path in old - set(self.pictures.values()):
            Path(path).unlink(missing_ok=True)
        self.changed.emit()

    def _drawn(self):
        records = self.shown.records(self.file())
        graph = graph_preview.GraphPreview(records, self.project, self.textures, time=monotonic() - self.born)
        self.round += 1
        self.folder.mkdir(parents=True, exist_ok=True)
        pictures = {}
        for item_id in records:
            image = graph.image(item_id) if item_id in graph.nodes else None
            if image is None:
                continue
            path = self.folder / f"{item_id}-{self.round}.png"
            if image.save(str(path)):
                pictures[item_id] = str(path)
        if self.visible() and any(record["type"] in MOVING for record in records.values()):
            self.later.start(TICK)              # в графе есть время: картинки живые
        return pictures
