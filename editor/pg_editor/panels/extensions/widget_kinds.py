"""Виды виджетов для окна на C# (WidgetView): как виджет создать и как показать в нём значение элемента.
Новый вид элемента — новый класс здесь и строка в KINDS; WidgetView про виды ничего не знает."""
from pathlib import Path

from PyQt6.QtCore import QSize, Qt
from PyQt6.QtGui import QIcon
from PyQt6.QtWidgets import QCheckBox, QComboBox, QHBoxLayout, QLabel, QLineEdit, QProgressBar, QPushButton, QVBoxLayout, QWidget

from ...core.schema import Field
from ...kit import call, tr
from ...widgets.component_icons import COMPONENTS, component_icon
from ...widgets.fields import EDITORS
from .widget_look import SLIDER_STEPS, _text
from ...widgets.safe_slider import SafeSlider


class Made:
    """Виджет одного элемента: вид, сам виджет, раскладка детей (у контейнеров), последние дети и элемент."""
    def __init__(self, kind_, widget, layout=None):
        self.kind = kind_
        self.widget = widget
        self.layout = layout
        self.children = []
        self.node = {}


class Kind:
    """tell(вид, **значения) — сообщить процессу окон: «set» с value или «press»."""
    def make(self, name, tell, view):
        raise NotImplementedError

    def show(self, made, node, a):
        """По умолчанию показывать нечего."""


class Box(Kind):
    def make(self, name, tell, view):
        box = QWidget()
        layout = QHBoxLayout(box) if name == "row" else QVBoxLayout(box)
        layout.setContentsMargins(0, 0, 0, 0)
        layout.setSpacing(8 if name == "row" else 6)
        return Made(name, box, layout)


def _component(text):
    """Имя компонента по надписи: «Mesh Renderer» — MeshRenderer (её снимок 10.12: у него был значок Transform). None — не компонент."""
    for name in (text, text.replace(" ", "")):
        if name in COMPONENTS:
            return name
    return None


class Label(Kind):
    def make(self, name, tell, view):
        label = QLabel()
        label.setWordWrap(True)
        return Made(name, label)

    def show(self, made, node, a):
        text = _text(node)
        size = 22 if "pg-object-icon" in node.get("c", ()) else 18 if "pg-card-icon" in node.get("c", ()) else 0
        if size:                                            # значок объекта у имени и компонента в шапке, как в старых «Свойствах»
            if made.widget.property("icon") != text:
                made.widget.setProperty("icon", text)
                made.widget.setPixmap(component_icon(_component(text) or "Transform").pixmap(QSize(size, size)))
            return
        if made.widget.text() != text:
            made.widget.setText(text)
        if len(text) <= 2 and "unity-base-field__label" in node.get("c", ()):       # X, Y, Z у вектора — узкие
            node["c"] = [*node["c"], "pg-short"]


class Button(Kind):
    def make(self, name, tell, view):
        button = QPushButton()
        made = Made(name, button)
        made.view = view
        made.picture = ""
        # стрелка шапки карточки — отдельная кнопка, но нажимает свёртку карточки (её ключ в «for»)
        button.clicked.connect(lambda _=False: tell("press", **({"key": made.node["a"]["for"]} if "for" in made.node.get("a", {}) else {})))
        return made

    def show(self, made, node, a):
        text = _text(node)
        w = made.widget
        self._picture(made, node)
        if "pg-brush" in node.get("c", ()):             # форма кисти Terrain: выбранная — нажата
            w.setCheckable(True)
            w.setChecked("pg-brush-on" in node.get("c", ()))
        if w.text() == text:
            return
        w.setText(text)
        component = _component(text.lstrip("▾▸ ").strip())
        if "unity-foldout__toggle" in node.get("c", ()) and "pg-card-name" not in node.get("c", ()) and component:
            w.setIcon(component_icon(component))
            w.setIconSize(QSize(18, 18))

    @staticmethod
    def _picture(made, node):
        """Кнопка с картинкой внутри (форма кисти Terrain) — значок на кнопке; путь — от папки проекта или полный."""
        src = _picture_of(node)
        if src == made.picture:
            return
        made.picture = src
        project = getattr(getattr(made.view, "context", None), "project", None)
        path = Path(src) if Path(src).is_absolute() else Path(project or "") / src
        made.widget.setIcon(QIcon(str(path)) if src and path.is_file() else QIcon())
        made.widget.setIconSize(QSize(32, 32))


def _picture_of(node):
    """Картинка внутри кнопки (элемент Image): путь к файлу или пусто."""
    return next((c.get("a", {}).get("src", "") for c in node.get("n", ()) if c.get("t") == "img"), "")


class Drawn(Kind):
    """Нарисованный элемент, для которого виджета ещё нет, — кнопка «в старых «Свойствах»». Кривые, градиенты, якоря,
    волна звука и слои Terrain уже свои (widget_refs.py); это — на случай нового нарисованного элемента."""
    def make(self, name, tell, view):
        button = QPushButton()
        call(button.setText, tr("inspector.drawn"))
        button.setFlat(True)
        button.clicked.connect(lambda _=False: view.drawn_wanted.emit())
        return Made(name, button)


class Check(Kind):
    def make(self, name, tell, view):
        box = QCheckBox()
        box.clicked.connect(lambda on: tell("set", value="true" if on else "false"))
        return Made(name, box)

    def show(self, made, node, a):
        w = made.widget
        w.blockSignals(True)
        w.setTristate("mixed" in a)
        w.setCheckState(Qt.CheckState.PartiallyChecked if "mixed" in a else Qt.CheckState.Checked if "checked" in a else Qt.CheckState.Unchecked)
        w.blockSignals(False)


class Line(Kind):
    def make(self, name, tell, view):
        line = QLineEdit()

        def typed():
            if line.isModified():
                line.setModified(False)
                tell("set", value=line.text())
        line.editingFinished.connect(typed)
        made = Made(name, line)
        line.textEdited.connect(lambda text: "pg-live" in made.node.get("c", ()) and tell("set", value=text))      # поиск: по букве
        return made

    def show(self, made, node, a):
        w = made.widget
        if not w.hasFocus() and w.text() != a.get("value", ""):        # курсор не сбиваем, пока печатают
            w.setText(a.get("value", ""))
        w.setPlaceholderText(a.get("placeholder", ""))


def _range(a):
    return float(a.get("min", 0) or 0), float(a.get("max", 100) or 100)


class Slider(Kind):
    def make(self, name, tell, view):
        slider = SafeSlider(Qt.Orientation.Horizontal)
        slider.setRange(0, SLIDER_STEPS)
        made = Made(name, slider)

        def value():
            low, high = _range(made.node.get("a", {}))
            return f"{low + (high - low) * slider.value() / SLIDER_STEPS:g}"
        slider.sliderReleased.connect(lambda: tell("set", value=value()))
        slider.valueChanged.connect(lambda _v: slider.isSliderDown() or tell("set", value=value()))
        return made

    def show(self, made, node, a):
        w = made.widget
        if w.isSliderDown():
            return
        low, high = _range(a)
        w.blockSignals(True)
        w.setValue(round((float(a.get("value", low) or low) - low) / max(high - low, 1e-6) * SLIDER_STEPS))
        w.blockSignals(False)


class Select(Kind):
    def make(self, name, tell, view):
        box = QComboBox()
        box.activated.connect(lambda i: tell("set", value=box.itemData(i)))
        return Made(name, box)

    def show(self, made, node, a):
        box = made.widget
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


class Own(Kind):
    """Поле числа или цвета из старых «Свойств» (widgets/fields.py): тот же вид — тянуть мышью, выбрать цвет."""
    def make(self, name, tell, view):
        editor = EDITORS[name](Field("value", name, "#ffffff" if name == "color" else 0))
        editor.edited.connect(lambda value: tell("set", value=str(value) if name == "color" else f"{value:g}"))
        return Made(name, editor)

    def show(self, made, node, a):
        w = made.widget
        if w.hasFocus() or any(c.hasFocus() for c in w.findChildren(QWidget)):       # пока в нём печатают, не перебивать
            return
        try:
            value = a.get("value", "")
            value = value if made.kind == "color" else (int(float(value)) if made.kind == "int" else float(value))
        except ValueError:
            return
        w.blockSignals(True)
        w.set_value(value)
        w.blockSignals(False)


class Vector(Kind):
    """Вектор редактором старых «Свойств»: оси с цветной полосой, тянуть мышью. Каждая ось — своё поле движка (keys)."""
    def make(self, name, tell, view):
        editor = EDITORS[name](Field("value", name, [0] * int(name[-1])))
        made = Made(name, editor)

        def edited(values):
            keys = made.node["a"]["keys"].split(",")
            before = _numbers(made.node["a"]["value"])
            for key, value, old in zip(keys, values, before):
                if abs(value - old) > 1e-9:
                    tell("set", key=key, value=f"{value:g}")
        editor.edited.connect(edited)
        return made

    def show(self, made, node, a):
        w = made.widget
        if not any(c.hasFocus() for c in w.findChildren(QWidget)):
            w.set_value(_numbers(a.get("value", "")))


def _numbers(text):
    try:
        return [float(v) for v in text.split(",") if v]
    except ValueError:
        return []


class FloatSlider(Kind):
    """Число с ползунком — редактор старых «Свойств»; пределы приходят с элементом, поэтому он строится при первом показе."""
    def make(self, name, tell, view):
        holder = QWidget()
        layout = QHBoxLayout(holder)
        layout.setContentsMargins(0, 0, 0, 0)
        made = Made(name, holder)
        made.tell = tell
        made.editor = None
        return made

    def show(self, made, node, a):
        low, high = _range(a)
        if made.editor is None or (made.editor.field.min, made.editor.field.max) != (low, high):
            if made.editor is not None:
                made.editor.deleteLater()
            ramp = next((c[len("pg-ramp-"):] for c in node.get("c", ()) if c.startswith("pg-ramp-")), "")
            made.editor = EDITORS["float"](Field("value", "float", low, min=low, max=high, slider=True, ramp=ramp))
            made.editor.edited.connect(lambda value: made.tell("set", value=f"{value:g}"))
            made.widget.layout().addWidget(made.editor)
        if not any(c.hasFocus() or getattr(c, "isSliderDown", lambda: False)() for c in made.editor.findChildren(QWidget)):
            made.editor.set_value(float(a.get("value", low) or low))


class Progress(Kind):
    def make(self, name, tell, view):
        return Made(name, QProgressBar())

    def show(self, made, node, a):
        made.widget.setRange(0, 1000)
        made.widget.setValue(round(float(a.get("value", 0) or 0) * 1000))


KINDS = {"row": Box(), "column": Box(), "label": Label(), "button": Button(), "drawn": Drawn(), "check": Check(), "line": Line(),
         "slider": Slider(), "select": Select(), "float": Own(), "int": Own(), "color": Own(), "progress": Progress(),
         "vec3": Vector(), "vec2": Vector(), "slider-float": FloatSlider()}
