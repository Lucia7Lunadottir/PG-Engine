"""Кривые и градиенты частиц в «Свойствах»."""
import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest

from helpers import drag, editors
from pg_editor.core import presets, ramps


def field(win, name):
    return next(field_editor for path, field_editor in editors(win) if path[-1] == name)


@pytest.fixture
def dust(win):
    win.dust = presets.create(win.doc, "particles")
    return win


def value(win, name):
    return win.doc.data["scene"][win.dust]["components"]["ParticleSystem"][name]


@pytest.mark.parametrize("bad", [5, None, [], [[1], "x", [0, "a"]], [["a", 1]]])
def test_bad_curves_are_flat(bad):
    assert ramps.clean(bad) == [[0.0, 1.0]] and ramps.clean_colors(bad) == [[0.0, "#ffffff", 1.0]]


def test_curve_goes_through_points_without_overshoot():
    keys = [[0.0, 0.0], [.3, 5.0], [.6, 5.5], [1.0, 5.5]]
    values = [ramps.at(keys, index / 100) for index in range(101)]
    assert max(values) <= 5.51 and all(next_value >= item_value - 1e-9 for item_value, next_value in zip(values, values[1:])) and ramps.at(keys, .3) == pytest.approx(5)
    assert ramps.color_at([[0.0, "#000000", 0.0], [1.0, "#ffffff", 1.0]], .5) == ("#808080", .5)


def test_curve_points_are_dragged_added_removed_and_undone(dust):
    strip = field(dust, "SizeOverLife").strip
    strip.resize(220, 96)
    drag(strip, strip.point(1), strip.point(1) - QPointF(0, 1000))
    assert value(dust, "SizeOverLife")[1] != [1.0, .25] and value(dust, "SizeOverLife")[1][1] > 1
    dust.doc.undo.undo()
    assert value(dust, "SizeOverLife") == [[0.0, 1.0], [1.0, .25]]
    QTest.mouseDClick(strip, Qt.MouseButton.LeftButton, pos=QPointF(110, 80).toPoint())
    assert len(value(dust, "SizeOverLife")) == 3
    QTest.mouseClick(strip, Qt.MouseButton.RightButton, pos=strip.point(1).toPoint())
    assert value(dust, "SizeOverLife") == [[0.0, 1.0], [1.0, .25]]


def test_gradient_color_and_opacity(dust):
    editor = field(dust, "Colors")
    editor.strip.resize(220, 46)
    QTest.mousePress(editor.strip, Qt.MouseButton.LeftButton, pos=editor.strip.point(3).toPoint())
    QTest.mouseRelease(editor.strip, Qt.MouseButton.LeftButton, pos=editor.strip.point(3).toPoint())
    editor.color.edited.emit("#00ff00")
    editor.opacity.setValue(50)
    assert value(dust, "Colors")[3] == [1.0, "#00ff00", .5]


@pytest.mark.parametrize("name", ["fire", "smoke", "sparks", "magic", "explosion", "snow"])
def test_ready_sets_fit_the_fields(name):
    from pg_editor.core import schema
    fields = {component_field.name: component_field for component_field in schema.COMPONENTS["ParticleSystem"]}
    for key, item_value in schema.COMPONENT_PRESETS["ParticleSystem"][name].items():
        assert schema.valid(item_value, fields[key]), key
        assert not fields[key].options or fields[key].kind != "enum" or item_value in fields[key].options
