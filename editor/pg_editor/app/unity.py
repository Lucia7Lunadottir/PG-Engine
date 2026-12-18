"""Префабы и сцены Unity в наш проект: бросили файл или целую папку — появились .pgprefab и .pgscene.

Сам перенос — на C# (engine/src/PG.Import, её решение 16.12: ядро по частям на C#). Редактор зовёт движок командой
`PG.EditorHost.dll --unity <файл> <проект> <папка> <описание схемы>` и пишет в «Консоль», что вышло и что потерялось."""
from collections import Counter
import json
from pathlib import Path
import subprocess
import tempfile

from ..engine.process import HOST
from ..kit import tr
from ..core.log import log

PREFAB, SCENE = ".prefab", ".unity"
TIMEOUT = 1800                  # с: большая сцена с десятками моделей через Blender
GENERATED = Path(__file__).resolve().parents[1] / "data" / "generated"      # описание схемы, его пишет движок при сборке


def is_unity(path):
    return Path(path).suffix.lower() in (PREFAB, SCENE)


def expanded(paths):
    """Файлы как есть, а из папок — только префабы и сцены Unity."""
    for path in map(Path, paths):
        yield from sorted(file_path for file_path in path.rglob("*") if file_path.suffix.lower() in (PREFAB, SCENE)) if path.is_dir() else (path,)


def _run(project, path, folder):
    """Ответ движка: {"target": путь или None, "lost": [...], "error": ""}."""
    try:
        done = subprocess.run(["dotnet", str(HOST), "--unity", str(Path(path).resolve()), str(Path(project).resolve()), str(folder or ""), str(GENERATED)],
                              capture_output=True, text=True, timeout=TIMEOUT, check=False)
        return json.loads(done.stdout.strip().splitlines()[-1])
    except (OSError, subprocess.TimeoutExpired, ValueError, IndexError) as error:
        return {"target": None, "lost": [], "error": str(error)}


def bring(project, path, folder=None):
    """Перевести в папку folder. Уже переведённый префаб не трогаем: в нём могут быть правки. None — не вышло."""
    path = Path(path)
    answer = _run(project, path, folder)
    if not answer.get("target"):
        log.warning("%s %s: %s", tr("unity.bad"), path.name, answer.get("error", ""))
        return None
    target = Path(answer["target"])
    log.info("%s %s", tr("unity.done"), target.name)
    if answer.get("lost"):
        log.warning("%s %s", tr("unity.lost"), ", ".join(answer["lost"]))
    return target


def convert(path, project):
    """Перевести во временную папку и прочитать: (содержимое файла, Counter потерянного). Нужно тестам и тем, кто хочет
    посмотреть, что получится, не кладя файл в проект. ValueError — не вышло."""
    with tempfile.TemporaryDirectory(dir=project) as folder:
        answer = _run(project, path, folder)
        if not answer.get("target"):
            raise ValueError(answer.get("error") or "unity import failed")
        content = json.loads(Path(answer["target"]).read_text(encoding="utf-8"))
    lost = Counter()
    for line in answer.get("lost", []):
        name, _, count = line.rpartition(" ×")
        lost[name if name else line] += int(count) if name and count.isdigit() else 1
    return content, lost
