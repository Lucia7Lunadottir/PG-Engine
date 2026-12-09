"""Окно на C# настоящими виджетами Qt: процесс окон присылает дерево элементов (engine/src/PG.Ui/UiWidgets.cs), здесь — виджеты по нему.

Дерево приходит заново после каждой правки, но виджеты не строятся заново: по ключу элемента обновляется уже созданный.
Поэтому курсор в поле, фокус и прокрутка не сбиваются, а большое окно не тормозит, как картинка.
Правка в виджете уходит обратно: {"type": "set", "key", "value"} или {"type": "press", "key"}.
"""
from PyQt6 import sip
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import (QCheckBox, QComboBox, QHBoxLayout, QLabel, QLineEdit, QProgressBar, QPushButton, QScrollArea, QSlider,
                             QVBoxLayout, QWidget)

from ...core.schema import Field
from ...kit import call, qt, tr
from ...widgets.fields import EDITORS
from ...widgets.component_icons import COMPONENTS, component_icon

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


class Made:
    """Виджет одного элемента и его ключ."""
    def __init__(self, kind_, widget, layout=None):
        self.kind, self.widget, self.layout, self.children, self.node = kind_, widget, layout, [], {}


class WidgetView(QScrollArea):
    said = pyqtSignal(dict)             # сообщение процессу окон, без имени окна: его добавит хозяин
    drawn_wanted = pyqtSignal()         # нажали «в старых «Свойствах»»

    def __init__(self):
        super().__init__()
        self.setWidgetResizable(True)
        self.made, self.top, self.shown = {}, None, []
        self.setStyleSheet(style_sheet())
        view = self

        def recolor(_theme):            # сменили тему — окно перекрашивается сразу
            if not sip.isdeleted(view):
                view.setStyleSheet(style_sheet())
        qt.on_theme_change(recolor)
        holder = QWidget()
        self.column = QVBoxLayout(holder)
        self.column.setContentsMargins(8, 8, 8, 8)
        self.column.addStretch()
        self.setWidget(holder)

    def start(self):
        """Окно показали (или процесс окон перезапустился): попросить дерево вместо картинки."""
        self.said.emit({"type": "widgets"})

    # --- дерево -> виджеты --------------------------------------------------------------------------------
    def show_tree(self, tree):
        seen, self.shown = set(), []
        top = self._build(reshape(tree), seen)
        if top is not self.top:
            if self.top is not None:
                self.column.removeWidget(self.top)
            self.column.insertWidget(0, top)
            self.top = top
        for widget, visible in self.shown:          # показывать — когда все уже на местах: перенос к новому родителю прячет виджет
            widget.setVisible(visible)
        for key in [k for k in self.made if k not in seen]:          # элементов больше нет
            gone = self.made.pop(key)
            if not sip.isdeleted(gone.widget):
                gone.widget.hide()
                gone.widget.deleteLater()

    def _build(self, node, seen):
        key, want = node["k"], kind(node)
        seen.add(key)
        made = self.made.get(key)
        if made is None or made.kind != want or sip.isdeleted(made.widget):
            made = self.made[key] = self._make(want, key)
        self._update(made, node)
        if made.layout is not None:
            children = [self._build(child, seen) for child in node.get("n", ())]
            if children != made.children:
                for old in made.children:
                    made.layout.removeWidget(old)
                for child in children:
                    made.layout.addWidget(child)
                made.children = children
                classes = node.get("c", ())
                if "pg-card-title" in classes and children:
                    made.layout.setStretch(0, 1)            # заголовок раздела тянется, галочка и «⋮» — справа
                if "unity-foldout__content" in classes:
                    made.layout.setContentsMargins(14, 0, 0, 0)
        self.shown.append((made.widget, not node.get("h")))
        classes = " ".join(node.get("c", ()))
        if made.widget.property("pg") != classes:          # стиль по классам элемента (STYLE)
            made.widget.setProperty("pg", classes)
            made.widget.style().unpolish(made.widget)
            made.widget.style().polish(made.widget)
        made.widget.setEnabled("disabled" not in node.get("a", {}))
        made.node = node
        return made.widget

    def _make(self, want, key):
        def tell(kind_, **values):
            self.said.emit({"type": kind_, "key": key, **values})
        if want in OWN_EDITORS.values():
            return self._own(want, tell)
        return {"row": self._box, "column": self._box, "check": self._check, "slider": self._slider, "line": self._line, "select": self._select,
                "button": self._button, "progress": self._progress, "drawn": self._drawn}.get(want, self._label)(want, tell)

    @staticmethod
    def _box(want, _tell):
        box = QWidget()
        layout = QHBoxLayout(box) if want == "row" else QVBoxLayout(box)
        layout.setContentsMargins(0, 0, 0, 0)
        layout.setSpacing(8 if want == "row" else 6)
        return Made(want, box, layout)

    @staticmethod
    def _own(want, tell):
        editor = EDITORS[want](Field("value", want, "#ffffff" if want == "color" else 0))
        editor.edited.connect(lambda value: tell("set", value=str(value) if want == "color" else f"{value:g}"))
        return Made(want, editor)

    @staticmethod
    def _check(want, tell):
        box = QCheckBox()
        box.clicked.connect(lambda on: tell("set", value="true" if on else "false"))
        return Made(want, box)

    def _slider(self, want, tell):
        slider = QSlider(Qt.Orientation.Horizontal)
        slider.setRange(0, SLIDER_STEPS)
        made = Made(want, slider)
        slider.sliderReleased.connect(lambda: tell("set", value=self._slider_value(made)))
        slider.valueChanged.connect(lambda _v: slider.isSliderDown() or tell("set", value=self._slider_value(made)))
        return made

    @staticmethod
    def _line(want, tell):
        line = QLineEdit()

        def typed():
            if line.isModified():
                line.setModified(False)
                tell("set", value=line.text())
        line.editingFinished.connect(typed)
        return Made(want, line)

    @staticmethod
    def _select(want, tell):
        box = QComboBox()
        box.activated.connect(lambda i: tell("set", value=box.itemData(i)))
        return Made(want, box)

    @staticmethod
    def _button(want, tell):
        button = QPushButton()
        button.clicked.connect(lambda _=False: tell("press"))
        return Made(want, button)

    @staticmethod
    def _progress(want, _tell):
        return Made(want, QProgressBar())

    def _drawn(self, want, _tell):
        button = QPushButton()
        call(button.setText, tr("inspector.drawn"))
        button.setFlat(True)
        button.clicked.connect(lambda _=False: self.drawn_wanted.emit())
        return Made(want, button)

    @staticmethod
    def _label(want, _tell):
        label = QLabel()
        label.setWordWrap(True)
        return Made(want, label)

    @staticmethod
    def _slider_value(made):
        a = made.node.get("a", {})
        low, high = float(a.get("min", 0) or 0), float(a.get("max", 100) or 100)
        return f"{low + (high - low) * made.widget.value() / SLIDER_STEPS:g}"

    def _update(self, made, node):
        a, w = node.get("a", {}), made.widget
        if made.kind == "label":
            text = _text(node)
            if w.text() != text:
                w.setText(text)
            if len(text) <= 2 and "unity-base-field__label" in node.get("c", ()):       # X, Y, Z у вектора — узкие
                node["c"] = [*node["c"], "pg-short"]
        elif made.kind == "button":
            text = _text(node)
            if w.text() != text:
                w.setText(text)
                name = text.lstrip("▾▸ ").strip()
                if "unity-foldout__toggle" in node.get("c", ()) and name in COMPONENTS:      # значок компонента, как в старых «Свойствах»
                    w.setIcon(component_icon(name))
        elif made.kind == "check":
            w.blockSignals(True)
            w.setTristate("mixed" in a)
            w.setCheckState(Qt.CheckState.PartiallyChecked if "mixed" in a else Qt.CheckState.Checked if "checked" in a else Qt.CheckState.Unchecked)
            w.blockSignals(False)
        elif made.kind == "line":
            if not w.hasFocus() and w.text() != a.get("value", ""):        # курсор не сбиваем, пока печатают
                w.setText(a.get("value", ""))
            w.setPlaceholderText(a.get("placeholder", ""))
        elif made.kind == "slider" and not w.isSliderDown():
            low, high = float(a.get("min", 0) or 0), float(a.get("max", 100) or 100)
            w.blockSignals(True)
            w.setValue(round((float(a.get("value", low) or low) - low) / max(high - low, 1e-6) * SLIDER_STEPS))
            w.blockSignals(False)
        elif made.kind == "select":
            self._fill(w, a)
        elif made.kind in ("float", "int", "color") and not w.hasFocus() and not any(c.hasFocus() for c in w.findChildren(QWidget)):
            value = a.get("value", "")
            try:
                value = value if made.kind == "color" else (int(float(value)) if made.kind == "int" else float(value))
            except ValueError:
                return
            w.blockSignals(True)
            w.set_value(value)
            w.blockSignals(False)
        elif made.kind == "progress":
            w.setRange(0, 1000)
            w.setValue(round(float(a.get("value", 0) or 0) * 1000))

    @staticmethod
    def _fill(box, a):
        options = [o for o in a.get("options", "").split("\n") if o]
        labels = a.get("labels", "").split("\n") if a.get("labels") else options
        if [box.itemData(i) for i in range(box.count())] != options or [box.itemText(i) for i in range(box.count())] != labels[:len(options)]:
            box.blockSignals(True)
            box.clear()
            for value, label in zip(options, labels):
                box.addItem(label, value)
            box.blockSignals(False)
        index = box.findData(a.get("value", ""))
        if index != box.currentIndex():
            box.blockSignals(True)
            box.setCurrentIndex(index)
            box.blockSignals(False)

    # --- для тестов и подсказок ----------------------------------------------------------------------------
    def texts(self):
        """Все видимые надписи окна: подписи, кнопки, значения полей."""
        found = []
        for made in self.made.values():
            if sip.isdeleted(made.widget) or not made.widget.isVisibleTo(self):
                continue
            if made.kind in ("label", "button"):
                found.append(made.widget.text())
            elif made.kind == "line":
                found.append(made.widget.text())
        return found

    def widget_of(self, text, kind_=None):
        """Виджет с этой надписью, или поле/галочка в одной строке с такой подписью."""
        for made in self.made.values():
            if sip.isdeleted(made.widget) or made.kind not in ("label", "button") or made.widget.text() != text:
                continue
            if kind_ is None:
                return made.widget
            row = made.widget.parentWidget()
            for other in self.made.values():
                if other.kind == kind_ and not sip.isdeleted(other.widget) and other.widget.parentWidget() is row:
                    return other.widget
        return None
