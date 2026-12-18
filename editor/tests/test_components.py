"""Компоненты в «Свойствах»: выключить, сбросить, переставить, найти."""
import pytest
from PyQt6.QtCore import Qt
from PyQt6.QtTest import QTest

from pg_editor.core import component_ops
from pg_editor.core.sections import SECTIONS
from pg_editor.core import schema
from helpers import run
from pg_editor.widgets.add_component import AddComponentPopup
from test_engine import built
from test_play import errors, game, pause, play                  # noqa: F401
from test_tools import place


def act(win, what, item, name, **more):
    """Так карточка компонента в «Свойствах» (она на C#) просит редактор: галочка, пункты меню «⋮»."""
    return run(win, f"{what}_component", id=item, component=name, **more)


def names(win, entity_id):
    return list(win.doc.data["scene"][entity_id]["components"])


def test_switch_keeps_values_and_undoes(win):
    cube = place(win, "cube", 0, 0, 0)
    before = win.doc.copy("scene", cube)
    win.doc.select("scene", [cube])
    act(win, "switch", cube, "Collider", on=False)
    item = win.doc.data["scene"][cube]
    assert item["off"] == ["Collider"] and item["components"] == before["components"]
    win.doc.undo.undo()
    assert win.doc.data["scene"][cube] == before


def test_transform_cannot_be_switched_off(win):
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    component_ops.switch(win.doc, [cube], "Transform", False)
    assert "off" not in win.doc.data["scene"][cube]


def test_removed_component_is_not_left_switched_off(win):
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    component_ops.switch(win.doc, [cube], "Collider", False)
    act(win, "remove", cube, "Collider")
    win.inspector.add_component("Collider")
    assert "off" not in win.doc.data["scene"][cube]


@pytest.mark.parametrize("bad", [None, 5, "Collider", ["Nope", 7], ["Transform"]])
def test_bad_off_list_in_file_is_repaired(win, bad):
    cube = place(win, "cube", 0, 0, 0)
    items = {cube: {**win.doc.copy("scene", cube), "off": bad}}
    SECTIONS["scene"].repair(items)
    assert "off" not in items[cube]


def test_reset_move_copy_paste(win):
    cube, other = place(win, "cube", 0, 0, 0), place(win, "cube", 1, 0, 0)
    win.doc.select("scene", [cube])
    win.doc.patch("x", "scene", cube, ["components", "Collider", "Friction"], 3.0)
    act(win, "copy", cube, "Collider")
    win.doc.select("scene", [other])
    act(win, "paste", other, "Collider")
    assert win.doc.data["scene"][other]["components"]["Collider"]["Friction"] == 3.0
    act(win, "reset", other, "Collider")
    assert win.doc.data["scene"][other]["components"]["Collider"]["Friction"] == .6
    assert names(win, other) == ["Transform", "MeshRenderer", "Collider"]
    act(win, "move", other, "Collider", step=-1)
    assert names(win, other) == ["Transform", "Collider", "MeshRenderer"]
    act(win, "move", other, "Collider", step=-1)                 # выше Transform нельзя
    assert names(win, other) == ["Transform", "Collider", "MeshRenderer"]


def test_paste_of_foreign_text_is_ignored(win):
    for text in ("", "мусор", "[1]", '{"pg-component": "Light", "values": {}}', '{"pg-component": "Collider"}'):
        assert component_ops.from_text(text, "Collider") is None


def test_add_popup_finds_by_typing(win):
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    popup = AddComponentPopup(win, ["RigidBody", "Light", "Animator"])
    popup.chosen.connect(win.inspector.add_component)
    popup.show()
    QTest.keyClicks(popup.search, "rigid")
    assert [leave.text(0) for leave in popup.leaves()] == ["Rigid Body"]
    QTest.keyClick(popup.search, Qt.Key.Key_Return)
    assert "RigidBody" in names(win, cube)


@built
@pytest.mark.parametrize("on", [True, False])
def test_switched_off_body_does_not_fall(game, on):              # noqa: F811
    win = game
    ball = place(win, "sphere", 0, 6, -3)
    win.doc.patch("x", "scene", ball, ["components", "MeshRenderer", "Color"], "#ff0000")
    component_ops.add(win.doc, [ball], "RigidBody")
    component_ops.switch(win.doc, [ball], "RigidBody", on)
    play(win)

    def height():
        image = win.game_view.image
        ys = [y for y in range(0, image.height(), 2) for x in range(0, image.width(), 4)
              if (color := image.pixelColor(x, y)).red() > 90 and color.green() < color.red() / 2 and color.blue() < color.red() / 2]
        return sum(ys) / len(ys) if ys else None
    pause(2500)
    at = height()
    assert at is not None and (at > 150) == on, at
    assert not errors(win)


def test_fly_moves_camera_and_tool_stays(win):
    view = win.viewport
    tool, eye = view.tool, view.camera.position()
    QTest.mousePress(view, Qt.MouseButton.RightButton)
    view.fly.key("Key/W", True, Qt.KeyboardModifier.NoModifier)
    view.fly.fly(.5, 0)
    QTest.mouseRelease(view, Qt.MouseButton.RightButton)
    assert (view.camera.position() - eye).length() > 1 and view.tool is tool and not view.fly.held
    assert not view.fly.key("Key/W", True, Qt.KeyboardModifier.NoModifier)       # кнопку отпустили — W снова инструмент


def test_looking_around_does_not_move_the_eye(win):
    eye = win.viewport.camera.position()
    win.viewport.fly.look(40, 15)
    assert (win.viewport.camera.position() - eye).length() < 1e-3


def test_axis_in_the_corner_turns_camera(win):
    view = win.viewport
    for name in ("x", "y", "-z"):
        at = next(point for _d, ball_name, point in view.cube._balls(view.width()) if ball_name == name)
        if view.cube.press(at, view.width()):
            from pg_editor.scene.view_cube import AXES
            assert (view.camera.yaw, view.camera.pitch) in [axis[2] for axis in AXES.values()]


def test_console_counts_filters_and_collapses(win):
    """Сообщения «Консоли» (окно — на C#): счётчики по видам, «сложить» повторы, фильтр по виду и поиск, место в коде."""
    from pg_editor.core.log import log
    console = win.console
    console.clear()
    console.collapse = True
    for _ in range(3):
        log.warning("одно и то же")
    log.error("Scripts/A.cs:7 беда\nвторая строка")
    shown = console.shown({"info", "warning", "error"}, "")
    assert shown["counts"] == {"info": 0, "warning": 3, "error": 1}
    assert [(line["kind"], line["count"], line["line"]) for line in shown["lines"]] == [("warning", 3, "одно и то же"), ("error", 1, "Scripts/A.cs:7 беда")]
    assert [line["kind"] for line in console.shown({"info", "error"}, "")["lines"]] == ["error"]         # выключили «предупреждения»
    assert [line["kind"] for line in console.shown({"info", "warning", "error"}, "ОДНО")["lines"]] == ["warning"]      # поиск
    opened = []
    console.open_code.connect(lambda file, line: opened.append((file, line)))
    error = shown["lines"][1]["n"]
    assert console.text_of(error).endswith("вторая строка")       # внизу окна — сообщение целиком
    console.open(error)                                           # двойной щелчок: «Файл.cs:строка» — открыть код там
    assert opened == [("Scripts/A.cs", 7)]
    console.collapse = False
    console.clear()
    assert console.shown({"error"}, "")["lines"] == [] and console.texts() == []



def test_fields_are_shown_by_their_rules(win):
    """Какие поля компонента видны, решают правила в его описании (when, unless): их же получает окно «Свойства».
    Свёртку разделов и «раздел без видимых полей пропадает» проверяют InspectorTests на C#."""
    animator = {field.name: field for field in schema.COMPONENTS["Animator"]}
    values = schema.defaults(schema.COMPONENTS["Animator"])
    plain = {field["name"]: field for field in schema.plain({"Animator": schema.COMPONENTS["Animator"]})["Animator"]}
    hidden_by_controller = [key for key, value in animator.items() if schema.visible(value, values) and not schema.visible(value, {**values, "Controller": "a.pgcontroller"})]
    assert hidden_by_controller                                  # с контроллером клипы по одному не нужны
    assert all("when" in plain[field_name] or "unless" in plain[field_name] for field_name in hidden_by_controller)      # и окно знает почему


def test_scene_draw_list_asks_engine(win):
    """Список «Обычно / Каркас / Без теней» над «Сценой»: движок получает выбранное в просьбе о кадре."""
    page, asked = win.scene_page, []
    page.viewport.engine = type("Engine", (), {"request": lambda _self, **view: asked.append(view), "alive": False, "send": lambda _self, **_m: None})()
    assert [page.draws.itemData(index) for index in range(page.draws.count())] == ["Shaded", "Wireframe", "ShadedWireframe", "NoShadows"]
    page.draws.activated.emit(1)
    page.viewport._request_frame()
    assert asked[-1]["draw"] == "Wireframe"


def test_add_popup_shows_every_component_of_the_engine(win):
    """Её 19.12: «Платформер 2D нельзя выбрать через AddComponent» — группа 2d (и cameras) терялась.
    Окно показывает каждый компонент движка, как его открывает кнопка «Добавить компонент»; поиск находит платформер."""
    every = [name for name in schema.COMPONENTS if name != "Transform"]
    popup = AddComponentPopup(win, every)
    popup.show()
    shown = set()
    stack = [popup.tree.topLevelItem(index) for index in range(popup.tree.topLevelItemCount())]
    while stack:
        item = stack.pop()
        shown.add(item.data(0, Qt.ItemDataRole.UserRole))
        stack.extend(item.child(index) for index in range(item.childCount()))
    lost = set(every) - shown
    assert not lost, sorted(lost)
    QTest.keyClicks(popup.search, "platformer")
    assert [leave.data(0, Qt.ItemDataRole.UserRole) for leave in popup.leaves()] == ["PlatformerMovement2D"]
    popup.close()
