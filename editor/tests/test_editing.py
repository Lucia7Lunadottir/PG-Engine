"""Удобство и скорость правки."""
import time

from PyQt6.QtCore import QPoint, QPointF, Qt
from PyQt6.QtGui import QWheelEvent
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from helpers import drag, pony
from pg_editor.app.code_editor import find_component
from pg_editor.core import presets, schema
from pg_editor.engine.scripts import script_text
from pg_editor.scene.game_view import SCREENS
from test_engine import built, wait
from test_play import game, pause, play, pony_pixel, write, build, give_mover  # noqa: F401
from test_tools import grab, place, transform


def editor(win, name):
    return next(e for p, e in win.inspector.editors if p[-1] == name)


def wheel(widget, notches, mods=Qt.KeyboardModifier.NoModifier):
    c = QPointF(widget.rect().center())
    QApplication.sendEvent(widget, QWheelEvent(c, QPointF(widget.mapToGlobal(c.toPoint())), QPoint(), QPoint(0, 120 * notches),
                                               Qt.MouseButton.NoButton, mods, Qt.ScrollPhase.NoScrollPhase, False))


def cubes(win, n):
    ids = [place(win, "cube", i, i * 10, 0) for i in range(n)]
    win.doc.select("scene", ids)
    return ids


# --- несколько сразу -------------------------------------------------------------------
def test_edit_many_changes_only_edited_axis(win):
    ids = cubes(win, 3)
    count = win.doc.undo.count()
    editor(win, "Position").boxes[2].setValue(7)
    assert [transform(win, i)["Position"] for i in ids] == [[0, 0, 7], [1, 10, 7], [2, 20, 7]]
    editor(win, "Roughness").box.setValue(.1)
    assert all(win.doc.data["scene"][i]["components"]["MeshRenderer"]["Roughness"] == .1 for i in ids)
    assert win.doc.undo.count() == count + 2
    win.doc.undo.undo()
    win.doc.undo.undo()
    assert [transform(win, i)["Position"] for i in ids] == [[0, 0, 0], [1, 10, 0], [2, 20, 0]]


def test_many_show_common_components_and_count(win):
    cube, lamp = place(win, "cube", 0, 0, 0), place(win, "lamp", 1, 0, 0)
    win.doc.select("scene", [lamp, cube])
    assert [c.group.title for c in win.inspector.cards] == ["Transform"]
    assert "2" in win.statusBar().currentMessage()
    win.inspector.add_component("RigidBody")
    assert all("RigidBody" in win.doc.data["scene"][i]["components"] for i in (cube, lamp))
    card = next(c for c in win.inspector.cards if c.group.title == "RigidBody")
    card.action.emit("remove", "RigidBody")
    assert not any("RigidBody" in win.doc.data["scene"][i]["components"] for i in (cube, lamp))
    win.doc.select("scene", [])
    assert win.statusBar().currentMessage() == ""


def test_names_are_not_overwritten_by_focus(win):
    a, b = place(win, "cube", 0, 0, 0), place(win, "sphere", 0, 0, 0)
    win.doc.select("scene", [a, b])
    win.inspector.name.setFocus()
    win.inspector.name.editingFinished.emit()
    assert win.doc.data["scene"][a]["name"] == "Cube"


def test_drag_of_250_objects_is_fast(win):
    """Её жалоба 07.12: при 229 выделенных шаг мыши занимал 100 мс."""
    doc = win.doc
    changes = {}
    for n in range(250):
        item = presets.make(doc, "cube")
        item["components"]["Transform"]["Position"] = [n % 16, 0, n // 16]
        changes[f"c{n}"] = item
    doc.edit("x", "scene", changes)
    doc.select("scene", list(changes))
    win.viewport.camera.distance = 60.0
    a, b = grab(win, "move", "x").lines[0]
    tool = win.viewport.tool
    tool.press((a + b) / 2, False)
    spent = []
    for n in range(8):
        start = time.perf_counter()
        tool.move((a + b) / 2 + (b - a) * .1 * (n + 1))
        spent.append(time.perf_counter() - start)
    tool.release(a)
    print("шаг, мс:", [round(s * 1000) for s in spent])
    assert sorted(spent)[4] < .03


# --- поля --------------------------------------------------------------------------------
def test_wheel_changes_number_and_is_one_undo(win):
    place(win, "cube", 0, 0, 0)
    count = win.doc.undo.count()
    box = editor(win, "Position").boxes[0]
    i = win.doc.selection["scene"][0]
    wheel(box, 1)                                   # её 10.12: без щелчка колесо листает «Свойства», а не меняет число
    assert transform(win, i)["Position"][0] == 0 and win.doc.undo.count() == count
    box.setFocus()
    for _ in range(3):
        wheel(box, 1)
    assert abs(transform(win, i)["Position"][0] - .3) < 1e-6 and win.doc.undo.count() == count + 1
    wheel(box, 1, Qt.KeyboardModifier.ShiftModifier)
    assert abs(transform(win, i)["Position"][0] - 1.3) < 1e-6
    wheel(box, -1, Qt.KeyboardModifier.ControlModifier)
    assert abs(transform(win, i)["Position"][0] - 1.29) < 1e-6


def test_drag_label_changes_number(win):
    i = place(win, "cube", 0, 0, 0)
    e = editor(win, "Roughness")
    label = next(card.form.labelForField(e) for card in win.inspector.cards if card.form.indexOf(e) >= 0)
    count = win.doc.undo.count()
    drag(label, QPointF(5, 5), QPointF(-11, 5))
    assert abs(win.doc.data["scene"][i]["components"]["MeshRenderer"]["Roughness"] - .2) < 1e-6
    assert win.doc.undo.count() == count + 1


def test_point_and_comma_both_work(win):
    i = place(win, "cube", 0, 0, 0)
    for text in ("2.5", "2,5"):
        box = editor(win, "Position").boxes[1]
        box.setValue(0)
        box.setFocus()
        box.selectAll()
        QTest.keyClicks(box, text)
        QTest.keyClick(box, Qt.Key.Key_Return)
        assert transform(win, i)["Position"][1] == 2.5, text


# --- карточки -----------------------------------------------------------------------------
def test_cards_fold_and_remember(win):
    a, b = place(win, "cube", 0, 0, 0), place(win, "cube", 1, 0, 0)
    card = next(c for c in win.inspector.cards if c.group.title == "MeshRenderer")
    card._toggle()
    assert card.body.isHidden()
    win.doc.select("scene", [a])
    assert next(c for c in win.inspector.cards if c.group.title == "MeshRenderer").body.isHidden()
    assert not next(c for c in win.inspector.cards if c.group.title == "Transform").body.isHidden()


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
            wait(lambda: (view.image.width(), view.image.height()) == size)
            area = view.area()
            assert abs(area.width() / area.height() - size[0] / size[1]) < .02
    game.menus.pause.trigger()
    assert not game.play.paused
    game.play.toggle()
    assert not game.menus.pause.isEnabled()
