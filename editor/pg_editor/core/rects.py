"""Элементы интерфейса на холсте: якоря и рамки. Ось Y у RectTransform вверх, а рамка (x, y, ширина, высота) — от левого верхнего угла."""
RECT = "RectTransform"
CANVAS = "Canvas"
# якорь по имени: (от, до) в долях родителя
ACROSS = {"Left": (0.0, 0.0), "Center": (.5, .5), "Right": (1.0, 1.0), "Stretch": (0.0, 1.0)}
DOWN = {"Top": (1.0, 1.0), "Center": (.5, .5), "Bottom": (0.0, 0.0), "Stretch": (0.0, 1.0)}
GROUPS = ("HorizontalLayoutGroup", "VerticalLayoutGroup", "GridLayoutGroup")


def edges(rect, parent):
    """Где якоря: левый, правый, верхний и нижний край, в точках."""
    x, y, width, height = parent
    (ax, ay), (bx, by) = rect["AnchorMin"], rect["AnchorMax"]
    return x + ax * width, x + bx * width, y + (1 - by) * height, y + (1 - ay) * height


def box(rect, parent):
    left, right, top, bottom = edges(rect, parent)
    (px, py), (mx, my) = rect["Pivot"], rect["Position"]
    width = max(0.0, right - left + rect["Size"][0])
    height = max(0.0, bottom - top + rect["Size"][1])
    return left + (right - left) * px + mx - px * width, bottom + (top - bottom) * py - my - (1 - py) * height, width, height


def placed(rect, where, parent):
    """Обратно: поставить элемент в рамку where. Возвращает RectTransform с новыми Position и Size."""
    left, right, top, bottom = edges(rect, parent)
    x, y, width, height = where
    px, py = rect["Pivot"]
    position = [x + px * width - left - (right - left) * px, bottom + (top - bottom) * py - y - (1 - py) * height]
    return {**rect, "Position": [round(number, 3) for number in position], "Size": [round(width - right + left, 3), round(height - bottom + top, 3)]}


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
    return (next((key for key, value in ACROSS.items() if value == (ax, bx)), None), next((key for key, value in DOWN.items() if value == (ay, by)), None))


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
    return sorted((entity_id for entity_id, value in scene.items() if CANVAS in value["components"]), key=lambda entity_id: scene[entity_id].get("order", 0))


def inside(scene, canvas):
    """Холст и всё, что на нём: {id: запись}."""
    children = {}
    for entity_id, value in scene.items():
        children.setdefault(value["parent"], []).append(entity_id)
    result = {}
    queue = [canvas]
    while queue:
        entity_id = queue.pop()
        result[entity_id] = scene[entity_id]
        queue += children.get(entity_id, ())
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
    if any(group in scene[parent]["components"] for group in GROUPS):
        return item                             # место выберет группа
    rect = placed(item["components"][RECT], box_of(scene, item_id), box_of(scene, parent))
    return {**item, "components": {**item["components"], RECT: rect}}


def screen_in(canvas, width, height):
    """Размер экрана в точках холста."""
    (rw, rh), match = canvas["Reference"], canvas["Match"]
    scale = (width / max(1, rw)) ** (1 - match) * (height / max(1, rh)) ** match
    return width / scale, height / scale
