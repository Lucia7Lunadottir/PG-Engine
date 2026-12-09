"""Виды виджетов для окна на C# (WidgetView): как виджет создать и как показать в нём значение элемента.
Новый вид элемента — новый класс здесь и строка в KINDS; WidgetView про виды ничего не знает."""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QCheckBox, QComboBox, QHBoxLayout, QLabel, QLineEdit, QProgressBar, QPushButton, QSlider, QVBoxLayout, QWidget

from ...core.schema import Field
from ...kit import call, tr
from ...widgets.component_icons import COMPONENTS, component_icon
from ...widgets.fields import EDITORS
from .widget_look import SLIDER_STEPS, _text


class Made:
    """Виджет одного элемента: вид, сам виджет, раскладка детей (у контейнеров), последние дети и элемент."""
    def __init__(self, kind_, widget, layout=None):
        self.kind, self.widget, self.layout, self.children, self.node = kind_, widget, layout, [], {}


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


class Label(Kind):
    def make(self, name, tell, view):
        label = QLabel()
        label.setWordWrap(True)
        return Made(name, label)

    def show(self, made, node, a):
        text = _text(node)
        if made.widget.text() != text:
            made.widget.setText(text)
        if len(text) <= 2 and "unity-base-field__label" in node.get("c", ()):       # X, Y, Z у вектора — узкие
            node["c"] = [*node["c"], "pg-short"]


class Button(Kind):
    def make(self, name, tell, view):
        button = QPushButton()
        button.clicked.connect(lambda _=False: tell("press"))
        return Made(name, button)

    def show(self, made, node, a):
        text, w = _text(node), made.widget
        if w.text() == text:
            return
        w.setText(text)
        component = text.lstrip("▾▸ ").strip()
        if "unity-foldout__toggle" in node.get("c", ()) and component in COMPONENTS:      # значок компонента, как в старых «Свойствах»
            w.setIcon(component_icon(component))


class Drawn(Kind):
    """Кривые, градиент, якоря, волна звука: виджетов для них нет — кнопка «в старых «Свойствах»»."""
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
        return Made(name, line)

    def show(self, made, node, a):
        w = made.widget
        if not w.hasFocus() and w.text() != a.get("value", ""):        # курсор не сбиваем, пока печатают
            w.setText(a.get("value", ""))
        w.setPlaceholderText(a.get("placeholder", ""))


def _range(a):
    return float(a.get("min", 0) or 0), float(a.get("max", 100) or 100)


class Slider(Kind):
    def make(self, name, tell, view):
        slider = QSlider(Qt.Orientation.Horizontal)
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


class Progress(Kind):
    def make(self, name, tell, view):
        return Made(name, QProgressBar())

    def show(self, made, node, a):
        made.widget.setRange(0, 1000)
        made.widget.setValue(round(float(a.get("value", 0) or 0) * 1000))


KINDS = {"row": Box(), "column": Box(), "label": Label(), "button": Button(), "drawn": Drawn(), "check": Check(), "line": Line(),
         "slider": Slider(), "select": Select(), "float": Own(), "int": Own(), "color": Own(), "progress": Progress()}
