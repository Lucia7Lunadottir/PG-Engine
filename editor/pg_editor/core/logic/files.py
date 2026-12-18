"""Графы «Логика» (Blueprint) на диске: *.pglogic. Рядом при сохранении пишется собранный компонент C#
(Scripts/Logic/Имя.cs, engine/logic_compiler.py): после Ctrl+B его можно повесить на объект, как любой скрипт."""
from pathlib import Path

from ..assets import graph_files
from .. import schema
from ..document import new_id
from ..assets.graph_files import by_file, with_file
from . import interfaces as logic_interfaces
from . import ports as logic_ports
from . import types as logic_types
from .names import name_of

SUFFIX = ".pglogic"
SECTION = "logic"
FORMAT = 1
FOLDER = "Scripts/Logic"


def starter():
    """С чего начинается новая логика: каждый кадр поворачивать объект — сразу видно, что работает."""
    types = schema.GRAPHS[SECTION]
    nodes = {}

    def put(kind, x, y, **values):
        item = new_id()
        nodes[item] = {"type": kind, "x": x, "y": y, "values": {**schema.defaults(types[kind].fields), **values}}
        return item
    update = put("OnUpdate", 0.0, 0.0)
    turn = put("Turn", 260.0, 0.0)
    nodes[new_id()] = {"type": "link", "from": [update, "Do"], "to": [turn, "Do"]}
    return nodes


def load(path):
    """ValueError, если файл испорчен."""
    return graph_files.read(path, SECTION)[1]


def save(path, nodes):
    graph_files.write(path, nodes, FORMAT)


def code_path(project, key):
    """Куда пишется собранный C# для графа key («Logic/Door.pglogic» → Scripts/Logic/Door.cs)."""
    return Path(project) / FOLDER / f"{name_of(Path(key).stem)}.cs"


def orphans(project):
    """Собранные C# «Логики», чьих графов больше нет: [(путь .cs, граф из заголовка)]."""
    from .errors import source_of
    found = []
    for path in sorted((Path(project) / FOLDER).glob("*.cs")):
        try:
            key = source_of(path.read_text(encoding="utf-8", errors="replace"))
        except OSError:
            continue
        if key and key.endswith(SUFFIX) and not (Path(project) / key).exists() and not namesakes(project, key, any_key=True):
            found.append((path, key))
    return found


def namesakes(project, key, any_key=False):
    """Другие графы проекта, которые собрались бы в тот же компонент (то же имя в другой папке)."""
    mine = code_path(project, key)
    return sorted(path.relative_to(project).as_posix() for path in Path(project).rglob(f"*{SUFFIX}")
                  if (any_key or path.relative_to(project).as_posix() != Path(key).as_posix())
                  and code_path(project, path.relative_to(project).as_posix()) == mine)


def learn(key, nodes):
    """«Логика» полей объекту не отдаёт (её поля — у собранного компонента), но её методы нужны узлу CallOn других графов."""
    return logic_ports.remember(name_of(Path(key).stem), nodes)


def forget():
    pass


def stores():
    return ()
