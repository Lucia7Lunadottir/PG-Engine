"""Компоненты в «Свойствах»: выключить, сбросить, переставить, найти."""
import pytest
from PyQt6.QtCore import Qt
from PyQt6.QtTest import QTest

from pg_editor.core import component_ops as ops
from pg_editor.core.sections import SECTIONS
from pg_editor.panels.inspector.add_component import AddComponentPopup
from test_engine import built
from test_play import errors, game, pause, play                  # noqa: F401
from test_tools import place


def card(win, name):
    return next(c for c in win.inspector.cards if c.group.title == name)


def names(win, i):
    return list(win.doc.data["scene"][i]["components"])


def test_switch_keeps_values_and_undoes(win):
    cube = place(win, "cube", 0, 0, 0)
    before = win.doc.copy("scene", cube)
    win.doc.select("scene", [cube])
    card(win, "Collider").switch.click()
    item = win.doc.data["scene"][cube]
    assert item["off"] == ["Collider"] and item["components"] == before["components"]
    assert not card(win, "Collider").body.isEnabled() and card(win, "MeshRenderer").body.isEnabled()
    win.doc.undo.undo()
    assert win.doc.data["scene"][cube] == before and card(win, "Collider").switch.isChecked()


def test_transform_cannot_be_switched_off(win):
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    assert not card(win, "Transform").switch.isVisible()
    ops.switch(win.doc, [cube], "Transform", False)
    assert "off" not in win.doc.data["scene"][cube]


def test_removed_component_is_not_left_switched_off(win):
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    ops.switch(win.doc, [cube], "Collider", False)
    card(win, "Collider").action.emit("remove", "Collider")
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
    act = lambda what: card(win, "Collider").action.emit(what, "Collider")      # noqa: E731
    act("copy")
    win.doc.select("scene", [other])
    act("paste")
    assert win.doc.data["scene"][other]["components"]["Collider"]["Friction"] == 3.0
    act("reset")
    assert win.doc.data["scene"][other]["components"]["Collider"]["Friction"] == .6
    assert names(win, other) == ["Transform", "MeshRenderer", "Collider"]
    act("up")
    assert names(win, other) == ["Transform", "Collider", "MeshRenderer"]
    act("up")                                                    # выше Transform нельзя
    assert names(win, other) == ["Transform", "Collider", "MeshRenderer"]


def test_paste_of_foreign_text_is_ignored(win):
    for text in ("", "мусор", "[1]", '{"pg-component": "Light", "values": {}}', '{"pg-component": "Collider"}'):
        assert ops.from_text(text, "Collider") is None


def test_add_popup_finds_by_typing(win):
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    popup = AddComponentPopup(win, ["RigidBody", "Light", "Animator"])
    popup.chosen.connect(win.inspector.add_component)
    popup.show()
    QTest.keyClicks(popup.search, "rigid")
    assert [i.text(0) for i in popup.leaves()] == ["Rigid Body"]
    QTest.keyClick(popup.search, Qt.Key.Key_Return)
    assert "RigidBody" in names(win, cube)


@built
@pytest.mark.parametrize("on", [True, False])
def test_switched_off_body_does_not_fall(game, on):              # noqa: F811
    win = game
    ball = place(win, "sphere", 0, 6, -3)
    win.doc.patch("x", "scene", ball, ["components", "MeshRenderer", "Color"], "#ff0000")
    ops.add(win.doc, [ball], "RigidBody")
    ops.switch(win.doc, [ball], "RigidBody", on)
    play(win)

    def height():
        image = win.game_view.image
        ys = [y for y in range(0, image.height(), 2) for x in range(0, image.width(), 4)
              if (c := image.pixelColor(x, y)).red() > 90 and c.green() < c.red() / 2 and c.blue() < c.red() / 2]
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
        at = next(p for _d, n, p in view.cube._balls(view.width()) if n == name)
        if view.cube.press(at, view.width()):
            from pg_editor.scene.view_cube import AXES
            assert (view.camera.yaw, view.camera.pitch) in [v[2] for v in AXES.values()]


def test_console_counts_filters_and_collapses(win):
    from pg_editor.panels.console.panel import log
    console = win.console
    console.clear()
    console.collapse.setChecked(True)
    for _ in range(3):
        log.warning("одно и то же")
    log.error("Scripts/A.cs:7 беда")
    assert [console.filters[k].text() for k in ("warning", "error")] == ["3", "1"] and console.list.count() == 2
    console.filters["warning"].setChecked(False)
    assert [console.list.item(i).isHidden() for i in range(2)] == [True, False]
    opened = []
    console.open_code.connect(lambda *a: opened.append(a))
    console._open(console.list.item(1))
    assert opened == [("Scripts/A.cs", 7)]


def test_section_folds_and_stays_folded(win):
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    win.inspector.add_component("ThirdPersonMovement")
    hero = card(win, "ThirdPersonMovement")
    visible = lambda c, name: next(c.form.isRowVisible(e) for p, e in c.editors if p[-1] == name)      # noqa: E731
    combat = next(h for h in hero.headers if h.field.name == "Combat")
    assert [r.field.name for r in combat.rows] == ["CombatReleaseDelay", "CombatStopTime", "CombatResumeTime"] and visible(hero, "CombatStopTime")
    combat.click()
    assert not visible(hero, "CombatStopTime") and visible(hero, "MoveSpeed")
    win.doc.patch("x", "scene", cube, ["components", "ThirdPersonMovement", "MoveSpeed"], 4.0)
    assert not visible(hero, "CombatStopTime")                          # правка не разворачивает
    win.doc.select("scene", [])
    win.doc.select("scene", [cube])
    assert not visible(card(win, "ThirdPersonMovement"), "CombatStopTime")


def test_section_without_visible_fields_disappears(win):
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    win.inspector.add_component("Animator")
    animator = card(win, "Animator")
    shown = lambda: [h.field.name for h in card(win, "Animator").headers if animator.form.isRowVisible(h)]    # noqa: E731
    assert "Action Clips" in shown()
    win.doc.patch("x", "scene", cube, ["components", "Animator", "Controller"], "a.pgcontroller")
    assert shown() == []


def test_scene_draw_list_asks_engine(win):
    """Список «Обычно / Каркас / Без теней» над «Сценой»: движок получает выбранное в просьбе о кадре."""
    page, asked = win.scene_page, []
    page.viewport.engine = type("Engine", (), {"request": lambda _self, **view: asked.append(view)})()
    assert [page.draws.itemData(i) for i in range(page.draws.count())] == ["Shaded", "Wireframe", "ShadedWireframe", "NoShadows"]
    page.draws.activated.emit(1)
    page.viewport._request_frame()
    assert asked[-1]["draw"] == "Wireframe"
