"""Настройки сборки игры: ProjectSettings/Build.pgbuild. Что из файлов проекта едет в сборку."""
import json
import os
from pathlib import Path

from . import layout
from .document import write_file

FILE = "Build.pgbuild"
LINUX, WINDOWS = "linux-x64", "win-x64"
TARGETS = (LINUX, WINDOWS)
SIZES = ((1280, 720), (1280, 800), (1920, 1080), (2560, 1440), (3840, 2160))
DEFAULTS = {"name": "", "company": "", "version": "1.0", "icon": "", "background": False, "protect": True, "target": LINUX, "folder": "", "scenes": [], "fullscreen": True, "width": 1920, "height": 1080, "vsync": True}
# это нужно, чтобы делать игру, а не чтобы играть
SOURCES = (".cs", ".blend", ".blend1", ".psd", ".kra", ".xcf", ".pgpanel", ".csproj", ".slnx")
WORKSHOP = ("Scripts", "Editor")


def load(project):
    """Испорченный или отсутствующий файл — обычные значения."""
    try:
        raw = json.loads((layout.settings(project) / FILE).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        raw = {}
    raw = raw if isinstance(raw, dict) else {}
    values = {k: raw[k] if type(raw.get(k)) is type(v) else v for k, v in DEFAULTS.items()}
    values["name"] = values["name"].strip() or layout.root(project).name
    values["target"] = values["target"] if values["target"] in TARGETS else LINUX
    values["folder"] = values["folder"] or str(layout.root(project) / "Build")
    known = all_scenes(project)
    chosen = [s for s in values["scenes"] if s in known]
    return {**values, "scenes": chosen or known[:1]}


def save(project, values):
    write_file(layout.settings(project) / FILE, values)


def all_scenes(project):
    project = Path(project)
    return sorted(p.relative_to(project).as_posix() for p in files(project) if p.suffix == ".pgscene")


def files(project):
    """Все файлы проекта, которые нужны игре."""
    for folder, inner, names in os.walk(project):
        top = Path(folder) == Path(project)
        inner[:] = sorted(n for n in inner if not n.startswith(".") and not (top and n in WORKSHOP))
        yield from (Path(folder) / n for n in sorted(names) if not n.startswith(".") and not n.lower().endswith(SOURCES))


def safe_name(name):
    """Имя, которое годится для файла на любой системе."""
    return "".join(c if c.isalnum() or c in " -_" else "_" for c in name).strip() or "Game"


def place(values):
    """Куда ляжет сборка: «Моя игра Linux»."""
    return Path(values["folder"]) / f"{safe_name(values['name'])} {'Windows' if values['target'] == WINDOWS else 'Linux'}"


def scene_name(path):
    """Имя для Scenes.Load."""
    return Path(path).stem


def is_ours(folder):
    """Это прошлая сборка: её можно заменить. Чужую папку трогать нельзя."""
    folder = Path(folder)
    return not folder.exists() or not any(folder.iterdir()) or any((folder / "Data" / n).is_file() for n in ("Game.json", "Game.pgpack")) and (folder / "Engine/PG.EditorHost.dll").is_file()
