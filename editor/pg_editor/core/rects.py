"""Элементы интерфейса на холсте: якоря и рамки. Ось Y у RectTransform вверх, а рамка (x, y, ширина, высота) — от левого верхнего угла."""
RECT = "RectTransform"
CANVAS = "Canvas"
# якорь по имени: (от, до) в долях родителя
ACROSS = {"Left": (0.0, 0.0), "Center": (.5, .5), "Right": (1.0, 1.0), "Stretch": (0.0, 1.0)}
DOWN = {"Top": (1.0, 1.0), "Center": (.5, .5), "Bottom": (0.0, 0.0), "Stretch": (0.0, 1.0)}
GROUPS = ("HorizontalLayoutGroup", "VerticalLayoutGroup", "GridLayoutGroup")


def edges(rect, parent):
    """Где якоря: левый, правый, верхний и нижний край, в точках."""
    x, y, w, h = parent
    (ax, ay), (bx, by) = rect["AnchorMin"], rect["AnchorMax"]
    return x + ax * w, x + bx * w, y + (1 - by) * h, y + (1 - ay) * h


def box(rect, parent):
    left, right, top, bottom = edges(rect, parent)
    (px, py), (mx, my) = rect["Pivot"], rect["Position"]
    w = max(0.0, right - left + rect["Size"][0])
    h = max(0.0, bottom - top + rect["Size"][1])
    return left + (right - left) * px + mx - px * w, bottom + (top - bottom) * py - my - (1 - py) * h, w, h


def placed(rect, where, parent):
    """Обратно: поставить элемент в рамку where. Возвращает RectTransform с новыми Position и Size."""
    left, right, top, bottom = edges(rect, parent)
    x, y, w, h = where
    px, py = rect["Pivot"]
    position = [x + px * w - left - (right - left) * px, bottom + (top - bottom) * py - y - (1 - py) * h]
    return {**rect, "Position": [round(v, 3) for v in position], "Size": [round(w - right + left, 3), round(h - bottom + top, 3)]}


def anchored(rect, across, down, parent, snap=False):
    """Сменить якоря, не сдвинув элемент. snap — заодно прижать к ним."""
    now = box(rect, parent)
    (ax, bx), (ay, by) = ACROSS[across], DOWN[down]
    new = {**rect, "AnchorMin": [ax, ay], "AnchorMax": [bx, by]}
    if not snap:
        return placed(new, now, parent)
    pivot = [new["Pivot"][0] if across == "Stretch" else ax, new["Pivot"][1] if down == "Stretch" else ay]
    return {**new, "Pivot": pivot, "Position": [0.0, 0.0], "Size": [0.0 if across == "Stretch" else now[2], 0.0 if down == "Stretch" else now[3]]}


def names_of(rect):
    """Как называются якоря; None — свои."""
    (ax, ay), (bx, by) = rect["AnchorMin"], rect["AnchorMax"]
    return (next((n for n, v in ACROSS.items() if v == (ax, bx)), None), next((n for n, v in DOWN.items() if v == (ay, by)), None))


# --- сцена -------------------------------------------------------------------------------------
def is_element(item):
    return RECT in item["components"]


def canvas_of(scene, item_id):
    """Холст, на котором лежит объект; None — не на холсте."""
    while item_id in scene:
        if CANVAS in scene[item_id]["components"]:
            return item_id
        item_id = scene[item_id]["parent"]
    return None


def canvases(scene):
    return sorted((i for i, e in scene.items() if CANVAS in e["components"]), key=lambda i: scene[i].get("order", 0))


def inside(scene, canvas):
    """Холст и всё, что на нём: {id: запись}."""
    children = {}
    for i, e in scene.items():
        children.setdefault(e["parent"], []).append(i)
    result = {}
    queue = [canvas]
    while queue:
        i = queue.pop()
        result[i] = scene[i]
        queue += children.get(i, ())
    return result


def size_of(scene, canvas):
    return tuple(scene[canvas]["components"][CANVAS]["Reference"])


def box_of(scene, item_id):
    """Рамка элемента на холсте, если его не расставляет группа."""
    item = scene[item_id]
    if CANVAS in item["components"]:
        return 0.0, 0.0, *size_of(scene, item_id)
    parent = item["parent"]
    around = box_of(scene, parent) if parent in scene and canvas_of(scene, parent) else (0.0, 0.0, 1920.0, 1080.0)
    return box(item["components"][RECT], around) if RECT in item["components"] else around


def with_parent(scene, item_id, parent):
    """Копия записи в другом родителе: на экране элемент остаётся там же."""
    item = {**scene[item_id], "parent": parent}
    if not is_element(item) or canvas_of(scene, parent) is None or canvas_of(scene, item_id) is None:
        return item
    if any(g in scene[parent]["components"] for g in GROUPS):
        return item                             # место выберет группа
    rect = placed(item["components"][RECT], box_of(scene, item_id), box_of(scene, parent))
    return {**item, "components": {**item["components"], RECT: rect}}


def screen_in(canvas, width, height):
    """Размер экрана в точках холста."""
    (rw, rh), match = canvas["Reference"], canvas["Match"]
    scale = (width / max(1, rw)) ** (1 - match) * (height / max(1, rh)) ** match
    return width / scale, height / scale
