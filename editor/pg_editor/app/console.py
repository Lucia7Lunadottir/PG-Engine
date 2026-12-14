"""Сообщения «Консоли». Само окно — на C# (engine/src/PG.Editor/Console); здесь — что в нём показывать: сообщения журнала
редактора (core/log.py) с видом и временем, счётчики по видам, «свернуть повторы». Команды для окна — app/remote_console.py."""
from collections import Counter
import logging
import re
import time
from pathlib import Path

from PyQt6.QtCore import QObject, QSize, pyqtSignal

from ..core.log import log
from ..widgets.icons import picture
from .window_place import WindowPlace

LIMIT = 3000                # сколько сообщений помним
SHOWN = 300                 # сколько последних подходящих отдаём окну: больше в окне не прочитать, а рисовать — долго
KINDS = {"info": ("info", "subtext"), "warning": ("warning", "yellow"), "error": ("error", "red")}      # вид -> значок и цвет
ICONS = Path.home() / ".cache/pg-engine/icons"
PLACE = re.compile(r"((?:[\w./ -]+/)?[\w.-]+\.cs):(?:line )?(\d+)")       # файл и строка в тексте ошибки


def kind_of(level):
    return "error" if level >= logging.ERROR else "warning" if level >= logging.WARNING else "info"


class _Handler(logging.Handler):
    """Сообщение журнала → сигнал: он безопасно доставит его из любого потока."""

    def __init__(self, link):
        super().__init__()
        self.link = link

    def emit(self, record):
        try:
            self.link.heard.emit(record.getMessage(), record.levelno)
        except RuntimeError:            # окно уже закрыто
            pass


class ConsoleLink(QObject):
    heard = pyqtSignal(str, int)        # сообщение журнала и его уровень (из любого потока)
    written = pyqtSignal(str, str)      # уровень, текст — пульту и тестам
    open_code = pyqtSignal(str, int)    # файл, строка: двойной щелчок по сообщению с местом в коде
    changed = pyqtSignal()              # сообщений стало больше или их очистили: окну — перечитать

    def __init__(self, parent=None):
        super().__init__(parent)
        self.lines = []                 # {"n", "time", "kind", "text", "count"}
        self.counts = Counter()
        self.collapse = False           # одинаковые сообщения подряд — одной строкой со счётчиком
        self.number = 0
        self.icons = {}
        self.host = WindowPlace()       # место в окне редактора, куда встанет окно на C#
        self.heard.connect(self._append)
        self.handler = _Handler(self)
        log.addHandler(self.handler)
        log.setLevel(logging.INFO)

    def close(self):
        log.removeHandler(self.handler)

    def _append(self, message, level):
        kind = kind_of(level)
        self.counts[kind] += 1
        last = self.lines[-1] if self.lines else None
        if self.collapse and last and last["text"] == message:
            last["count"] += 1
        else:
            self.number += 1
            self.lines.append({"n": self.number, "time": time.strftime("%H:%M:%S"), "kind": kind, "text": message, "count": 1})
            del self.lines[:-LIMIT]
        self.written.emit(logging.getLevelName(level).lower(), message)
        self.changed.emit()

    def clear(self):
        self.lines.clear()
        self.counts.clear()
        self.changed.emit()

    def texts(self):
        """Тексты всех сообщений по порядку."""
        return [line["text"] for line in self.lines]

    def icon(self, kind):
        """Файл картинки значка вида сообщения (в цвете темы); рисуется один раз."""
        shown = picture(*KINDS[kind])
        key = (kind, shown.cacheKey())
        if key not in self.icons:
            ICONS.mkdir(parents=True, exist_ok=True)
            path = ICONS / f"console-{kind}-{shown.cacheKey()}.png"
            if not path.exists():
                shown.pixmap(QSize(32, 32)).save(str(path))
            self.icons[key] = str(path)
        return self.icons[key]

    def shown(self, kinds, search):
        """Что показать окну: последние SHOWN сообщений выбранных видов, в которых есть search; счётчики — по всем."""
        wanted = search.strip().casefold()
        fits = [line for line in self.lines if line["kind"] in kinds and wanted in line["text"].casefold()]
        rows = [{"n": line["n"], "time": line["time"], "kind": line["kind"], "count": line["count"],
                 "line": line["text"].splitlines()[0] if line["text"] else ""} for line in fits[-SHOWN:]]
        return {"lines": rows, "hidden": max(0, len(fits) - SHOWN), "counts": {kind: self.counts[kind] for kind in KINDS},
                "icons": {kind: self.icon(kind) for kind in KINDS}, "collapse": self.collapse}

    def text_of(self, number):
        """Полный текст сообщения с этим номером; пусто — его уже нет."""
        return next((line["text"] for line in self.lines if line["n"] == number), "")

    def open(self, number):
        """Двойной щелчок: в тексте есть «Файл.cs:строка» — открыть код там."""
        if found := PLACE.search(self.text_of(number)):
            self.open_code.emit(found[1].strip(), int(found[2]))
