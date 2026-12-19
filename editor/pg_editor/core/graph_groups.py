"""Группа узлов — вложенный граф (как подграф состояний): узел вида [Node(Look = "group")], а у узлов внутри него
в записи "group" — id группы. Окно графа показывает один уровень: узлы, чья "group" — открытая группа (пусто — верх).
Провод через границу группы рисуется к самой группе. Работает в любом графе, у вида которого есть узел-группа."""
from . import graph_kinds, schema

LOOK = "group"


def group_of(record):
    """id группы, в которой лежит узел; пусто — верхний уровень."""
    return record.get("group", "")


def chain(items, node_id):
    """Группы над узлом сверху вниз: [самая внешняя, …, ближайшая]. Пропавшая группа обрывает цепочку."""
    groups = []
    current = group_of(items.get(node_id, {}))
    while current and current in items and current not in groups:
        groups.insert(0, current)
        current = group_of(items[current])
    return groups


def level(items, node_id):
    """Уровень, на котором узел виден: его группа, а если её нет в графе (удалили) — ближайшая живая над ней."""
    groups = chain(items, node_id)
    return groups[-1] if groups else ""


def shown_end(items, node_id, inside):
    """Что видно на уровне inside вместо конца провода node_id: сам узел, группа над ним или None (провод не на этом уровне)."""
    if node_id not in items:
        return None
    if level(items, node_id) == inside:
        return node_id
    for group in chain(items, node_id):
        if level(items, group) == inside:
            return group
    return None


def inside_all(items, group):
    """Все узлы внутри группы, на любой глубине."""
    found = set()
    queue = [group]
    while queue:
        current = queue.pop()
        for item_key, item in items.items():
            if item["type"] != "link" and group_of(item) == current and item_key not in found:
                found.add(item_key)
                queue.append(item_key)
    return found


def path(items, inside):
    """Путь от верха до открытой группы: [id группы, …]."""
    if not inside or inside not in items:
        return []
    return chain(items, inside) + [inside]


def group_type(section, file):
    """Вид узла-группы этого графа (для вкладки «Граф» — в виде открытого файла); пусто — групп в нём нет."""
    own = graph_kinds.of_file(file) if section == graph_kinds.SECTION else None
    for name, node_type in schema.GRAPHS[section].items():
        if node_type.look != LOOK:
            continue
        if own is None or graph_kinds.split(name)[0] == own.name:
            return name
    return ""
