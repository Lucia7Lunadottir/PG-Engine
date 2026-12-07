"""Папки проекта, как в Unity: Assets — всё, что делает человек, ProjectSettings — настройки, Library — кэш.

Внутри редактора «проект» — это папка Assets, поэтому пути в сценах от раскладки не зависят.
Старый проект без Assets тоже работает: у него всё в одной папке, а кэш в .pg.
"""
import json
import os
from pathlib import Path
import re

ASSETS, SETTINGS, LIBRARY, OLD_LIBRARY = "Assets", "ProjectSettings", "Library", ".pg"
MARK = f"{SETTINGS}/Project.pgproject"          # отличает наш проект от проекта Unity: у него такие же папки
STAYS = ("Game.csproj", "Game.slnx")            # остаётся в корне
TO_SETTINGS = ("Input.pginput", "Layers.pglayers")
IGNORE = "/Library/\n/.pg/\n/Build/\n"


def is_new(project):
    """project — папка Assets нашего проекта."""
    project = Path(project)
    return project.name == ASSETS and (project.parent / MARK).exists()


def content(folder):
    """Папку выбрал человек: где лежат файлы игры."""
    folder = Path(folder)
    return folder / ASSETS if (folder / MARK).exists() else folder


def root(project):
    return Path(project).parent if is_new(project) else Path(project)


def settings(project):
    return root(project) / SETTINGS if is_new(project) else Path(project)


def library(project):
    return root(project) / (LIBRARY if is_new(project) else OLD_LIBRARY)


def library_name(project):
    return LIBRARY if is_new(project) else OLD_LIBRARY


def prepare(folder):
    """Папки нового проекта. Возвращает папку Assets."""
    folder = Path(folder)
    for name in (ASSETS, SETTINGS, LIBRARY):
        (folder / name).mkdir(parents=True, exist_ok=True)
    if not (folder / MARK).exists():
        (folder / MARK).write_text(json.dumps({"format": 1, "name": folder.name}, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    if not (folder / ".gitignore").exists():
        (folder / ".gitignore").write_text(IGNORE, encoding="utf-8")
    return folder / ASSETS


def can_migrate(folder):
    folder = Path(folder)
    return folder.is_dir() and not is_new(folder) and not (folder / MARK).exists() and not any((folder / name).exists() for name in (ASSETS, SETTINGS, LIBRARY))


def migrate(folder):
    """Перенести старый проект. Файлы не копируются и не удаляются, а переезжают; при сбое возвращаются на место."""
    folder = Path(folder)
    if not can_migrate(folder):
        raise ValueError("project is already migrated")
    entries = sorted(p for p in folder.iterdir() if not p.name.startswith(".") and p.name not in STAYS)
    for name in (ASSETS, SETTINGS, LIBRARY):
        (folder / name).mkdir()
    moved = []
    try:
        for path in entries:
            target = folder / (SETTINGS if path.name in TO_SETTINGS else ASSETS) / path.name
            os.rename(path, target)
            moved.append((path, target))
        changed = {path: path.read_text(encoding="utf-8") for path in (folder / "Game.csproj", folder / ASSETS / "Editor/Editor.csproj") if path.exists()}
        try:
            for path, text in changed.items():
                path.write_text(rewritten(text), encoding="utf-8")
            prepare(folder)
        except OSError:
            for path, text in changed.items():
                path.write_text(text, encoding="utf-8")
            raise
    except OSError:
        for path, target in reversed(moved):
            os.rename(target, path)
        for name in (ASSETS, SETTINGS, LIBRARY):
            (folder / name).rmdir() if not any((folder / name).iterdir()) else None
        raise
    return folder / ASSETS


def rewritten(text):
    """Пути внутри файла проекта C#."""
    text = text.replace('"../.pg/', f'"../../{LIBRARY}/').replace(">../.pg/", f">../../{LIBRARY}/")
    text = re.sub(r'(["> ;])\.pg/', rf"\1{LIBRARY}/", text)
    return re.sub(r'="Scripts/', f'="{ASSETS}/Scripts/', text)
