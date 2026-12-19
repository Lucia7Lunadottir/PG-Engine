"""Что показывает поиск узлов графа (окно на C#: engine/src/PG.Editor/Graphs/NodeSearch.cs): узлы по категориям,
подпись каждого и слова, по которым он находится. Набираешь «шум» или noise — находится Noise."""
import json
from functools import cache

from ..core import graph_kinds, schema
from ..kit import ROOT, tr


def meaning(name):
    """Что делает узел: «шум, облака». Узел из кода проекта — его подсказка."""
    key = f"node.{name}"
    text = str(tr(key))
    if text != key:
        return text
    own = schema.GRAPHS["graph"].get(name)            # свой вид графа: заголовок и подсказка из [Node("…", Tip = "…")]
    if own is not None:
        return " — ".join(part for part in (own.title, own.tip) if part)
    return schema.LOGIC_SPECS.get(name, {}).get("tip", "")


@cache
def _all_meanings():
    """Подписи узлов на всех языках: в русском редакторе «interface» тоже находит DoesImplementInterface (её 12.12:
    по слову «интерфейс» узел не находился)."""
    found = {}
    for path in sorted((ROOT / "locales").glob("*.json")):
        for key, text in json.loads(path.read_text(encoding="utf-8")).items():
            if key.startswith("node."):
                found.setdefault(key[5:], []).append(text)
    return found


def words(name, category):
    """По чему ещё ищется узел: категория и подписи на всех языках."""
    return " ".join((category, *_all_meanings().get(name, ())))


def fitting(section, kind, is_input):
    """Узлы, к которым можно подвести провод этого типа. is_input — тянули от входа, нужен выход."""
    result = []
    for name, node in graph_kinds.known(section).items():
        ports = node.outputs if is_input else node.inputs
        if any(schema.compatible(port, kind) if is_input else schema.compatible(kind, port) for port in ports.values()):
            result.append(name)
    return result


def listed(section, names=None):
    """Список для поиска: [[категория, [[имя, подпись, слова для поиска]]]]. names — только эти узлы (None — все)."""
    groups = {}
    shown = graph_kinds.known(section)                  # пустышки удалённых узлов в поиск не идут
    for name in shown if names is None else [name for name in names if name in shown]:
        category = schema.GRAPHS[section][name].category or "—"
        groups.setdefault(category, []).append(name)
    return [[category, [row(name, category, section) for name in sorted(inside)]] for category, inside in groups.items()]


def row(name, category, section):
    """Строка поиска: имя, смысл, слова. У своих видов графов ещё и как имя видно: в документе «Вид.Узел», а видно «Узел»."""
    found = [name, meaning(name), words(name, category)]
    return found + [name.partition(".")[2]] if section == "graph" else found
