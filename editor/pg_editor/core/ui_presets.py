"""Готовые элементы интерфейса, как в меню UI. Элемент — дерево: (имя, компоненты, дети)."""
from copy import deepcopy

from . import rects, schema
from .document import new_id

ACCENT = "#5b3d91"
DARK = "#1c1826"


def _rect(width, height, **values):
    return {"RectTransform": {"Size": [float(width), float(height)], **values}}


def _fill(left=0.0, top=0.0, right=0.0, bottom=0.0):
    """Растянут по родителю с отступами."""
    return {"RectTransform": {"AnchorMin": [0.0, 0.0], "AnchorMax": [1.0, 1.0], "Size": [-left - right, -top - bottom], "Position": [(left - right) / 2, (bottom - top) / 2]}}


def _image(color, **values):
    return {"Image": {"Color": color, **values}}


# «@Имя» в поле-ссылке — ребёнок с этим именем
ELEMENTS = {
    "canvas": ("Canvas", {**_rect(0, 0), "Canvas": {}}, ()),
    "ui_empty": ("Empty", _rect(300, 200), ()),
    "ui_image": ("Image", {**_rect(200, 200), "Image": {}}, ()),
    "ui_panel": ("Panel", {**_fill(), **_image(DARK, Alpha=.8)}, ()),
    "ui_text": ("Text", {**_rect(400, 80), "Text": {"Value": "Text"}}, ()),
    "ui_button": ("Button", {**_rect(320, 80), **_image(ACCENT, Radius=12.0), "Button": {}}, (("Text", {**_fill(), "Text": {"Value": "Button"}}, ()),)),
    "ui_bar": ("Bar", {**_rect(400, 32), **_image(DARK, Radius=16.0)}, (("Fill", {**_fill(), **_image("#e0527d", Radius=16.0, Type="Filled", FillAmount=.7, BlocksClicks=False)}, ()),)),
    "ui_slider": ("Slider", {**_rect(400, 40), "Slider": {"Fill": "@Fill", "Handle": "@Handle"}}, (
        ("Background", {"RectTransform": {"AnchorMin": [0.0, .5], "AnchorMax": [1.0, .5], "Size": [0.0, 12.0]}, **_image(DARK, Radius=6.0)}, ()),
        ("Fill", {"RectTransform": {"AnchorMin": [0.0, .5], "AnchorMax": [.5, .5], "Size": [0.0, 12.0]}, **_image("#a67be8", Radius=6.0)}, ()),
        ("Handle", {"RectTransform": {"AnchorMin": [.5, .5], "AnchorMax": [.5, .5], "Size": [32.0, 32.0]}, **_image("#ffffff", Radius=16.0)}, ()))),
    "ui_toggle": ("Toggle", {**_rect(48, 48), **_image(DARK, Radius=8.0), "Toggle": {"Mark": "@Mark"}}, (("Mark", {**_fill(10, 10, 10, 10), **_image("#a67be8", Radius=4.0)}, ()),)),
    "ui_input": ("Input", {**_rect(400, 64), **_image(DARK, Radius=8.0), "Text": {"Align": "Left", "FontSize": 28.0, "Wrap": False}, "InputField": {"Placeholder": "Name"}}, ()),
    "ui_dropdown": ("Dropdown", {**_rect(400, 64), **_image(DARK, Radius=8.0), "Text": {"FontSize": 28.0, "Wrap": False}, "Dropdown": {"Options": "Low, Medium, High"}}, ()),
    "ui_edge": ("Edge", {**_rect(0, 0), "Edge": {}}, ()),
    "ui_row": ("Row", {**_rect(600, 120), "HorizontalLayoutGroup": {"Spacing": 12.0}}, ()),
    "ui_column": ("Column", {**_rect(320, 400), "VerticalLayoutGroup": {"Spacing": 12.0}}, ()),
    "ui_grid": ("Grid", {**_rect(460, 460), "GridLayoutGroup": {"Spacing": [12.0, 12.0]}}, ()),
    "ui_scroll": ("Scroll", {**_rect(500, 400), **_image(DARK, Radius=8.0), "ScrollRect": {}, "VerticalLayoutGroup": {"Spacing": 8.0, "Left": 12.0, "Right": 20.0, "Top": 12.0, "Bottom": 12.0}}, ()),
}


def _records(doc, spec, parent, order):
    """Дерево -> {id: запись}; первый — корень."""
    name, parts, children = spec
    root = new_id()
    components = {key: {**schema.defaults(schema.COMPONENTS[key]), **deepcopy(values)} for key, values in {"Transform": {}, **parts}.items()}
    result = {root: {"name": name, "parent": parent, "active": True, "folder": False, "order": order, "components": components}}
    named = {}
    for index, child in enumerate(children):
        own = _records(doc, child, root, order + index + 1)
        named[child[0]] = next(iter(own))
        result |= own
    for values in components.values():
        for field, value in values.items():
            if isinstance(value, str) and value.startswith("@"):
                values[field] = named.get(value[1:], "")
    return result


def free_name(doc, name, parent):
    """Button, Button 2, Button 3…: по имени элемент ищут из кода."""
    taken = {entity["name"] for entity in doc.data["scene"].values() if entity["parent"] == parent}
    result = name
    number = 2
    while result in taken:
        result, number = f"{name} {number}", number + 1
    return result


def create(doc, preset, parent=None, values=None):
    """Создать элемент в parent или в выделенном; холста нет — сначала он. Одна отмена на всё."""
    scene = doc.data["scene"]
    changes = {}
    if preset != "canvas":
        chosen = parent or (doc.selection["scene"][-1] if doc.selection["scene"] else None)
        parent = chosen if chosen in scene and rects.canvas_of(scene, chosen) else next(iter(rects.canvases(scene)), None)
        if parent is None:
            changes = _records(doc, ELEMENTS["canvas"], None, doc.next_order("scene"))
            parent = next(iter(changes))
        elif not rects.is_element(scene[parent]):
            parent = rects.canvas_of(scene, parent)
    made = _records(doc, ELEMENTS[preset], parent, doc.next_order("scene") + len(changes))
    root = next(iter(made))
    made[root]["name"] = free_name(doc, made[root]["name"], parent)
    for component, fields in (values or {}).items():
        made[root]["components"][component] |= fields
    doc.edit("edit.create", "scene", {**changes, **made})
    doc.select("scene", [root])
    return root


# --- старый холст ------------------------------------------------------------------------------------
def from_old(items, next_order):
    """До 08.12.2026 интерфейс лежал отдельно от сцены. Переводим его в объекты: {id: запись}."""
    if not items:
        return {}
    canvas = new_id()
    result = {canvas: _entity("Canvas", None, next_order, {"RectTransform": {}, "Canvas": {"Reference": [1280.0, 800.0], "Match": 1.0}})}
    for item_id, old in items.items():
        if not isinstance(old, dict) or old.get("type") not in _OLD:
            continue
        parent = old.get("parent")
        result[item_id] = item = _entity(str(old.get("name") or old["type"]), parent if parent in items else canvas, next_order + 1 + float(old.get("order", 0)), {"RectTransform": _old_rect(old), **_OLD[old["type"]](old)})
        item["active"] = old.get("active", True) is not False
        if old["type"] == "Button":
            result[new_id()] = _entity("Text", item_id, 0, {**_fill(), "Text": _old_text(old)})
    return result


def _entity(name, parent, order, parts):
    return {"name": name, "parent": parent, "active": True, "folder": False, "order": order, "components": {"Transform": {}, **parts}}


def _old_rect(old):
    def axis(anchor, offset, size, far):
        if anchor == "Stretch":
            return 0.0, 1.0, 0.0, -2 * offset
        if anchor == "Center":
            return .5, .5, offset, size
        return (1.0, 1.0, -(offset + size / 2), size) if anchor == far else (0.0, 0.0, offset + size / 2, size)
    numbers = {key_name: float(old.get(key_name, 0) or 0) for key_name in "xywh"}
    ax, bx, px, width = axis(old.get("anchor_x", "Left"), numbers["x"], numbers["w"], "Right")
    # у старого холста ось вниз, у нового вверх
    ay, by, py, height = axis({"Top": "Bottom", "Bottom": "Top"}.get(old.get("anchor_y", "Top"), old.get("anchor_y", "Top")), numbers["y"], numbers["h"], "Bottom")
    return {"AnchorMin": [ax, ay], "AnchorMax": [bx, by], "Pivot": [.5, .5], "Position": [px, -py if old.get("anchor_y") == "Center" else py], "Size": [width, height]}


def _old_image(old):
    return {"Color": old.get("color", "#ffffff"), "Alpha": float(old.get("opacity", 1)), "Radius": float(old.get("radius", 0)), "Sprite": old.get("source", "")}


def _old_text(old):
    return {"Value": old.get("text", ""), "FontSize": float(old.get("font_size", 24)), "Color": old.get("text_color", "#ffffff"), "Bold": bool(old.get("bold", False))}


_OLD = {
    "Empty": lambda old: {}, "Panel": lambda old: {"Image": _old_image(old)}, "Image": lambda old: {"Image": _old_image(old)}, "Text": lambda old: {"Text": _old_text(old)},
    "Button": lambda old: {"Image": _old_image(old), "Button": {"OnClick": old.get("on_click", [])}},
    "ProgressBar": lambda old: {"Image": {**_old_image(old), "Type": "Filled", "FillAmount": float(old.get("value", 1))}},
}
