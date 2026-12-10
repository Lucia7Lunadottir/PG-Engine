"""Что предложить в поле узла «Логики» вместо пустой строки (её 11.12, «Логика» до production, пункт 2: «ссылки вместо текста»).

У поля в data/logic_nodes.json — "kind": "choice" и "source": откуда список. Переменные и методы — из того же графа,
компоненты — все, что знает редактор (свои скрипты тоже), поля — у выбранного в узле компонента, интерфейсы — проекта,
действия — из «Управления», сцены — файлы проекта. Писать своё всё равно можно: компонент из нового скрипта появится
в списке после сборки, а пока его имя набирают рукой."""
from pathlib import Path

from . import schema
from .logic_interfaces import known as interfaces

ARRAYS = ("float[]", "bool[]", "Text[]", "Vector3[]", "Object[]")


def _graph(doc, item_id):
    """Узлы того же файла графа, что и узел item_id."""
    items = doc.data["logic"]
    file = items.get(item_id, {}).get("file", "")
    return [v for v in items.values() if v.get("file", "") == file and v.get("type") != "link"]


def _variables(doc, item_id, kind):
    found = []
    for v in _graph(doc, item_id):
        if v.get("type") != "Variable":
            continue
        t = v.get("values", {}).get("Type", "float")
        if not kind or t == kind or (kind == "[]" and t in ARRAYS):
            found.append(v.get("values", {}).get("Name", ""))
    return found


def options(source, doc, item_id, project=None):
    """Список для поля; порядок — как удобнее искать глазами."""
    values = doc.data["logic"].get(item_id, {}).get("values", {})
    what, _, kind = source.partition(":")
    if what == "variables":
        found = _variables(doc, item_id, kind)
    elif what == "methods":
        found = [v.get("values", {}).get("Name", "") for v in _graph(doc, item_id) if v.get("type") == "Method"]
    elif what == "components":
        found = sorted(schema.COMPONENTS)
    elif what == "fields":
        found = [f.name for f in schema.COMPONENTS.get(values.get("Component", ""), ()) if f.kind not in schema.STATELESS]
    elif what == "logics":
        from .logic_ports import foreign
        found = sorted(foreign)
    elif what == "foreign_methods":
        from .logic_ports import foreign
        found = sorted(foreign.get(values.get("Logic", ""), {}))
    elif what == "interfaces":
        found = sorted(interfaces)
    elif what == "interface_methods":
        found = [m["Name"] for m in interfaces.get(values.get("Interface", ""), [])]
    elif what == "actions":
        found = [a["name"] for a in sorted(doc.data.get("input", {}).values(), key=lambda a: a.get("order", 0))]
    elif what == "scenes":
        found = sorted(p.stem for p in Path(project).rglob("*.pgscene")) if project else []
    else:
        found = []
    return list(dict.fromkeys(n for n in found if n))
