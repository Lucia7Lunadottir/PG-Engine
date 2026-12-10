"""«Свойства (новые)» настоящими виджетами Qt: дерево элементов из C# (PG.Ui/UiWidgets.cs) → виджеты, правки — обратно, с отменой."""
from PyQt6.QtWidgets import QCheckBox, QComboBox

from pg_editor.core import presets
from pg_editor.widgets.fields import EDITORS
from pg_editor.panels.extensions.widget_view import WidgetView, kind
from test_engine import built, wait
from test_play import errors, game, pause                        # noqa: F401

VIEW = "builtin:inspector"


def view_of(win):
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views[VIEW]
    assert isinstance(view, WidgetView)
    return view


@built
def test_fields_are_real_widgets_and_edit_with_undo(game):      # noqa: F811
    win = game
    view = view_of(win)
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [lamp])
    wait(lambda: view.widget_of("Intensity") is not None, 20000)
    assert "Light" in view.texts() and "Transform" in view.texts() and "▾" in view.texts()      # шапка как у старых: стрелка отдельно от имени
    light = lambda: win.doc.data["scene"][lamp]["components"]["Light"]     # noqa: E731
    # число — тем же полем, что в старых «Свойствах» (его тянут мышью и печатают)
    field = view.widget_of("Intensity", "float")
    assert isinstance(field, EDITORS["float"])
    count = win.doc.undo.count()
    field.edited.emit(4.5)
    wait(lambda: light()["Intensity"] == 4.5, 20000)
    assert win.doc.undo.count() == count + 1
    # галочка
    shadows, before = view.widget_of("Cast Shadows", "check"), light()["CastShadows"]
    assert isinstance(shadows, QCheckBox)
    shadows.click()
    wait(lambda: light()["CastShadows"] != before, 20000)
    # список
    kinds = view.widget_of("Type", "select")
    assert isinstance(kinds, QComboBox) and kinds.findData("Point") >= 0
    kinds.activated.emit(kinds.findData("Point"))
    wait(lambda: light()["Type"] == "Point", 20000)
    # правка снаружи видна в виджете, а то, что печатают сейчас, не сбивается
    win.doc.patch("x", "scene", lamp, ["components", "Light", "Intensity"], 7.0)
    wait(lambda: view.widget_of("Intensity", "float").box.value() == 7, 20000)
    win.doc.undo.undo()
    assert not errors(win), errors(win)


@built
def test_foldout_closes_and_the_same_widgets_stay(game):         # noqa: F811
    """Свернули раздел — поля спрятаны; развернули — это те же виджеты, а не новые."""
    win = game
    view = view_of(win)
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [lamp])
    wait(lambda: view.widget_of("Intensity") is not None, 20000)
    field = view.widget_of("Intensity", "float")
    view.widget_of("Light").click()
    wait(lambda: not field.isVisibleTo(view), 20000)
    wait(lambda: "▸" in view.texts(), 20000)
    view.widget_of("Light").click()
    wait(lambda: field.isVisibleTo(view), 20000)
    assert view.widget_of("Intensity", "float") is field


def test_kinds_of_elements():
    assert kind({"t": "input", "a": {"type": "checkbox"}}) == "check"
    assert kind({"t": "select"}) == "select" and kind({"t": "p", "x": "a"}) == "label"
    assert kind({"t": "div", "c": ["unity-base-field"], "n": [{"t": "p"}]}) == "row"
    assert kind({"t": "div", "c": ["pg-strip"], "n": [{"t": "div"}]}) == "drawn"           # кривая: пока в старых «Свойствах»


@built
def test_looks_like_the_old_properties(game):                   # noqa: F811
    """Её слова 10.12: «Новые Свойства… красоты больше нет». Те же редакторы и имена из style.qss, что у старых «Свойств»."""
    from PyQt6.QtWidgets import QSlider, QWidget
    win = game
    view = view_of(win)
    lamp = presets.create(win.doc, "spot")
    win.doc.select("scene", [lamp])
    wait(lambda: view.widget_of("Intensity") is not None, 20000)
    position = view.widget_of("Position", "vec3")
    assert isinstance(position, EDITORS["vec3"]) and [b.property("axis") for b in position.boxes] == ["X", "Y", "Z"]
    assert {w.objectName() for w in view.findChildren(QWidget)} >= {"card", "cardHead", "cardTitle", "addComponent"}
    assert view.widget_of("Softness", "slider-float").findChildren(QSlider)
    place = lambda: win.doc.data["scene"][lamp]["components"]["Transform"]["Position"]     # noqa: E731
    before = list(place())
    position.boxes[1].setValue(2.5)                              # одна ось — правится только она
    wait(lambda: place()[1] == 2.5, 20000)
    assert place()[0] == before[0] and place()[2] == before[2]
