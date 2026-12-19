"""Свои виды графов — открытый Graph Toolkit (её 19.12: «единый API, чтобы разработчик или я могла сама делать
собственные графы»). Вид описан на C#: класс-наследник NodeGraph с [GraphKind], узлы — вложенные классы с [Node]
(engine/src/PG.Game/Graphs). Встроенные виды выписывает сборка движка (generated/graph_kinds.json), виды проекта —
сборка скриптов (записи «graph:» в schema.set_project_components).

Узлы всех видов живут в одном разделе документа SECTION; имя узла в документе — «Вид.Узел» (DialogueGraph.Line),
в файле — просто «Узел» и рядом "kind": так узлы разных видов с одинаковыми именами не путаются."""
from dataclasses import dataclass

from . import schema

SECTION = "graph"
SEPARATOR = "."
UNKNOWN = "?"           # категория пустышки: узел, класса которого больше нет


@dataclass(frozen=True)
class GraphKind:
    name: str               # имя класса C#
    title: str              # как граф называется в редакторе
    suffix: str             # расширение файла с точкой: ".pgdialogue"
    built_in: bool
    loops: bool = True      # [GraphKind(Loops)]: провода могут замыкаться в круг


KINDS = {}                  # имя вида -> GraphKind
WINDOW_LOOPS = {}           # вкладка вида со своей вкладкой ("shader") -> можно ли круги
WIRES = {}                  # поля провода (WireFields): вкладка ("shader") или имя вида ("QuestGraph") -> NodeType
GRAPH_FIELDS = {}           # поля самого графа (открытые поля класса вида): имя вида -> кортеж Field (core/graph_settings.py)
LAYERS = {}                 # слой (GraphLayer): имя вида -> NodeType, первое поле — Name (core/graph_settings.py)
WINDOW_FILES = {}           # расширение файла вида со своей вкладкой (".pgcontroller") -> имя вида ("AnimatorGraph")


def qualified(kind, node_type):
    return f"{kind}{SEPARATOR}{node_type}"


def split(name):
    """«Вид.Узел» → (вид, узел)."""
    kind, _, node_type = name.partition(SEPARATOR)
    return kind, node_type


def use(raw, built_in):
    """Описания видов {имя: {title, file, nodes}} от C#: прежние виды того же происхождения забываются, встроенные главнее.
    Вид со своей вкладкой ("window": shader) кладёт узлы в её раздел под их собственными именами — как раньше."""
    nodes = schema.GRAPHS[SECTION]
    for name in [name for name, kind in KINDS.items() if kind.built_in == built_in]:
        del KINDS[name]
        for node in [node for node in nodes if split(node)[0] == name and not is_stand_in(nodes[node])]:
            del nodes[node]                     # пустышки остаются: их узлы ещё лежат в открытых файлах
    for name, about in raw.items():
        loops = bool(about.get("loops", True))
        wire_key = about.get("window") or name
        WIRES.pop(wire_key, None)
        if about.get("wire") and (built_in or not about.get("window")):
            WIRES[wire_key] = schema.node_types({"wire": about["wire"]})["wire"]
        suffix = "." + str(about.get("file") or f"pg{name.lower()}").lstrip(".")
        if about.get("window"):
            if built_in:
                WINDOW_LOOPS[about["window"]] = loops
                WINDOW_FILES[suffix] = name
                _use_settings(name, about)
                _use_own_window(about)
            continue
        if name in KINDS:
            continue
        _use_settings(name, about)
        KINDS[name] = GraphKind(name, str(about.get("title") or name), suffix, built_in, loops)
        specs = {node: {**spec, "category": spec.get("category") or KINDS[name].title} for node, spec in about.get("nodes", {}).items()}
        for node_name, node_type in schema.node_types(specs).items():
            nodes[qualified(name, node_name)] = node_type


def _use_settings(name, about):
    """Поля самого графа и его слой (core/graph_settings.py)."""
    GRAPH_FIELDS[name] = schema.fields_of(about.get("fields", {}))
    if about.get("layer"):
        layer = schema.node_types({"layer": about["layer"]})["layer"]
        named = (schema.Field("Name", "str", ""),) + tuple(layer.fields)          # имя слоя — первым, как у вкладки
        LAYERS[name] = schema.NodeType(layer.name, layer.category, {}, {}, named, title=layer.title)
    else:
        LAYERS.pop(name, None)


def _use_own_window(about):
    """Узлы встроенного вида со своей вкладкой (Shader Graph): раздел вкладки целиком заменяется, словарь тот же —
    на него уже держат ссылки. «Логика» — не здесь: её конструкции вместе с узлами-методами [LogicNode] и узлами
    проекта собирает schema (LOGIC_SPECS), их описание читает сборщик «Логики»."""
    if about["window"] == "logic":
        return
    window_nodes = schema.GRAPHS[about["window"]]
    stand_ins = {name: node for name, node in window_nodes.items() if is_stand_in(node)}
    window_nodes.clear()
    window_nodes.update(stand_ins)              # пустышки остаются: их узлы ещё лежат в открытых файлах
    window_nodes.update(schema.node_types(about.get("nodes", {})))


def by_suffix(suffix):
    """Вид по расширению файла (".pgdialogue"); None — не свой граф."""
    return next((kind for kind in KINDS.values() if kind.suffix == suffix.lower()), None)


def of_file(key):
    """Вид графа по имени файла; None — не свой граф."""
    dot = key.rfind(".")
    return by_suffix(key[dot:]) if dot >= 0 else None


def window_kind(key):
    """Имя вида со своей вкладкой по имени файла ("AnimatorGraph" у .pgcontroller); пусто — не такой."""
    dot = key.rfind(".")
    return WINDOW_FILES.get(key[dot:].lower(), "") if dot >= 0 else ""


def suffixes():
    return {kind.suffix for kind in KINDS.values()}


def nodes_of(kind):
    """Узлы вида: {«Вид.Узел»: NodeType}."""
    return {name: node for name, node in schema.GRAPHS[SECTION].items() if split(name)[0] == kind}


def loops(section, file):
    """Можно ли проводам графа замыкаться в круг ([GraphKind(Loops)]): по вкладке вида или по виду открытого файла."""
    if section != SECTION:
        return WINDOW_LOOPS.get(section, False)
    kind = of_file(file)
    return kind.loops if kind else True


def wire_type(section, link, items=None):
    """Поля провода (WireFields) этого графа: NodeType; None — у проводов вида полей нет. В общей вкладке «Граф»
    вид — по файлу графа (пометка "file" у записи) или по узлу, из которого идёт провод."""
    if section != SECTION:
        return WIRES.get(section)
    if kind := of_file(link.get("file", "")):
        return WIRES.get(kind.name)
    source = (items or {}).get(link["from"][0])
    return WIRES.get(split(source["type"])[0]) if source else None


def is_stand_in(node_type):
    """Пустышка вместо узла, класса которого больше нет: в поиске узлов её не показывают."""
    return node_type.category == UNKNOWN


def known(section):
    """Настоящие узлы раздела, без пустышек."""
    return {name: node for name, node in schema.GRAPHS[section].items() if not is_stand_in(node)}


def keep_unknown(items, section=SECTION):
    """Узел, класса которого больше нет (удалили или скрипты ещё не собраны): пустышка с кружками по проводам —
    граф не портится и при сохранении узел не пропадает. Для всех графов (её 19.12: «единое API»), кроме «Логики»:
    у неё узлы проекта (методы [LogicNode]) ждут сборки скриптов — их помнит core/logic/project_nodes."""
    nodes = schema.GRAPHS[section]
    links = [item for item in items.values() if item["type"] == "link"]
    for item_key, item in items.items():
        if item["type"] == "link" or item["type"] in nodes or item["type"].startswith("@"):
            continue                            # "@graph", "@layer" — поля графа и слои (core/graph_settings.py)
        inputs = {link["to"][1]: "any" for link in links if link["to"][0] == item_key}
        outputs = {link["from"][1]: "any" for link in links if link["from"][0] == item_key}
        title = split(item["type"])[1] if section == SECTION else item["type"]
        nodes[item["type"]] = schema.NodeType(item["type"], UNKNOWN, inputs, outputs, (), title=title)


use(schema.load_generated("graph_kinds.json"), built_in=True)
