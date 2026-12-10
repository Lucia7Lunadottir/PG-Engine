"""Префабы и сцены Unity в наш проект: бросили файл или целую папку — появились .pgprefab и .pgscene."""
from pathlib import Path

from ..core.assets import prefab_files
from ..core.unity import unity_prefab, unity_scene
from ..core.document import Document, write_file
from ..core.unity.unity_files import UnityFiles
from ..engine.blender import convert_now
from ..kit import tr
from ..panels.console.panel import log


SCENE = ".unity"


def is_unity(path):
    return Path(path).suffix.lower() in (unity_prefab.SUFFIX, SCENE)


def expanded(paths):
    """Файлы как есть, а из папок — только префабы Unity."""
    for path in map(Path, paths):
        yield from sorted(p for p in path.rglob("*") if p.suffix.lower() in (unity_prefab.SUFFIX, SCENE)) if path.is_dir() else (path,)


def bring(project, path, folder=None):
    """Перевести в папку folder. Уже переведённый не трогаем: в нём могут быть правки. None — не вышло."""
    path = Path(path)
    if path.suffix.lower() == SCENE:
        return bring_scene(project, path, folder)
    target = (Path(folder) if folder else Path(project) / prefab_files.FOLDER) / f"{path.stem.strip()}{prefab_files.SUFFIX}"
    if target.exists():
        return target
    try:
        content, lost = unity_prefab.convert(path, project) if unity_prefab.has_particles(path) else model_prefab(project, path)
        target.parent.mkdir(parents=True, exist_ok=True)
        write_file(target, {"format": prefab_files.FORMAT, **content})
    except (OSError, ValueError) as error:
        log.warning("%s %s: %s", tr("unity.bad"), path.name, error)
        return None
    log.info("%s %s", tr("unity.done"), target.name)
    if lost:
        log.warning("%s %s", tr("unity.lost"), ", ".join(sorted(lost)))
    return target


def model_prefab(project, path):
    """Префаб без частиц (дерево, трава, дом): как маленькая сцена — модели через Blender, материалы частей, LOD из модели.
    Её деревья WWT 10.12: раньше переносились только префабы частиц. ValueError — не из папки Assets или корней несколько."""
    assets = next((p for p in Path(path).resolve().parents if p.name == "Assets"), None)
    if assets is None:
        raise ValueError("not inside a Unity Assets folder")
    items, lost = unity_scene.convert(Path(path), UnityFiles.of(assets), Path(project), convert_now)
    roots = [i for i, e in items.items() if not e.get("parent")]
    if len(roots) != 1:
        raise ValueError(f"{len(roots)} roots")
    return {"root": roots[0], "items": items}, lost


def bring_scene(project, path, folder=None):
    """Сцена Unity целиком: объекты, вложенные префабы, модели (через Blender), материалы. Что не перевелось — в консоль."""
    assets = next((p for p in path.resolve().parents if p.name == "Assets"), None)
    target = (Path(folder) if folder else Path(project) / "Scenes") / f"{path.stem.strip()}.pgscene"
    if assets is None:
        log.warning("%s %s", tr("unity.bad"), path.name)
        return None
    try:
        items, lost = unity_scene.convert(path, UnityFiles.of(assets), project, convert_now)
        target.parent.mkdir(parents=True, exist_ok=True)
        fresh = Document()
        fresh.reset({"scene": items})
        fresh.save(target)
    except (OSError, ValueError) as error:
        log.warning("%s %s: %s", tr("unity.bad"), path.name, error)
        return None
    log.info("%s %s", tr("unity.done"), target.name)
    if lost:
        log.warning("%s %s", tr("unity.lost"), ", ".join(f"{name} ×{n}" for name, n in lost.most_common()))
    return target
