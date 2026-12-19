"""Что предложить в поле узла «Логики» вместо пустой строки (её 11.12, «Логика» до production, пункт 2: «ссылки вместо текста»).

У поля узла ([Kind("choice")] [ChoiceFrom(…)] в engine/src/PG.Game/Graphs/Logic) — "kind": "choice" и "source": откуда список. Переменные и методы — из того же графа,
компоненты — все, что знает редактор (свои скрипты тоже), поля — у выбранного в узле компонента, интерфейсы — проекта,
действия — из «Управления», сцены — файлы проекта. Писать своё всё равно можно: компонент из нового скрипта появится
в списке после сборки, а пока его имя набирают рукой."""
from pathlib import Path

from .. import asset_kinds, schema
from . import ports as logic_ports
from . import types as logic_types
from .interfaces import known as interfaces

ARRAYS = ("float[]", "bool[]", "Text[]", "Vector3[]", "Object[]")


def _graph(doc, item_id):
    """Узлы того же файла графа, что и узел item_id."""
    items = doc.data["logic"]
    file = items.get(item_id, {}).get("file", "")
    return [item for item in items.values() if item.get("file", "") == file and item.get("type") != "link"]


def _variables(doc, item_id, kind):
    found = []
    for node in _graph(doc, item_id):
        if node.get("type") != "Variable":
            continue
        type_name = node.get("values", {}).get("Type", "float")
        if not kind or type_name == kind or (kind == "[]" and type_name in ARRAYS) or (kind == "map" and type_name in logic_types.MAPS) \
                or (kind == "struct" and type_name in logic_types.structs()):
            found.append(node.get("values", {}).get("Name", ""))
    return found


def _members(doc, item_id, values):
    """Поля структуры у переменной из поля Name."""
    kind = next((node.get("values", {}).get("Type", "") for node in _graph(doc, item_id) if node.get("type") == "Variable"
                 and node.get("values", {}).get("Name") == values.get("Name")), "")
    return [member_name for member_name, _t in logic_types.members(kind)]


def _methods(component, kind):
    """Методы компонента проекта: без значения (kind "none") или с одним значением (kind "value")."""
    methods = schema.CALLS.get(component, {})
    if kind == "none":
        return [name for name, takes in methods.items() if not takes]
    return [name for name, takes in methods.items() if takes]


def _foreign():
    from .ports import foreign
    return foreign


# источник → функция(doc, узел, его значения, вид после двоеточия, папка проекта) → имена
SOURCES = {
    "variables": lambda doc, item, _v, kind, _p: _variables(doc, item, kind),
    "methods": lambda doc, item, _v, _k, _p: [node.get("values", {}).get("Name", "") for node in _graph(doc, item) if node.get("type") == "Method"],
    "components": lambda *_: sorted(schema.COMPONENTS),
    "fields": lambda _d, _i, values, _k, _p: [field.name for field in schema.COMPONENTS.get(values.get("Component", ""), ()) if field.kind not in schema.STATELESS],
    # компоненты проекта с открытыми методами (их же зовут события) и их методы: «:none» — без значения, «:value» — с одним
    "callable": lambda *_: sorted(call_name for call_name in schema.CALLS if call_name not in schema.BUILT_IN_CALLS),
    "component_methods": lambda _d, _i, values, kind, _p: _methods(values.get("Component", ""), kind),
    "logics": lambda *_: sorted(_foreign()),
    "foreign_methods": lambda _d, _i, values, _k, _p: sorted(_foreign().get(values.get("Logic", ""), {})),
    # тип переменной: обычные, словари, свои
    "types": lambda *_: [*schema.LOGIC_SPECS["Variable"]["fields"]["Type"].get("options", ()), *logic_types.MAPS, *logic_types.enums(), *logic_types.structs(),
                         *logic_types.datas(), *asset_kinds.names(), *logic_ports.component_objects()],
    # тип параметра и результата метода: те же, кроме события и префаба; «:none» — с «ничего» первым
    "value_types": lambda _d, _i, _v, kind, _p: [*(["none"] if kind == "none" else []), *logic_ports.TYPES, *logic_types.MAPS,
                                                *logic_types.enums(), *logic_types.structs(), *logic_types.datas()],
    "enums": lambda *_: logic_types.enums(),
    "enum_values": lambda _d, _i, values, _k, _p: logic_types.known.get(values.get("Type", ""), {}).get("values", []),
    "structs": lambda *_: logic_types.structs(),
    "splittable": lambda *_: [*logic_types.structs(), *logic_types.datas()],      # Split: структуры и данные .pgdata
    "members": lambda doc, item, values, _k, _p: _members(doc, item, values),
    "interfaces": lambda *_: sorted(interfaces),
    "interface_methods": lambda _d, _i, values, _k, _p: [method["Name"] for method in interfaces.get(values.get("Interface", ""), [])],
    "actions": lambda doc, *_: [action["name"] for action in sorted(doc.data.get("input", {}).values(), key=lambda input_action: input_action.get("order", 0))],
    "scenes": lambda _d, _i, _v, _k, project: sorted(path.stem for path in Path(project).rglob("*.pgscene")) if project else [],
}


def options(source, doc, item_id, project=None):
    """Список для поля; порядок — как удобнее искать глазами."""
    values = doc.data["logic"].get(item_id, {}).get("values", {})
    what, _, kind = source.partition(":")
    found = SOURCES[what](doc, item_id, values, kind, project) if what in SOURCES else []
    return list(dict.fromkeys(name for name in found if name))
