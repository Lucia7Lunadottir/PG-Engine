"""Как дерево элементов из C# становится видом: какой виджет у элемента, стиль окна, перестановка карточки."""
from ...kit import qt

# элементы, у которых дети в строку; остальные — столбиком
ROW = {"unity-base-field", "pg-card-head", "pg-actions", "pg-rect-grid", "pg-layer-row", "pg-anchor-row", "pg-pair", "pg-head",
       "pg-tabs", "pg-palette", "pg-tags", "unity-vector3-field", "unity-vector2-field"}
# рисованные мышью части (кривые, градиент, якоря, звук): виджетов для них нет — пока их правят старые «Свойства»
DRAWN = {"pg-strip", "pg-ramp-bar", "pg-wave", "pg-anchor-grid", "pg-swatch-picture"}
SLIDER_STEPS = 1000
# класс элемента -> имя виджета в style.qss старых «Свойств»: те же полосы шапок, цветные оси, кнопка «Добавить компонент»
NAMES = {"pg-card": "card", "pg-card-title": "cardHead", "pg-card-name": "cardTitle", "pg-add-button": "addComponent",
         "pg-section-title": "fieldsTitle", "unity-foldout__content": "cardBody"}

# Как выглядело окно, нарисованное движком (engine/src/PG.Editor/EditorStyle.cs), — теперь стилем Qt. Цвета — из темы редактора.
STYLE = """
WidgetView, WidgetView > QWidget > QWidget {{ background: {base}; }}
QWidget {{ color: {text}; font-size: 13px; }}
QLabel[pg~="unity-base-field__label"] {{ color: {subtext}; }}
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
QPushButton[pg~="pg-card-arrow"], QPushButton[pg~="pg-card-name"], QPushButton[pg~="pg-more"] {{ background: transparent; padding: 2px 4px; }}
QPushButton[pg~="pg-card-name"] {{ font-size: 10.5pt; font-weight: 600; text-align: left; }}
QPushButton[pg~="pg-section-title"] {{ border-bottom: 1px solid {line}; border-radius: 0; padding: 7px 0 3px 0; }}
QLabel[pg~="unity-base-field__label"] {{ min-width: 116px; max-width: 116px; }}
QWidget[pg~="pg-pair"] QLabel[pg~="unity-base-field__label"] {{ min-width: 0px; max-width: 16777215px; }}
QWidget[pg~="pg-texture-preview"] QLabel[pg~="pg-hint"] {{ background: transparent; border: none; padding: 2px; }}
QPushButton[pg~="st-page"] {{ background: transparent; text-align: left; padding: 5px 10px 5px 18px; }}
QPushButton[pg~="st-page"]:hover {{ background: {line}; }}
QPushButton[pg~="st-on"], QPushButton[pg~="st-on"]:hover {{ background: {accent}; color: {crust}; }}
QLabel[pg~="st-group"] {{ color: {subtext}; font-weight: 600; padding: 8px 0 2px 6px; }}
QLabel[pg~="st-title"] {{ font-size: 11.5pt; font-weight: 600; }}
QLabel[pg~="st-hint"] {{ color: {subtext}; padding-bottom: 8px; }}
QWidget[pg~="st-window"] {{ margin: 0 12px; }}
"""


def style_sheet():
    colors = {name: qt.theme_color(name).name() for name in ("base", "text", "subtext", "crust", "mantle", "accent")}
    line = qt.theme_color("text")
    line.setAlpha(36)
    return STYLE.format(**colors, line=f"rgba({line.red()}, {line.green()}, {line.blue()}, 36)")


# поле движка -> редактор поля из старых «Свойств» (widgets/fields.py): тот же вид и поведение — тянуть мышью, выбрать цвет
OWN_EDITORS = {"unity-float-field": "float", "unity-integer-field": "int", "unity-color-field": "color",
               "unity-asset-field": "file", "unity-object-field": "entity"}      # файл и объект — со своим окном выбора с поиском и превью


def reshape(tree):
    """Дерево движка → дерево для виджетов старых «Свойств»: тот же вид и те же редакторы (её слова 10.12: «красоты больше нет»)."""
    shaped = _reshape(tree)
    return _with_icon(shaped, _main_component(shaped))


def _reshape(node):
    classes = _classes(node)
    children = [_reshape(child) for child in node.get("n", ())]
    if classes & {"unity-vector3-field", "unity-vector2-field"}:
        children = _vector(node, children)
    elif "unity-slider" in classes:
        children = _slider(children, classes)
    elif own := next((OWN_EDITORS[class_name] for class_name in classes if class_name in OWN_EDITORS), None):
        # поле числа и цвета — редактором старых «Свойств»; образец цвета движка не нужен: он есть у редактора
        children = [{**child, "c": [*child.get("c", ()), f"pg-{own}"]} if child["t"] in ("input", "select") else child for child in children
                    if not {"unity-color-field__swatch", "pg-ping"} & set(child.get("c", ()))]       # ◎ у старых редакторов свой
    elif "pg-live" in classes:              # поле поиска: пометка «слать каждую букву» — самому полю ввода, а не его обёртке
        children = [{**child, "c": [*child.get("c", ()), "pg-live"]} if child["t"] == "input" else child for child in children]
    elif "pg-section" in classes and children:
        children = [{**children[0], "c": [*children[0].get("c", ()), "pg-section-title"]},
                    *({**child, "c": [*child.get("c", ()), "pg-section-content"]} for child in children[1:])]
    if "pg-material" in classes:
        children = _material(node, children)
    if "pg-card" in classes and len(children) == 2 and "pg-card-head" in children[1].get("c", ()):
        children = _card(*children)
    return {**node, "n": children} if children else node


def _material(node, children):
    """Карточка материала: в заголовке шарик-превью, как у старых «Свойств». Файл материала — в подсказке карточки."""
    toggle = next((child for child in children if "unity-foldout__toggle" in child.get("c", ())), None)
    if toggle is None:
        return children
    ball = {"k": node["k"] + "/ball", "t": "p", "c": ["pg-ball"], "a": {"title": node.get("a", {}).get("title", "")}}
    head = {"k": node["k"] + "/head", "t": "div", "r": True, "c": ["pg-material-head"], "n": [ball, toggle]}
    return [head if child is toggle else child for child in children]


def _inputs(node):
    if node["t"] == "input":
        return [node]
    return [found for child in node.get("n", ()) for found in _inputs(child)]


def _vector(node, children):
    """Вектор: подпись и редактор XYZ старых «Свойств» (цветные оси). Каждая ось правится своим полем движка: keys."""
    axes = _inputs(node)
    field = {"k": node["k"] + "/axes", "t": "input", "c": [f"pg-vec{len(axes)}"],
             "a": {"value": ",".join(ax.get("a", {}).get("value", "0") for ax in axes), "keys": ",".join(ax["k"] for ax in axes)}}
    label = [{**child, "c": [*child.get("c", ()), "unity-base-field__label"]} for child in children if child["t"] == "p"][:1]
    return label + [field]


def _slider(children, classes=()):
    """Число с ползунком: один редактор старых «Свойств» вместо ползунка движка и поля рядом. pg-ramp-… — полоса цветов под ним."""
    line = next((child for child in children if "pg-range" in child.get("c", ())), None)
    if line is None:
        return children
    ramps = [class_name for class_name in classes if class_name.startswith("pg-ramp-")]
    return [child for child in children if child["t"] == "p"][:1] + [{**line, "c": [*line.get("c", ()), "pg-slider-float", *ramps]}]


def _card(fold, head):
    """Шапка карточки как у старых: стрелка, значок, галочка, имя, «⋮» — одной полосой (#cardHead)."""
    inner = fold.get("n", [])
    if not inner or inner[0]["t"] != "button":
        return [fold, head]
    toggle = inner[0]
    text = toggle.get("x", "")
    arrow = {"k": toggle["k"] + "/arrow", "t": "button", "c": ["pg-card-arrow"], "x": text[:1], "a": {"for": toggle["k"]}}
    name = {**toggle, "x": text[1:].strip(), "c": [*toggle.get("c", ()), "pg-card-name"]}
    icon = {"k": toggle["k"] + "/icon", "t": "p", "c": ["pg-card-icon"], "x": name["x"]}
    switch = [child for child in head.get("n", ()) if "unity-toggle" in child.get("c", ())]
    rest = [child for child in head.get("n", ()) if child not in switch]
    title = {"k": fold["k"] + "/title", "t": "div", "r": True, "c": ["pg-card-title"], "n": [arrow, icon, *switch, name, *rest]}
    return [{**fold, "n": [title, *inner[1:]]}]


def _main_component(node):
    """Чей значок у объекта: первый компонент после Transform, как в старых «Свойствах»."""
    names = [child.get("x", "") for child in _walk(node) if "pg-card-name" in child.get("c", ())]
    return next((name for name in names if name not in ("Transform", "RectTransform")), names[0] if names else "")


def _walk(node):
    yield node
    for child in node.get("n", ()):
        yield from _walk(child)


def _with_icon(node, component):
    if "pg-head" in node.get("c", ()):
        return {**node, "n": [{"k": node["k"] + "/icon", "t": "p", "c": ["pg-object-icon"], "x": component}, *node.get("n", ())]}
    return {**node, "n": [_with_icon(child, component) for child in node["n"]]} if node.get("n") else node


def _classes(node):
    return set(node.get("c", ()))


def kind(node):
    """Какой виджет нужен элементу."""
    tag = node["t"]
    attributes = node.get("a", {})
    if "pg-more" in _classes(node) and attributes.get("type") == "menu":
        return "menu"                       # «⋮» у карточки: настоящее меню, как в старых «Свойствах»
    if "pg-add-button" in _classes(node) and attributes.get("type") == "add_component":
        return "add_component"              # окошко старых «Свойств»: значки, группы, поиск, стрелки и Enter
    if "pg-swatch" in _classes(node) and attributes.get("type") == "swatch":
        return "swatch"                     # слой Terrain: плитка с цветом и картинкой
    if "pg-wave" in _classes(node) and attributes.get("type") == "wave":
        return "wave"                       # волна звука: виджет старых «Свойств»
    if "pg-anchor-button" in _classes(node) and attributes.get("type") == "anchors":
        return "anchors"                    # якоря RectTransform: кнопка-сетка старых «Свойств»
    if "pg-strip-field" in _classes(node) and attributes.get("type") in ("ramp", "gradient"):
        return attributes["type"]                    # кривая, градиент: редактор старых «Свойств» (widget_refs.Points)
    if "pg-embed" in _classes(node):
        return "embed"                      # другое окно целиком на странице «Настроек» (widget_embed.py)
    if _classes(node) & DRAWN:
        return "drawn"
    if "pg-ball" in _classes(node):
        return "ball"
    for mine in ("vec3", "vec2", "slider-float", *OWN_EDITORS.values()):
        if f"pg-{mine}" in _classes(node):
            return mine
    if tag == "input":
        return {"checkbox": "check", "range": "slider"}.get(attributes.get("type", ""), "line")
    if tag == "img":
        return "image"                      # картинка из проекта (превью текстуры): на шахматке, как в старых «Свойствах»
    if tag == "select" and attributes.get("type") == "search":
        return "search_select"              # длинный список: печатаешь — он сужается (SearchCombo старых «Свойств»)
    if tag in ("button", "select", "progress"):
        return tag
    if tag == "p" or not node.get("n"):
        return "label"
    return "row" if node.get("r") or _classes(node) & ROW else "column"


def _text(node):
    """Текст элемента вместе с текстом детей: у кнопки внутри бывает значок и подпись."""
    return " ".join(text for text in [node.get("x", ""), *(_text(child) for child in node.get("n", ()))] if text)


