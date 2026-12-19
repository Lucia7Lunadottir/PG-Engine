"""Порты узла, которые зависят от его настроек (её 11.12: «метод должен уметь вернуть объект и передать больше чем 2 значения»).

Обычно порты узла — из его типа (конструкции — engine/src/PG.LogicGraph/Constructs, методы — PG.Game/Logic/Nodes). Но у своего метода столько выходов, сколько у него параметров,
а у вызова — столько входов, сколько параметров у вызываемого метода, и выход Result, если метод что-то возвращает.
Все, кто рисует порты, соединяет провода и собирает код, спрашивают здесь: ports(раздел, узел, все записи раздела)."""
from .. import asset_kinds, schema

# тип параметра или результата (как у переменных «Логики») → тип порта
PORT = {"float": "float", "bool": "bool", "Text": "string", "Vector3": "vector3", "Color": "color", "Object": "object",
        "float[]": "array", "bool[]": "array", "Text[]": "array", "Vector3[]": "array", "Object[]": "array"}
# → тип C#
CSHARP = {"float": "float", "bool": "bool", "Text": "string", "Vector3": "Vector3", "Color": "Color", "Object": "ObjectLink",
          "float[]": "float[]", "bool[]": "bool[]", "Text[]": "string[]", "Vector3[]": "Vector3[]", "Object[]": "ObjectLink[]"}
# ассеты: Timeline → кружок asset:Timeline, в C# — TimelineLink (виды — из сборки движка, core/asset_kinds.py)
PORT.update({kind.removeprefix(asset_kinds.PREFIX): kind for kind in asset_kinds.KINDS})
CSHARP.update({kind.removeprefix(asset_kinds.PREFIX): asset_kinds.link(kind) for kind in asset_kinds.KINDS})
TYPES = tuple(PORT)


def is_component_object(kind):
    """
    Тип переменной — имя компонента (её 14.12: «нужен тип объекта, чисто ObjectLink неудобно»): Director, Light…
    Это объект сцены с таким компонентом. В C# — ObjectLink с [OnlyWith("Director")], в «Свойствах» выбор
    показывает только такие объекты, провод — как у Object. Свой тип проекта с тем же именем главнее.
    """
    from . import types as logic_types
    plain = kind in PORT or kind in ("Event", "Prefab", "Transform")      # Text — и тип текста, и компонент UI: тут текст
    return kind in schema.COMPONENTS and not plain and kind not in logic_types.known


def variable_port(kind, otherwise):
    """Кружок переменной по её Type: массив — array, объект (и объект с компонентом) — object; незнакомый — otherwise."""
    if kind.endswith("[]"):
        return "array"
    if is_component_object(kind):
        return "object"
    return PORT.get(kind, otherwise)


def component_objects():
    """Типы-компоненты для списка «Type» у переменной: все компоненты по алфавиту, кроме Transform (он у всех)."""
    return sorted(name for name in schema.COMPONENTS if is_component_object(name))


def csharp(kind):
    """Тип C# параметра или результата: обычный, словарь «Text→…», свой тип проекта (logic_types); незнакомый — float."""
    if kind in CSHARP:
        return CSHARP[kind]
    from . import types as logic_types
    if kind in logic_types.MAPS:
        return f"System.Collections.Generic.Dictionary<string, {logic_types.csharp(logic_types.MAPS[kind])}>"
    if logic_types.is_data(kind):
        return f"global::PG.DataLink<{logic_types.clean(kind)}>"
    return logic_types.clean(kind) if kind in logic_types.known else "float"


def params(values):
    """Параметры метода: [(имя, тип)]. Старый метод с одним Takes — один параметр Value."""
    rows = values.get("Params")
    if isinstance(rows, list) and rows:
        return [(str(row.get("Name") or f"Arg{index + 1}"), row.get("Type", "float")) for index, row in enumerate(rows) if isinstance(row, dict)]
    takes = values.get("Takes", "none")
    return [("Value", takes)] if takes and takes != "none" else []


def returns(values):
    """Что метод возвращает: тип или «none»."""
    return values.get("Returns", "none") or "none"


# методы других логик проекта: имя компонента → {метод: (параметры, результат)}. Пишет logic_files.learn при открытии
# проекта и при каждой сборке графа — узел CallOn по нему знает свои кружки, даже если тот граф не открыт.
foreign = {}


# методы скриптов проекта (public-методы компонентов C#): имя компонента → {метод: (параметры, результат, "script")}.
# Присылает движок после сборки скриптов (PG.EditorHost/Link/ScriptMethods.cs). Лежат в том же foreign: для узла CallOn
# метод скрипта и метод другой логики — одно и то же, только скрипту не передают объект первым параметром.
_script_components = set()


def use_scripts(methods):
    """Запомнить методы скриптов проекта; прежние забыть. Логика с тем же именем главнее (она сама — компонент)."""
    for name in _script_components:
        foreign.pop(name, None)
    _script_components.clear()
    for name, found in methods.items():
        if name in foreign:
            continue
        foreign[name] = {method: ([tuple(arg) for arg in about[0]], about[1], "script") for method, about in found.items()}
        _script_components.add(name)


def port_of(kind):
    """Кружок для типа параметра: целое число идёт по проводу как обычное число."""
    return PORT.get(kind, "float" if kind == "int" else "any")


def remember(component, nodes):
    """Запомнить методы графа component (узлы Method). True — они поменялись (кружки CallOn пора перерисовать)."""
    methods = {node.get("values", {}).get("Name", ""): (params(node.get("values", {})), returns(node.get("values", {})))
               for node in nodes.values() if node.get("type") == "Method"}
    changed = foreign.get(component) != methods
    _script_components.discard(component)              # граф с этим именем — уже не просто скрипт
    foreign[component] = methods
    return changed


def promised(method, items):
    """Параметры метода, которые обещает интерфейс (узел Implements в том же графе); None — не обещан."""
    from .interfaces import known
    name = method.get("values", {}).get("Name", "")
    file = method.get("file", "")
    for node in (items or {}).values():
        if node.get("type") == "Implements" and node.get("file", "") == file:
            face = known.get(node.get("values", {}).get("Interface", ""), [])
            if found := next((method for method in face if method["Name"] == name), None):
                return [("Value", found["Takes"])] if found["Takes"] != "none" else []
    return None


def method_of(call, items):
    """Узел Method, который зовёт узел Call: с тем же именем, в том же файле графа."""
    name = call.get("values", {}).get("Name", "")
    file = call.get("file", "")
    return next((node for node in (items or {}).values() if node.get("type") == "Method" and node.get("file", "") == file
                 and node.get("values", {}).get("Name", "") == name), None)


def _ids(items, data):
    """Номер записи data в items (записи не знают своего номера)."""
    return [key for key, value in (items or {}).items() if value is data]


def ports(section, data, items=None):
    """(входы, выходы) узла: {имя: тип порта}."""
    kind = schema.GRAPHS[section][data["type"]]
    inputs = dict(kind.inputs)
    outputs = dict(kind.outputs)
    if data["type"] == "Reroute":                       # перегиб — тип того, что пришло во вход (в любом графе)
        came = next((node["from"] for node in (items or {}).values() if node.get("type") == "link" and node.get("to", [None])[0] in _ids(items, data)
                     and node["to"][1] == "In"), None)
        if came and came[0] in (items or {}):
            kind = ports(section, items[came[0]], items)[1].get(came[1], "wire")
            inputs = {"In": kind}
            outputs = {"Out": kind}
        return inputs, outputs
    if section != "logic":
        return inputs, outputs
    values = data.get("values", {})
    if data["type"] == "Method":
        own = promised(data, items)
        outputs = {"Do": "flow", **{name: PORT.get(type_name, "any") for name, type_name in (own if own is not None else params(values))}}
    elif data["type"] == "CallOn":                     # метод чужого объекта: кружки — по его логике (foreign)
        args, result = foreign.get(values.get("Logic", ""), {}).get(values.get("Method", ""), ([], "none"))[:2]
        inputs = {"Do": "flow", "Target": "object", **{name: port_of(type_name) for name, type_name in args}}
        outputs = {"Then": "flow", **({"Result": port_of(result)} if result != "none" else {})}
    elif data["type"] in ("Make", "Split"):            # своя структура: кружок на каждое её поле (logic_types)
        from .types import members
        own = {name: "float" if type_name == "int" else PORT.get(type_name, "any") for name, type_name in members(values.get("Type", ""))}
        inputs, outputs = (own, {"Value": "any"}) if data["type"] == "Make" else ({"Value": "any"}, own)
    elif data["type"] == "Call":
        method = method_of(data, items)
        mine = method.get("values", {}) if method else {}
        own = promised(method, items) if method else None
        inputs = {"Do": "flow", **{name: PORT.get(type_name, "any") for name, type_name in (own if own is not None else params(mine))}}
        outputs = {"Then": "flow", **({"Result": PORT.get(returns(mine), "any")} if returns(mine) != "none" else {})}
    return inputs, outputs
