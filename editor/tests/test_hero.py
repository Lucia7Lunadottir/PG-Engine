"""Герой от первого и третьего лица: из меню — в идущую игру."""
import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QWidget

from pg_editor.core import presets
from pg_editor.scene.mouse_grab import MouseGrab
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401
from test_tools import place


def red(image):
    """Сколько на картинке красного."""
    return sum(1 for y in range(0, image.height(), 4) for x in range(0, image.width(), 4)
               if (c := image.pixelColor(x, y)).red() > 90 and c.green() < c.red() / 2 and c.blue() < c.red() / 2)


@built
@pytest.mark.parametrize("preset", ["hero3", "hero1"])
def test_hero_from_menu_walks_to_the_cube(game, preset):         # noqa: F811
    win = game
    for item in [i for i, e in win.doc.data["scene"].items() if e["name"] in ("Pony", "Camera")]:
        win.doc.edit("x", "scene", {item: None})
    presets.create(win.doc, preset)                              # камеры в сцене нет: у героя своя
    cube = place(win, "cube", 1.2, .5, -8)          # сбоку: спереди его закрывал бы сам герой
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Color"], "#ff0000")
    play(win)
    wait(lambda: red(win.game_view.image) > 0)
    pause(700)
    far = red(win.game_view.image)
    QTest.keyPress(win.game_view, Qt.Key.Key_W)
    pause(1500)
    QTest.keyRelease(win.game_view, Qt.Key.Key_W)
    pause(200)
    assert red(win.game_view.image) > far * 1.5
    assert not errors(win), errors(win)


def test_first_click_takes_mouse_and_escape_frees_it(win):
    presets.create(win.doc, "hero3")
    view, sent = win.game_view, []
    view.playing, view._send = True, lambda **e: sent.append(e)
    QTest.mouseClick(view, Qt.MouseButton.LeftButton)
    assert view.grab_mouse.active and view.cursor().shape() == Qt.CursorShape.BlankCursor
    assert "Mouse/Left" not in view.pressed                      # этот щелчок — не удар
    QTest.keyClick(view, Qt.Key.Key_Escape)
    assert not view.grab_mouse.active and view.cursor().shape() != Qt.CursorShape.BlankCursor
    view.playing = False


def test_without_hero_mouse_stays_free(win):
    win.game_view.playing, win.game_view._send = True, lambda **e: None
    QTest.mousePress(win.game_view, Qt.MouseButton.LeftButton)
    assert not win.game_view.grab_mouse.active
    win.game_view.playing = False


@pytest.mark.parametrize("works", [True, False])
@pytest.mark.parametrize("late", [0, 3])
def test_endless_mouse(win, works, late):
    """Рука ведёт мышь вправо; курсор переносят в середину сразу, с опозданием или никогда."""
    widget = QWidget()
    widget.resize(400, 300)
    asked = []
    grab = MouseGrab(widget, lambda p: asked.append(late))
    grab.start()
    pos, total = QPointF(200, 150), 0.0
    grab.moved(pos)
    for _ in range(100):
        pos += QPointF(10, 0)
        if asked and works:
            asked[0] -= 1
            if asked[0] < 0:
                pos, asked[:] = QPointF(widget.rect().center()) + QPointF(10, 0), []
        way = grab.moved(pos)
        assert 0 <= way.x() <= 20, way                           # ни одного рывка
        total += way.x()
    assert abs(total - 1000) < 60
