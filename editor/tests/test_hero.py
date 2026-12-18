"""Герой от первого и третьего лица: из меню — в идущую игру."""
import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QWidget

from pg_editor.core import migrations, presets, schema
from pg_editor.core.sections import SECTIONS
from pg_editor.scene.mouse_grab import MouseGrab
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401
from test_tools import place


def red(image):
    """Сколько на картинке красного."""
    return sum(1 for y in range(0, image.height(), 4) for x in range(0, image.width(), 4)
               if (color := image.pixelColor(x, y)).red() > 90 and color.green() < color.red() / 2 and color.blue() < color.red() / 2)


@built
@pytest.mark.parametrize("preset", ["hero3", "hero1"])
def test_hero_from_menu_walks_to_the_cube(game, preset):         # noqa: F811
    win = game
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] in ("Pony", "Camera")]:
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
    view.playing, view._send = True, lambda **options: sent.append(options)
    QTest.mouseClick(view, Qt.MouseButton.LeftButton)
    assert view.grab_mouse.active and view.cursor().shape() == Qt.CursorShape.BlankCursor
    assert "Mouse/Left" not in view.pressed                      # этот щелчок — не удар
    QTest.keyClick(view, Qt.Key.Key_Escape)
    assert not view.grab_mouse.active and view.cursor().shape() != Qt.CursorShape.BlankCursor
    view.playing = False


def _key_to_focus(down):
    from PyQt6.QtGui import QKeyEvent
    from PyQt6.QtCore import QEvent
    from PyQt6.QtWidgets import QApplication
    kind = QEvent.Type.KeyPress if down else QEvent.Type.KeyRelease
    QApplication.sendEvent(QApplication.focusWidget(), QKeyEvent(kind, Qt.Key.Key_W, Qt.KeyboardModifier.NoModifier, 25, 119, 0, "w"))


def test_keys_stay_with_the_game_when_focus_is_stolen(win):
    """Её 10.12: «камера крутится, ноги нет» — фокус ушёл в другую панель, а клавиши должны остаться у игры."""
    from PyQt6.QtWidgets import QLineEdit
    view, thief = win.game_view, QLineEdit(win)
    view.playing, view._send = True, lambda **options: None
    thief.show()
    QTest.mouseClick(view, Qt.MouseButton.LeftButton)
    thief.setFocus()
    _key_to_focus(True)
    assert view.pressed == {"Key/W"} and thief.text() == ""
    _key_to_focus(False)
    assert not view.pressed
    QTest.mouseClick(thief, Qt.MouseButton.LeftButton)             # щёлкнули в поле — клавиши снова редактору
    _key_to_focus(True)
    assert not view.pressed and thief.text() == "w"
    view.playing = False



def test_all_input_always_goes_to_the_game_when_asked(win):
    """«Управление: настройки» → клавиши в Play: AllDeviceInputAlwaysGoesToGameView — щелчок в другую панель клавиши не забирает."""
    from PyQt6.QtWidgets import QLineEdit
    from pg_editor.app.settings import use_input_settings
    from pg_editor.scene.game_keys import GameKeys
    view, field = win.game_view, QLineEdit(win)
    view.playing, view._send = True, lambda **options: None
    field.show()
    try:
        use_input_settings({"Input": {"PlayModeInputBehavior": "AllDeviceInputAlwaysGoesToGameView"}})
        QTest.mouseClick(field, Qt.MouseButton.LeftButton)
        _key_to_focus(True)
        assert view.pressed == {"Key/W"} and field.text() == ""
        _key_to_focus(False)
    finally:
        use_input_settings({})
        view.playing = False
    assert GameKeys.always is False

OLD = {"WalkSpeed": 2.7, "RunSpeed": 5.9, "TurnTime": 0.1, "JumpHeight": 0.3, "Gravity": 9.81, "CoyoteTime": 0.15, "StepHeight": 0.35,
       "MaxSlope": 50, "DashTime": 0.0, "FieldOfView": 60, "RunFieldOfView": 68}


def test_old_hero_becomes_parts():
    items = {"x": {"name": "Pony", "components": {"Transform": {}, "ThirdPersonMovement": dict(OLD), "Animator": {}}, "off": ["ThirdPersonMovement"]}}
    SECTIONS["scene"].repair(items)
    parts = items["x"]["components"]
    hero = parts["ThirdPersonMovement"]
    assert (hero["MoveSpeed"], hero["RunSpeed"], hero["TurnSmoothTime"], hero["MoveFollowsBody"]) == (2.7, 5.9, .25, 1)
    assert not {"WalkSpeed", "TurnTime"} & hero.keys()
    assert parts["GravityCharacter"]["Gravity"] == -9.81 and parts["MovementCameraFOV"]["RunFOV"] == 68
    power = parts["JumpController"]["JumpPower"]
    assert abs(power * .15 + power ** 2 / (2 * 9.81) - .3) < .01            # прыгает так же высоко
    assert "DashController" not in parts                                    # рывок был выключен
    assert list(parts)[1:3] == ["ThirdPersonMovement", "CharacterController"] and list(parts)[-1] == "Animator"
    assert "GravityCharacter" in items["x"]["off"]
    again = dict(parts)
    SECTIONS["scene"].repair(items)
    assert items["x"]["components"] == again                                # второй раз — ничего


def test_new_hero_is_left_alone():
    item = {"components": {"ThirdPersonMovement": {"MoveSpeed": 2}}}
    migrations.split_hero(item)
    assert item == {"components": {"ThirdPersonMovement": {"MoveSpeed": 2}}}


def test_adding_hero_brings_its_parts(win):
    cube = presets.create(win.doc, "cube")
    win.inspector.add_component("ThirdPersonMovement")
    assert set(schema.COMPONENT_NEEDS["ThirdPersonMovement"]) <= win.doc.data["scene"][cube]["components"].keys()
    win.doc.undo.undo()
    assert "GravityCharacter" not in win.doc.data["scene"][cube]["components"]          # всё одной отменой


def test_without_hero_mouse_stays_free(win):
    win.game_view.playing, win.game_view._send = True, lambda **options: None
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
    grab = MouseGrab(widget, lambda point: asked.append(late))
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
