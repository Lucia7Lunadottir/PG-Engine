"""Где стоят элементы интерфейса. Считает так же, как движок (CanvasReader и UiLayout)."""
from .ui_ops import layout_axis

CONTAINERS = ("Empty", "Panel")


def children(items):
    """{родитель: [дети по порядку]}; у корневых родитель None."""
    result = {}
    for i in sorted(items, key=lambda i: items[i].get("order", 0)):
        result.setdefault(items[i].get("parent"), []).append(i)
    return result


def walk(items):
    """Все id сверху вниз, как в списке: родитель раньше детей. Кто позже, тот и рисуется поверх."""
    tree, result = children(items), []

    def visit(parent):
        for i in tree.get(parent, ()):
            result.append(i)
            visit(i)
    visit(None)
    return result


def below(items, item_id):
    """Все дети, дети детей и так далее."""
    tree, result = children(items), []
    queue = list(tree.get(item_id, ()))
    while queue:
        result.append(one := queue.pop())
        queue += tree.get(one, ())
    return result


def flow(item):
    """Расставляет ли элемент детей сам: «Row», «Column» или None."""
    return item["layout"] if item.get("layout") in ("Row", "Column") else None


def rects(items, screen):
    """{id: (x, y, ширина, высота)} на экране."""
    tree, result = children(items), {}

    def place(parent, box):
        own = tree.get(parent, [])
        kind = flow(items[parent]) if parent is not None else None
        if kind:
            shown = [i for i in own if items[i].get("active", True)]
            result.update(_line(items, items[parent], shown, box, kind))
        for i in own:
            if i not in result:
                result[i] = _free(items[i], box)
            place(i, result[i])
    place(None, (0, 0, *screen))
    return result


def _free(item, box):
    x, w = layout_axis(item["anchor_x"], item["x"], item["w"], box[2])
    y, h = layout_axis(item["anchor_y"], item["y"], item["h"], box[3])
    return box[0] + x, box[1] + y, w, h


def _line(items, parent, ids, box, kind):
    """Дети в ряд или столбиком."""
    row, pad, gap = kind == "Row", parent["padding"], parent["gap"]
    inner = (box[0] + pad, box[1] + pad, max(0, box[2] - 2 * pad), max(0, box[3] - 2 * pad))
    along, across = (0, 1) if row else (1, 0)
    size, anchor = ("w", "h"), ("anchor_x", "anchor_y")
    grows = [items[i][anchor[along]] == "Stretch" for i in ids]
    sizes = [0 if g else items[i][size[along]] for i, g in zip(ids, grows)]
    free = inner[2 + along] - sum(sizes) - gap * max(0, len(ids) - 1)
    if free > 0 and any(grows):
        sizes = [s + free / sum(grows) if g else s for s, g in zip(sizes, grows)]
        free = 0
    elif free < 0 and row and sum(sizes):
        fit = max(0, sum(sizes) + free) / sum(sizes)
        sizes = [s * fit for s in sizes]
    free = max(0, free)
    pen, between = {"Center": (free / 2, 0), "End": (free, 0), "SpaceBetween": (0, free / (len(ids) - 1) if len(ids) > 1 else 0)}.get(parent["justify"], (0, 0))
    result = {}
    for i, length in zip(ids, sizes):
        room = inner[2 + across]
        thick = room if items[i][anchor[across]] == "Stretch" else items[i][size[across]]
        side = {"Center": (room - thick) / 2, "End": room - thick}.get(parent["align"], 0)
        a, b = inner[along] + pen, inner[across] + side
        result[i] = (a, b, length, thick) if row else (b, a, thick, length)
        pen += length + gap + between
    return result
