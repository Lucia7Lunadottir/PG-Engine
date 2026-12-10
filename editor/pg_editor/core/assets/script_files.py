"""Какие компоненты объявлены в скриптах проекта и в каком файле. Скрипт удалили — компонент «не найден»,
а имя его файла помнится (Library), чтобы «Свойства» могли сказать, какой файл вернуть."""
import json
from pathlib import Path
import re

from .. import layout
from ..document import write_file

FILE = "scripts.json"                                   # в Library: компонент -> файл, где он был в последний раз
DECLARED = re.compile(r"\bstruct\s+(\w+)\s*:\s*[^{]*\bIComponent\b")


def declared(project):
    """{компонент: файл от папки проекта} по всем .cs в Scripts. Последние известные файлы запоминаются."""
    project = Path(project)
    found = {}
    for path in sorted((project / "Scripts").rglob("*.cs")):
        try:
            text = path.read_text(encoding="utf-8", errors="replace")
        except OSError:
            continue
        for name in DECLARED.findall(text):
            found.setdefault(name, path.relative_to(project).as_posix())
    known = {**_known(project), **found}
    file = layout.library(project) / FILE
    file.parent.mkdir(parents=True, exist_ok=True)
    write_file(file, known)
    return found


def last_file(project, name):
    """Файл, где компонент был в последний раз; не знаем — «Scripts/Имя.cs»."""
    return _known(Path(project)).get(name, f"Scripts/{name}.cs")


def _known(project):
    try:
        raw = json.loads((layout.library(project) / FILE).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return {}
    return raw if isinstance(raw, dict) else {}
