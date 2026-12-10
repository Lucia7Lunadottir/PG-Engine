"""Графы «Логика» (Blueprint) на диске: *.pglogic. Рядом при сохранении пишется собранный компонент C#
(Scripts/Logic/Имя.cs, core/logic_code.py): после Ctrl+B его можно повесить на объект, как любой скрипт."""
from pathlib import Path

from .assets import graph_files
from . import schema
from .document import new_id
from .assets.graph_files import by_file, with_file
from . import logic_interfaces, logic_ports, logic_types
from .logic_code import LogicCompiler

SUFFIX, SECTION, FORMAT = ".pglogic", "logic", 1
FOLDER = "Scripts/Logic"


def starter():
    """С чего начинается новая логика: каждый кадр поворачивать объект — сразу видно, что работает."""
    types, nodes = schema.GRAPHS[SECTION], {}

    def put(kind, x, y, **values):
        item = new_id()
        nodes[item] = {"type": kind, "x": x, "y": y, "values": {**schema.defaults(types[kind].fields), **values}}
        return item
    update, turn = put("OnUpdate", 0.0, 0.0), put("Turn", 260.0, 0.0)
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


def compile_to(project, key, nodes):
    """Собрать граф в C# рядом со скриптами. Возвращает (путь, что не так)."""
    logic_interfaces.compile_all(project)
    logic_types.compile_all(project)
    compiler = LogicCompiler(nodes, Path(key).stem, logic_interfaces.all_in(project))
    logic_ports.remember(compiler.name, nodes)
    path = code_path(project, key)
    path.parent.mkdir(parents=True, exist_ok=True)
    text = compiler.code(key)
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
