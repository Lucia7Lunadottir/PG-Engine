"""Что окно «Проект» показывает (само окно — на C#: engine/src/PG.Editor/ProjectFiles): папки слева и файлы справа — с готовыми
именами и картинками. Окна на C# показывают картинки по пути к файлу, поэтому значок и миниатюра здесь — файлы в кэше."""
import base64
import hashlib
from pathlib import Path

from PyQt6.QtCore import QObject, QThreadPool, pyqtSignal
from PyQt6.QtGui import QImage

from ..core import graph_kinds
from ..widgets import icons
from ..widgets.file_icons import BY_SUFFIX, COLORS
from ..widgets.thumbnails import MATERIALS, PICTURES, _Job, _Signals

SERVICE = (".meta", ".pgmodel")             # паспорта файлов нужны движку, а не глазам
OWN = (".cs", ".pgmat", ".pgshader", ".pgsl", ".pgvfx", ".pgscene", ".pgprefab", ".pganim", ".anim", ".pgcontroller", ".pgpanel", ".pgtimeline")     # вид понятен по значку, расширение не нужно
THUMBS = Path.home() / ".cache/pg-engine/thumbs"
SORTS = ("name", "type", "date")


def visible(path):
    """Показывать ли файл: скрытые и служебные — нет."""
    return not path.name.startswith(".") and not path.name.endswith(SERVICE)


def title(path):
    """Имя, как его видно: у своих файлов — без расширения."""
    return path.stem if path.is_file() and path.suffix.lower() in OWN else path.name


def entries(folder):
    """Видимые файлы и папки одной папки; папки нет или её не прочитать — пусто."""
    try:
        return [path for path in Path(folder).iterdir() if visible(path)]
    except OSError:
        return []


def ordered(paths, sort):
    """Папки первыми; дальше по имени, по виду (расширению) или по дате — новые сверху."""
    def stamp(path):
        try:
            return path.stat().st_mtime
        except OSError:
            return 0
    keys = {"name": lambda path: path.name.casefold(), "type": lambda path: (path.suffix.casefold(), path.name.casefold()), "date": lambda path: -stamp(path)}
    return sorted(paths, key=lambda path: (not path.is_dir(), keys.get(sort, keys["name"])(path)))


def found(root, text):
    """Поиск по всему проекту: файлы и папки, в имени которых есть искомое (без учёта регистра)."""
    wanted = text.casefold()
    return [path for path in Path(root).rglob("*") if wanted in path.name.casefold() and visible(path) and not any(part.startswith(".") for part in path.relative_to(root).parts)]


def has_files(folder):
    """В папке что-то есть, кроме паспортов и скрытого: тогда значок с листами, пустая — пустая."""
    return bool(entries(folder))


def icon(path):
    """Файл-картинка значка: по виду файла, в цвете темы."""
    if path.is_dir():
        name = "folder_full" if has_files(path) else "folder"
    else:
        name = BY_SUFFIX.get(path.suffix[1:].lower(), "sparkle" if graph_kinds.by_suffix(path.suffix) else "file")      # свой граф — как Shader Graph
    return icons.file(name, COLORS.get(name, COLORS["folder"] if name == "folder_full" else "text"))


MODELS = {"glb", "gltf", "pgprefab"}        # их превью снимает движок (Scene/ThumbnailMaker.cs)
SIDE = 128                                  # сторона превью модели в точках


class Thumbs(QObject):
    """Миниатюры текстур, материалов, моделей и префабов файлами в кэше. Картинки и материалы рисуются в другом потоке,
    модели и префабы снимает движок (её 16.12: «очень не хватает иконок превью»): большая папка не подвешивает редактор.
    Пока миниатюра не готова, у файла обычный значок; готова — сигнал ready, и окно перечитывает список."""
    ready = pyqtSignal()

    def __init__(self, parent=None):
        super().__init__(parent)
        self.engine = None                  # движок: снимает модели и префабы (use_engine)
        self.waiting = {}                   # путь от папки проекта → полный путь: просили у движка
        self.pool, self.asked, self.signals = QThreadPool(self), set(), _Signals()
        self.pool.setMaxThreadCount(2)
        self.signals.ready.connect(self._done)

    @staticmethod
    def place(path):
        """Где лежит миниатюра этого файла: имя — от пути и времени правки (поправили картинку — новая миниатюра)."""
        try:
            stamp = path.stat().st_mtime_ns
        except OSError:
            stamp = 0
        return THUMBS / f"{hashlib.sha1(f'{path}|{stamp}'.encode()).hexdigest()[:24]}.png"

    def of(self, path):
        """Путь к миниатюре или None: её нет у этого вида файлов или она ещё рисуется."""
        kind = path.suffix[1:].lower()
        if kind not in PICTURES | MATERIALS | MODELS:
            return None
        place = self.place(path)
        if place.exists():
            return str(place)
        if str(place) in self.asked:
            return None
        if kind in MODELS:
            return self._ask_engine(path, place)
        self.asked.add(str(place))
        self.pool.start(_Job(str(path), self.signals))
        return None

    def use_engine(self, engine):
        """Модели и префабы снимает движок; запустился — окно перечитает список и попросит."""
        self.engine = engine
        engine.thumbnail.connect(self._from_engine)
        engine.ready.connect(lambda _device: self.ready.emit())

    def _ask_engine(self, path, place):
        root = getattr(self.parent(), "root", None)
        if self.engine is None or not self.engine.alive or root is None:
            return None                     # движок ещё не готов — попросим, когда он запустится
        self.asked.add(str(place))
        key = relative(path, root)
        self.waiting[key] = path
        self.engine.send(type="thumbnail", file=key, size=SIDE)
        return None

    def _from_engine(self, message):
        path = self.waiting.pop(message.get("file", ""), None)
        if path is None or not message.get("rgba"):
            return
        side = int(message["size"])
        raw = base64.b64decode(message["rgba"])
        image = QImage(raw, side, side, side * 4, QImage.Format.Format_RGBA8888).copy()
        self._done(str(path), image)

    def forget(self, paths):
        """«Пересобрать превью»: стереть готовые миниатюры этих файлов (папка — всех внутри) и нарисовать заново."""
        for path in paths:
            for one in (file_path for file_path in path.rglob("*") if file_path.is_file()) if path.is_dir() else (path,):
                place = self.place(one)
                place.unlink(missing_ok=True)
                self.asked.discard(str(place))
        self.ready.emit()

    def _done(self, path, image):
        if image.isNull():
            return
        THUMBS.mkdir(parents=True, exist_ok=True)
        image.save(str(self.place(Path(path))))
        self.ready.emit()


# --- строки для окна ---------------------------------------------------------------------------------
def relative(path, root):
    """Путь от папки проекта, как его знает окно; сама папка проекта — пустая строка."""
    return "" if path == root else path.relative_to(root).as_posix()


def folder_rows(root, opened):
    """Дерево папок слева, только видимые строки: сама папка проекта первой, под раскрытыми — их папки по имени."""
    rows = []

    def add(folder, depth):
        kids = [path for path in ordered(entries(folder), "name") if path.is_dir()]
        is_open = depth == 0 or folder in opened
        rows.append({"path": relative(folder, root), "name": folder.name, "depth": depth, "open": is_open, "kids": bool(kids), "icon": icon(folder)})
        if is_open:
            for kid in kids:
                add(kid, depth + 1)
    add(root, 0)
    return rows


def file_rows(paths, root, thumbs):
    """Файлы и папки справа: путь, имя, как его видно, полное имя (для переименования), папка ли, картинка."""
    return [{"path": relative(path, root), "name": title(path), "full": path.name, "dir": path.is_dir(), "icon": thumbs.of(path) or icon(path),
             "where": relative(path.parent, root)} for path in paths]
