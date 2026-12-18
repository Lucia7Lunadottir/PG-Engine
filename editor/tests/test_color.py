"""Окошко цвета."""
import pytest
from PyQt6.QtCore import QPoint, QPointF, Qt
from PyQt6.QtGui import QColor
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QWidget

from pg_editor.widgets.color.parts import Dropper
from pg_editor.widgets.color.picker import START, ColorPicker
from helpers import editors


@pytest.fixture
def picker(win, monkeypatch):
    picker = ColorPicker("#ff0000", win)
    store = {}
    monkeypatch.setattr(picker.settings, "value", lambda key: store.get(key))
    monkeypatch.setattr(picker.settings, "setValue", store.__setitem__)
    picker.said = []
    picker.changed.connect(picker.said.append)
    picker._fill_palette()
    picker.show()
    return picker


def test_field_and_strip_by_mouse(picker):
    QTest.mouseClick(picker.field, Qt.MouseButton.LeftButton, pos=QPoint(1, 0))
    assert QColor(picker.said[-1]).lightness() > 250
    QTest.mouseClick(picker.strip, Qt.MouseButton.LeftButton, pos=QPoint(picker.strip.width() * 2 // 3, 5))
    QTest.mouseClick(picker.field, Qt.MouseButton.LeftButton, pos=QPoint(picker.field.width() - 1, 0))
    blue = QColor(picker.said[-1])
    assert blue.blue() > 240 and blue.red() < 20


def test_grey_keeps_the_hue(picker):
    """Увели цвет в серый и обратно — оттенок тот же: иначе синий возвращался бы красным."""
    picker.take("#0000ff")
    picker.hsv[1].box.setValue(0)
    picker.show_color(picker.said[-1])
    picker.hsv[1].box.setValue(100)
    assert picker.said[-1] == "#0000ff"


@pytest.mark.parametrize("text,color", [("#00ff00", "#00ff00"), ("00ff00", "#00ff00"), (" #0F0 ", "#00ff00"), ("red", "#ff0000"), ("мусор", None), ("", None)])
def test_code(picker, text, color):
    picker.take("#123456")
    picker.said.clear()
    picker.take(text)
    assert picker.said == ([color] if color else []) and picker.hex.text() == (color or "#123456")


def test_numbers_agree(picker):
    picker.take("#204080")
    assert [channel.box.value() for channel in picker.rgb] == [32, 64, 128]
    picker.rgb[0].box.setValue(128)
    assert picker.said[-1] == "#804080"
    picker.old.click()
    assert picker.said[-1] == "#ff0000"


def test_palette_remembers(picker):
    picker.take("#123456")
    add = picker.palette_grid.itemAt(picker.palette_grid.count() - 1).widget()
    add.click()
    assert picker.colors() == [*START, "#123456"]
    picker.palette_grid.itemAt(0).widget().removed.emit("#ffffff")
    assert "#ffffff" not in picker.colors()


def test_dropper_takes_what_is_under_the_mouse(win):
    window = QWidget()
    window.resize(60, 40)
    window.setStyleSheet("background: #00ff00")
    window.show()
    dropper, seen = Dropper(window), []
    dropper.picked.connect(lambda color: seen.append(color.name()))
    assert not dropper.color_at(QPointF(500, 500)).isValid()
    QTest.mouseClick(dropper, Qt.MouseButton.LeftButton, pos=QPoint(20, 20))
    assert seen == ["#00ff00"]


def test_field_in_the_inspector_is_live_and_undone_at_once(win):
    item = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if "MeshRenderer" in entity["components"])
    win.doc.select("scene", [item])
    editor = next(field_editor for path, field_editor in editors(win) if path[-2:] == ("MeshRenderer", "Color"))
    before, count = editor.button.value, win.doc.undo.count()
    picker = editor.button.open()
    for code in ("#100000", "#200000", "#300000"):
        picker.take(code)
    assert win.doc.data["scene"][item]["components"]["MeshRenderer"]["Color"] == "#300000" and win.doc.undo.count() == count + 1
    win.doc.undo.undo()
    assert editor.button.value == before and picker.hex.text() == QColor(before).name()
    win.doc.select("scene", [])                                  # поле исчезло вместе с окошком


def test_picker_window_keeps_theme_color(win):
    """Окошко красилось в выбранный цвет."""
    from pg_editor.widgets.color import ColorButton
    looks = []
    for color in ("#ff0000", "#00ff00"):
        button = ColorButton()
        button.setParent(win)
        button.show_color(color)
        picker = button.open()
        picker.ensurePolished()
        image = picker.grab().toImage()
        looks.append(image.pixelColor(2, image.height() - 3).name())         # пустой угол окна
        button.resize(80, 30)
        assert button.grab().toImage().pixelColor(8, 15).name() == color      # а сама кнопка — в цвет
        picker.take("#0000ff")
        button.show_color("#0000ff")
        assert picker.grab().toImage().pixelColor(2, image.height() - 3).name() == looks[0]
        picker.close()
    assert looks[0] == looks[1]
