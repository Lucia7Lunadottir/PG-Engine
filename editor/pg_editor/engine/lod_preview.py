"""Полоса уровней LOD в «Свойствах» модели (engine/src/PG.Editor/Inspector/LodBar.cs): снимки и треугольники каждого
уровня по нынешним настройкам модели. Считает движок (`PG.EditorHost.dll --lod-shots`, LodShots.cs) — тем же упрощением,
что при загрузке, — в фоне: окно не ждёт. Готово — сигнал ready, окна перечитывают (её 17.12: «LOD настроить невозможно»)."""
import hashlib
import json
from pathlib import Path

from PyQt6.QtCore import QObject, QProcess, pyqtSignal

from ..core.log import log
from .process import HOST

FOLDER = Path.home() / ".cache" / "pg-engine" / "lods"
KEEP = 200                      # снимков в папке: дальше старые прочь


class LodPreview(QObject):
    ready = pyqtSignal()

    def __init__(self):
        super().__init__()
        self.known = {}             # отпечаток (модель + настройки) → ответ движка
        self.process = None
        self.asked = None           # (отпечаток, модель, настройки) — что считается сейчас
        self.waiting = None         # что попросили, пока считалось другое: только последнее

    def get(self, model, settings):
        """Готовый ответ или None (тогда расчёт уже идёт, ответ — по сигналу ready)."""
        stamp = hashlib.sha256((str(model) + json.dumps(settings, sort_keys=True)).encode()).hexdigest()[:16]
        if stamp in self.known:
            return self.known[stamp]
        if self.process is None:
            self._start(stamp, model, settings)
        elif self.asked[0] != stamp:
            self.waiting = (stamp, model, settings)
        return None

    def _start(self, stamp, model, settings):
        FOLDER.mkdir(parents=True, exist_ok=True)
        given = FOLDER / f"{stamp}.json"
        given.write_text(json.dumps(settings), encoding="utf-8")
        self.asked = (stamp, model, settings)
        self.process = QProcess(self)
        self.process.finished.connect(lambda code, _s: self._finished(code))
        self.process.start("dotnet", [str(HOST), "--lod-shots", str(model), str(FOLDER), str(given)])

    def _finished(self, code):
        out = bytes(self.process.readAllStandardOutput()).decode(errors="replace")
        said = bytes(self.process.readAllStandardError()).decode(errors="replace").strip()
        self.process.deleteLater()
        self.process = None
        stamp = self.asked[0]
        line = next((splitline for splitline in (out + "\n" + said).splitlines() if splitline.startswith("LODS ")), "")     # движок пишет в stderr: stdout — разговор с редактором
        try:
            self.known[stamp] = json.loads(line[5:]) if code == 0 and line else {"error": "lod.failed"}
        except ValueError:
            self.known[stamp] = {"error": "lod.failed"}
        if "error" in self.known[stamp]:
            log.error(f"LOD {self.asked[1]}: {said[-1500:] or code}")
        (FOLDER / f"{stamp}.json").unlink(missing_ok=True)
        _tidy()
        if self.waiting:
            self._start(*self.waiting)
            self.waiting = None
        self.ready.emit()


def _tidy():
    pictures = sorted(FOLDER.glob("*.png"), key=lambda path: path.stat().st_mtime)
    for old in pictures[:-KEEP]:
        old.unlink(missing_ok=True)
