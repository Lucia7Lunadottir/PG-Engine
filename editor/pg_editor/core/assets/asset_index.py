"""Указатель файлов проекта: постоянный номер из паспорта (.meta) -> где файл лежит сейчас.

Файл переложили не в редакторе (файловым менеджером): номер тот же, путь другой — значит, перенесли,
и ссылки исправляются так же, как при переименовании в «Проекте» (app/renames.py).
Переложили без паспорта — файл узнаётся по имени и размеру, а паспорт заводится на новом месте со старым номером.
"""
import json
from pathlib import Path
import re

from . import asset_meta
from .. import layout
from ..document import write_file
from ..search import TYPE_OF

FILE = "assets.json"                                    # в Library: что где лежало в прошлый раз
UNITY_GUID = re.compile(r"^guid:\s*([0-9a-fA-F]+)\s*$", re.M)


def guid_of(asset):
    """Номер из паспорта: наш JSON или паспорт Unity (YAML). None — паспорта нет."""
    meta = asset_meta.path_of(asset)
    if not meta.exists():
        return None
    guid = asset_meta.read(asset).get("guid")
    if isinstance(guid, str):
        return guid
    try:
        found = UNITY_GUID.search(meta.read_text(encoding="utf-8", errors="replace"))
    except OSError:
        return None
    return found.group(1) if found else None


def files(project):
    """Файлы проекта, на которые бывают ссылки (по расширению), без скрытых папок и паспортов."""
    project = Path(project)
    for path in project.rglob("*"):
        inside = path.relative_to(project)
        if path.suffix[1:].lower() in TYPE_OF and not any(part.startswith(".") for part in inside.parts) and path.is_file():
            yield path, inside.as_posix()


class AssetIndex:
    def __init__(self, project):
        self.project = Path(project)
        self.file = layout.library(self.project) / FILE

    def _known(self):
        try:
            raw = json.loads(self.file.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            return {}
        return raw if isinstance(raw, dict) else {}

    def moves(self):
        """Что переложили с прошлого раза: [(прежний путь, новый)] от папки проекта. Указатель обновляется."""
        known = self._known()
        now = {}
        loose = {}
        for path, inside in files(self.project):
            guid = guid_of(path)
            if guid is None:
                loose[(path.name, path.stat().st_size)] = path       # без паспорта: узнаем по имени и размеру
            else:
                now[guid] = {"path": inside, "size": path.stat().st_size}
        found = []
        for guid, was in known.items():
            old = was.get("path", "")
            if guid in now:
                if now[guid]["path"] != old and not (self.project / old).exists():
                    found.append((old, now[guid]["path"]))
            elif not (self.project / old).exists() and (twin := loose.pop((Path(old).name, was.get("size")), None)):
                asset_meta.write(twin, guid=guid)                   # паспорт на новом месте, номер прежний
                now[guid] = {"path": twin.relative_to(self.project).as_posix(), "size": was.get("size")}
                found.append((old, now[guid]["path"]))
        for path in loose.values():                                # новые файлы получают паспорт и номер
            now[asset_meta.write(path)["guid"]] = {"path": path.relative_to(self.project).as_posix(), "size": path.stat().st_size}
        self.file.parent.mkdir(parents=True, exist_ok=True)
        write_file(self.file, now)
        return found
