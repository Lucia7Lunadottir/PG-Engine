"""Как дерево элементов из C# становится видом: какой виджет у элемента, стиль окна, перестановка карточки."""
from ...kit import qt

# элементы, у которых дети в строку; остальные — столбиком
ROW = {"unity-base-field", "pg-card-head", "pg-actions", "pg-rect-grid", "pg-event-row", "pg-layer-row", "pg-anchor-row", "pg-pair", "pg-head",
       "pg-tabs", "pg-palette", "pg-tags", "unity-vector3-field", "unity-vector2-field"}
# рисованные мышью части (кривые, градиент, якоря, звук): виджетов для них нет — пока их правят старые «Свойства»
DRAWN = {"pg-strip", "pg-ramp-bar", "pg-wave", "pg-anchor-grid", "pg-swatch-picture"}
SLIDER_STEPS = 1000

# Как выглядело окно, нарисованное движком (engine/src/PG.Editor/EditorStyle.cs), — теперь стилем Qt. Цвета — из темы редактора.
STYLE = """
WidgetView, WidgetView > QWidget > QWidget {{ background: {base}; }}
QWidget {{ color: {text}; font-size: 13px; }}
QLabel[pg~="unity-base-field__label"] {{ color: {subtext}; min-width: 120px; max-width: 120px; }}
QLabel[pg~="pg-short"] {{ min-width: 0px; max-width: 16px; }}
QLabel[pg~="unity-help-box"], QLabel[pg~="pg-hint"] {{ background: {crust}; border: 1px solid {line}; border-radius: 6px; padding: 8px; color: {subtext}; }}
QPushButton {{ background: {mantle}; color: {text}; border: none; border-radius: 6px; padding: 6px 12px; }}
QPushButton:hover {{ background: {accent}; }}
QPushButton:disabled {{ color: {subtext}; }}
QPushButton[pg~="unity-foldout__toggle"] {{ background: transparent; font-weight: bold; text-align: left; padding: 4px 0; }}
QPushButton[pg~="unity-foldout__toggle"]:hover {{ color: {accent}; }}
QPushButton[pg~="pg-more"] {{ background: transparent; color: {subtext}; padding: 2px 8px; }}
QLineEdit, QComboBox {{ background: {crust}; color: {text}; border: 1px solid {line}; border-radius: 4px; padding: 4px 8px; min-height: 19px; }}
QLineEdit:focus, QComboBox:focus {{ border-color: {accent}; }}
QCheckBox::indicator {{ width: 16px; height: 16px; border-radius: 3px; border: 1px solid {line}; background: {crust}; }}
QCheckBox::indicator:checked {{ background: {accent}; border-color: {accent}; }}
QWidget[pg~="pg-card"] {{ border-top: 1px solid {line}; padding-top: 2px; }}
"""


def style_sheet():
    colors = {name: qt.theme_color(name).name() for name in ("base", "text", "subtext", "crust", "mantle", "accent")}
    line = qt.theme_color("text")
    line.setAlpha(36)
    return STYLE.format(**colors, line=f"rgba({line.red()}, {line.green()}, {line.blue()}, 36)")


# поле движка -> редактор поля из старых «Свойств» (widgets/fields.py): тот же вид и поведение — тянуть мышью, выбрать цвет
OWN_EDITORS = {"unity-float-field": "float", "unity-integer-field": "int", "unity-color-field": "color"}


def reshape(node):
    """Карточка: в движке её «⋮» и галочка висят поверх заголовка (position: absolute). Здесь — в одну строку с заголовком.
    Поле числа и цвета — редактором старых «Свойств»; образец цвета движка не нужен: он есть у редактора."""
    own = next((OWN_EDITORS[c] for c in node.get("c", ()) if c in OWN_EDITORS), None)
    children = [reshape(c) for c in node.get("n", ())]
    if own:
        children = [{**c, "c": [*c.get("c", ()), f"pg-{own}"]} if c["t"] == "input" else c for c in children
                    if "unity-color-field__swatch" not in c.get("c", ())]
    if "pg-card" in node.get("c", ()) and len(children) == 2 and "pg-card-head" in children[1].get("c", ()):
        fold, head = children
        inner = fold.get("n", [])
        if inner and inner[0]["t"] == "button":
            title = {"k": fold["k"] + "/title", "t": "div", "r": True, "c": ["pg-card-title"], "n": [inner[0], head]}
            children = [{**fold, "n": [title, *inner[1:]]}]
    return {**node, "n": children} if children else node


def _classes(node):
    return set(node.get("c", ()))


def kind(node):
    """Какой виджет нужен элементу."""
    tag, a = node["t"], node.get("a", {})
    if _classes(node) & DRAWN:
        return "drawn"
    for own in OWN_EDITORS.values():
        if f"pg-{own}" in _classes(node):
            return own
    if tag == "input":
        return {"checkbox": "check", "range": "slider"}.get(a.get("type", ""), "line")
    if tag in ("button", "select", "progress"):
        return tag
    if tag == "p" or not node.get("n"):
        return "label"
    return "row" if node.get("r") or _classes(node) & ROW else "column"


def _text(node):
    """Текст элемента вместе с текстом детей: у кнопки внутри бывает значок и подпись."""
    return " ".join(t for t in [node.get("x", ""), *(_text(c) for c in node.get("n", ()))] if t)


