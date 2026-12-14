"""Графы «Логика» (Blueprint) на диске: *.pglogic. Рядом при сохранении пишется собранный компонент C#
(Scripts/Logic/Имя.cs, core/logic/code.py): после Ctrl+B его можно повесить на объект, как любой скрипт."""
from pathlib import Path

from ..assets import graph_files
from .. import schema
from ..document import new_id
from ..assets.graph_files import by_file, with_file
from . import interfaces as logic_interfaces
from . import ports as logic_ports
from . import types as logic_types
from .code import LogicCompiler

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
    return Path(project) / FOLDER / f"{LogicCompiler({}, Path(key).stem).name}.cs"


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
    return sorted(p.relative_to(project).as_posix() for p in Path(project).rglob(f"*{SUFFIX}")
                  if (any_key or p.relative_to(project).as_posix() != Path(key).as_posix())
                  and code_path(project, p.relative_to(project).as_posix()) == mine)


def compile_to(project, key, nodes):
    """Собрать граф в C# рядом со скриптами. Возвращает (путь, что не так)."""
    logic_interfaces.compile_all(project)
    logic_types.compile_all(project)
    compiler = LogicCompiler(nodes, Path(key).stem, logic_interfaces.all_in(project))
    logic_ports.remember(compiler.name, nodes)
    path = code_path(project, key)
    text = compiler.code(key)
    if twins := namesakes(project, key):
        # два графа — один компонент: файл одного затирал бы файл другого (её 12.12: пустой InterfaceLogic в корне
        # стёр полный из Logic/, и Interact стал пустым). Ничего не пишем, пока у них одинаковые имена.
        return path, [*compiler.problems, f"то же имя у {', '.join(twins)}: компонент один, графов два — переименуй один, C# не записан"]
    path.parent.mkdir(parents=True, exist_ok=True)
    if not path.exists() or path.read_text(encoding="utf-8") != text:
        path.write_text(text, encoding="utf-8")
    return path, compiler.problems


def learn(key, nodes):
    """«Логика» полей объекту не отдаёт (её поля — у собранного компонента), но её методы нужны узлу CallOn других графов."""
    return logic_ports.remember(LogicCompiler({}, Path(key).stem).name, nodes)


def forget():
    pass


def stores():
    return ()
