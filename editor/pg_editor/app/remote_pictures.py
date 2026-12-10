"""Картинки для новых «Свойств» (PG.Editor/Inspector): шарик материала. Её 11.12: «новые свойства не показывают превью
у материалов в MeshRenderer».

Окно «Свойств» раскладывает движок, а рисует редактор — картинки в нём это пути к файлам. Поэтому шарик рисуем здесь
(core/assets/material_preview.py), кладём в кэш и отдаём путь. Имя файла — от значений материала: поправили цвет —
новое имя, и «Свойства» сами видят, что картинка другая; те же значения — тот же файл, второй раз не рисуем."""
import hashlib
import json
from pathlib import Path

from PyQt6.QtCore import QStandardPaths

from ..core.assets import material_preview
from .remote_base import RemoteError, command

SIZE = 96


def folder():
    base = QStandardPaths.writableLocation(QStandardPaths.StandardLocation.CacheLocation) or str(Path.home() / ".cache/pg-engine")
    path = Path(base) / "material-balls"
    path.mkdir(parents=True, exist_ok=True)
    return path


class PictureCommands:
    @command
    def material_picture(self, key):
        """Picture of a material (a .pgmat path from the project folder), with values as edited right now: an absolute .png path."""
        project = self.window.workspace.project
        path = Path(project or ".") / key
        values = self.doc.data["materials"].get(key)
        if values is None:
            if not path.is_file():
                raise RemoteError(f"no material {key}")
            values = json.loads(path.read_text(encoding="utf-8"))
        name = hashlib.sha1(f"{path.resolve()}|{json.dumps(values, sort_keys=True)}".encode()).hexdigest()[:20]
        out = folder() / f"{name}.png"
        if not out.exists():
            material_preview.ball(values, path, size=SIZE).save(str(out))
        return str(out)
