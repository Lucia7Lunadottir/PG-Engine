"""Паспорт файла проекта: Pony.glb -> Pony.glb.meta.

Внутри постоянный номер (guid) и настройки импорта. Файл переименовали в редакторе — паспорт едет с ним,
а все ссылки в сценах, материалах и анимациях исправляются.
"""
import json
from pathlib import Path
import uuid

from ..document import write_file

SUFFIX = ".meta"
LINKING = (".pgscene", ".pgprefab", ".pgdata", ".pgmat", ".pgshader", ".pgvfx", ".pgcontroller", ".pgtimeline", ".meta")       # где бывают ссылки на другие файлы


def path_of(asset):
    return Path(f"{asset}{SUFFIX}")


def read(asset):
    """{"guid", "import": {...}, ...}; испорченный или пропавший паспорт — пустой."""
    try:
        raw = json.loads(path_of(asset).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        raw = {}
    return raw if isinstance(raw, dict) else {}


def write(asset, **parts):
    """Дописать части паспорта. Номер даётся один раз и навсегда."""
    meta = {**read(asset), **parts}
    if not isinstance(meta.get("guid"), str):
        meta["guid"] = uuid.uuid4().hex
    write_file(path_of(asset), meta)
    return meta


def relinked(value, old, new):
    """Копия данных, где путь old заменён на new. Понимает и «файл#клип», и файлы внутри переименованной папки."""
    if isinstance(value, dict):
        return {relinked(key, old, new): relinked(item_value, old, new) for key, item_value in value.items()}
    if isinstance(value, list):
        return [relinked(item, old, new) for item in value]
    if isinstance(value, str) and (value == old or value.startswith((f"{old}#", f"{old}/"))):
        return new + value[len(old):]
    return value


def relink_files(project, old, new, skip=()):
    """Исправить ссылки в файлах проекта. Возвращает изменённые."""
    changed = []
    for path in Path(project).rglob("*"):
        if path.suffix not in LINKING or path in skip or any(part.startswith(".") for part in path.relative_to(project).parts):
            continue
        try:
            before = json.loads(path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            continue
        after = relinked(before, old, new)
        if after != before:
            write_file(path, after)
            changed.append(path)
    return changed
