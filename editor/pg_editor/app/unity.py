"""Префабы Unity в наш проект: бросили файл или целую папку — появились .pgprefab."""
from pathlib import Path

from ..core import prefab_files, unity_prefab
from ..core.document import write_file
from ..kit import tr
from ..panels.console.panel import log


def is_unity(path):
    return Path(path).suffix.lower() == unity_prefab.SUFFIX


def expanded(paths):
    """Файлы как есть, а из папок — только префабы Unity."""
    for path in map(Path, paths):
        yield from sorted(path.rglob(f"*{unity_prefab.SUFFIX}")) if path.is_dir() else (path,)


def bring(project, path, folder=None):
    """Перевести в папку folder. Уже переведённый не трогаем: в нём могут быть правки. None — не вышло."""
    path = Path(path)
    target = (Path(folder) if folder else Path(project) / prefab_files.FOLDER) / f"{path.stem.strip()}{prefab_files.SUFFIX}"
    if target.exists():
        return target
    try:
        content, lost = unity_prefab.convert(path, project)
        target.parent.mkdir(parents=True, exist_ok=True)
        write_file(target, {"format": prefab_files.FORMAT, **content})
    except (OSError, ValueError) as error:
        log.warning("%s %s: %s", tr("unity.bad"), path.name, error)
        return None
    log.info("%s %s", tr("unity.done"), target.name)
    if lost:
        log.warning("%s %s", tr("unity.lost"), ", ".join(sorted(lost)))
    return target
