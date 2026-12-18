"""Avatar Mask из Unity (.mask): какие кости двигает слой аниматора."""
from pathlib import Path
import re

ELEMENT = re.compile(r"^ *- m_Path: ?(.*(?:\n(?! *m_Weight:).*)*)\n *m_Weight: ?([\d.]+)", re.M)


def _home(path):
    """Папка Assets, в которой лежит файл: маски в Unity обычно хранят отдельно от контроллера."""
    return next((parent for parent in Path(path).parents if parent.name == "Assets"), Path(path).parent)


def files(project, near):
    """{номер Unity: файл} по .mask.meta в проекте и там, где лежит контроллер."""
    result = {}
    for root in dict.fromkeys((Path(project), _home(near))):
        for meta in root.rglob("*.mask.meta"):
            try:
                found = re.search(r"^guid: (\w+)", meta.read_text(encoding="utf-8", errors="replace"), re.M)
            except OSError:
                continue
            if found and meta.with_suffix("").exists():
                result.setdefault(found[1], meta.with_suffix(""))
    return result


def bones(path):
    """Отмеченные кости или None, если в маске их нет (Humanoid отмечает части тела, а не кости)."""
    try:
        found = ELEMENT.findall(Path(path).read_text(encoding="utf-8", errors="replace"))
    except OSError:
        return None
    names = {" ".join(text.split()).strip("'\"").rpartition("/")[2] for text, weight in found if float(weight) > 0}
    return sorted(names - {""}) if found else None
