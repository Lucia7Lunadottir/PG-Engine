"""Удобство и скорость правки."""
import time

from PyQt6.QtCore import QPoint, QPointF, Qt
from PyQt6.QtGui import QWheelEvent
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from helpers import drag, pony, editors, groups
from pg_editor.app.code_editor import find_component
from pg_editor.core import presets, schema
from pg_editor.engine.scripts import script_text
from pg_editor.scene.game_view import SCREENS
from test_engine import built, wait
from test_play import game, pause, play, pony_pixel, write, build, give_mover  # noqa: F401
from test_tools import grab, place, transform


def editor(win, name):
    return next(field_editor for path, field_editor in editors(win) if path[-1] == name)


def wheel(widget, notches, mods=Qt.KeyboardModifier.NoModifier):
    point = QPointF(widget.rect().center())
    QApplication.sendEvent(widget, QWheelEvent(point, QPointF(widget.mapToGlobal(point.toPoint())), QPoint(), QPoint(0, 120 * notches),
                                               Qt.MouseButton.NoButton, mods, Qt.ScrollPhase.NoScrollPhase, False))


def cubes(win, count):
    ids = [place(win, "cube", index, index * 10, 0) for index in range(count)]
    win.doc.select("scene", ids)
    return ids


# --- несколько сразу -------------------------------------------------------------------
def test_edit_many_changes_only_edited_axis(win):
    ids = cubes(win, 3)
    count = win.doc.undo.count()
    editor(win, "Position").boxes[2].setValue(7)
    assert [transform(win, item_id)["Position"] for item_id in ids] == [[0, 0, 7], [1, 10, 7], [2, 20, 7]]
    editor(win, "Roughness").box.setValue(.1)
    assert all(win.doc.data["scene"][item_id]["components"]["MeshRenderer"]["Roughness"] == .1 for item_id in ids)
    assert win.doc.undo.count() == count + 2
    win.doc.undo.undo()
    win.doc.undo.undo()
    assert [transform(win, item_id)["Position"] for item_id in ids] == [[0, 0, 0], [1, 10, 0], [2, 20, 0]]


def test_many_show_common_components_and_count(win):
    cube, lamp = place(win, "cube", 0, 0, 0), place(win, "lamp", 1, 0, 0)
    win.doc.select("scene", [lamp, cube])
    assert [group.title for group in groups(win)] == ["Transform"]
    assert "2" in win.statusBar().currentMessage()
    win.inspector.add_component("RigidBody")
    assert all("RigidBody" in win.doc.data["scene"][entity_id]["components"] for entity_id in (cube, lamp))
    win.inspector.edits.component_action([cube, lamp], "remove", "RigidBody")     # «⋮ → Убрать» у нескольких выделенных
    assert not any("RigidBody" in win.doc.data["scene"][entity_id]["components"] for entity_id in (cube, lamp))
    win.doc.select("scene", [])
    assert win.statusBar().currentMessage() == ""


def test_names_are_not_overwritten_by_focus(win):
    """Выделено несколько — имя в шапке «Свойств» у каждого своё: пока его не поменяли, никто не переименован."""
    cube_id, entity_id = place(win, "cube", 0, 0, 0), place(win, "sphere", 0, 0, 0)
    win.doc.select("scene", [cube_id, entity_id])
    assert win.doc.data["scene"][cube_id]["name"] == "Cube" and win.doc.data["scene"][entity_id]["name"] == "Sphere"
    win.inspector.edits.patch([cube_id, entity_id], ("name",), "Twin")         # поменяли — обоим
    assert {win.doc.data["scene"][twin_id]["name"] for twin_id in (cube_id, entity_id)} == {"Twin"}


def test_drag_of_250_objects_is_fast(win):
    """Её жалоба 07.12: при 229 выделенных шаг мыши занимал 100 мс."""
    doc = win.doc
    changes = {}
    for step in range(250):
        item = presets.make(doc, "cube")
        item["components"]["Transform"]["Position"] = [step % 16, 0, step // 16]
        changes[f"c{step}"] = item
    doc.edit("x", "scene", changes)
    doc.select("scene", list(changes))
    win.viewport.camera.distance = 60.0
    line_start, end = grab(win, "move", "x").lines[0]
    tool = win.viewport.tool
    tool.press((line_start + end) / 2, False)
    spent = []
    for step in range(8):
        start = time.perf_counter()
        tool.move((line_start + end) / 2 + (end - line_start) * .1 * (step + 1))
        spent.append(time.perf_counter() - start)
    tool.release(line_start)
    print("шаг, мс:", [round(seconds * 1000) for seconds in spent])
    assert sorted(spent)[4] < .03


# --- поля --------------------------------------------------------------------------------
def test_wheel_changes_number_and_is_one_undo(win):
    place(win, "cube", 0, 0, 0)
    count = win.doc.undo.count()
    box = editor(win, "Position").boxes[0]
    entity_id = win.doc.selection["scene"][0]
    wheel(box, 1)                                   # её 10.12: без щелчка колесо листает «Свойства», а не меняет число
    assert transform(win, entity_id)["Position"][0] == 0 and win.doc.undo.count() == count
    box.setFocus()
    for _ in range(3):
        wheel(box, 1)
    assert abs(transform(win, entity_id)["Position"][0] - .3) < 1e-6 and win.doc.undo.count() == count + 1
    wheel(box, 1, Qt.KeyboardModifier.ShiftModifier)
    assert abs(transform(win, entity_id)["Position"][0] - 1.3) < 1e-6
    wheel(box, -1, Qt.KeyboardModifier.ControlModifier)
    assert abs(transform(win, entity_id)["Position"][0] - 1.29) < 1e-6


def test_drag_label_changes_number(win):
    entity_id = place(win, "cube", 0, 0, 0)
    field_editor = editor(win, "Roughness")
    label = field_editor.label()                                            # подпись поля: её тянут — число меняется
    count = win.doc.undo.count()
    drag(label, QPointF(5, 5), QPointF(-11, 5))
    assert abs(win.doc.data["scene"][entity_id]["components"]["MeshRenderer"]["Roughness"] - .2) < 1e-6
    assert win.doc.undo.count() == count + 1


def test_point_and_comma_both_work(win):
    entity_id = place(win, "cube", 0, 0, 0)
    for text in ("2.5", "2,5"):
        box = editor(win, "Position").boxes[1]
        box.setValue(0)
        box.setFocus()
        box.selectAll()
        QTest.keyClicks(box, text)
        QTest.keyClick(box, Qt.Key.Key_Return)
        assert transform(win, entity_id)["Position"][1] == 2.5, text


def test_component_opens_its_code(win, tmp_path):
    (tmp_path / "Scripts/Deep").mkdir(parents=True)
    (tmp_path / "Scripts/Deep/Mover.cs").write_text(script_text("Mover"))
    path, line = find_component(tmp_path, "Mover")
    assert path.name == "Mover.cs" and "struct Mover" in path.read_text().splitlines()[line - 1]
    assert find_component(tmp_path, "Move") is None
    schema.set_project_components({"Mover": {}})
    assert schema.is_project_component("Mover") and not schema.is_project_component("Transform")
    schema.set_project_components({})


# --- окно игры ------------------------------------------------------------------------------
@built
def test_pause_step_and_resolution(game):                        # noqa: F811
    write(game, "transform.Position.X += Speed * time.Delta;")
    build(game)
    give_mover(game, Speed=1.0)
    play(game)
    view = game.game_view
    wait(lambda: pony_pixel(view.image) is not None)
    game.menus.pause.trigger()
    assert game.play.paused and game.menus.pause.isChecked()
    pause(200)
    still = pony_pixel(view.image)
    pause(500)
    assert abs(pony_pixel(view.image) - still) < 3
    for _ in range(40):                                          # 40 кадров по 1/60 с ≈ 0.67 м
        game.menus.step.trigger()
        pause(25)
    pause(150)
    assert pony_pixel(view.image) > still + 8
    for name, size in SCREENS.items():
        view.use_screen(name)
        if size:
            # игра рисует в size, а в окно присылает копию размером с окно (16.12): сверяем пропорции, не точки
            wait(lambda: abs(view.image.width() / view.image.height() - size[0] / size[1]) < .02)
            area = view.area()
            assert abs(area.width() / area.height() - size[0] / size[1]) < .02
    game.menus.pause.trigger()
    assert not game.play.paused
    game.play.toggle()
    assert not game.menus.pause.isEnabled()
