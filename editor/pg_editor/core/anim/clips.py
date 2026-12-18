"""Какие анимации есть в проекте: файлы .anim из Unity и клипы внутри .glb."""
from pathlib import Path

from ..assets import glb

ANIM = (".anim", ".pganim")
MODEL = ".glb"
_known = {}                     # файл -> (время, названия клипов): модели большие, читаем один раз


def _names(path):
    stamp = path.stat().st_mtime_ns
    if path not in _known or _known[path][0] != stamp:
        try:
            names = glb.animations(path)
        except (OSError, ValueError):
            names = []
        _known[path] = stamp, names
    return _known[path][1]


def in_file(project, path):
    """Клипы одного файла так, как их называют компоненты."""
    path = Path(path)
    key = path.relative_to(project).as_posix()
    if path.suffix.lower() in ANIM:
        return [key]
    return [f"{key}#{name}" for name in _names(path)] if path.suffix.lower() == MODEL else []


def in_project(project):
    project = Path(project)
    files = sorted(path for path in project.rglob("*") if path.suffix.lower() in (*ANIM, MODEL)
                   and not any(part.startswith(".") for part in path.relative_to(project).parts))
    return [clip for path in files for clip in in_file(project, path)]


def title(clip):
    """Как показать человеку."""
    file, _, name = clip.partition("#")
    return f"{name}  ({Path(file).name})" if name else Path(file).stem
