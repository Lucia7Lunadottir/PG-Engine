import pytest
from PyQt6.QtCore import Qt
from PyQt6.QtGui import QQuaternion, QVector3D
from PyQt6.QtTest import QTest

from helpers import drag
from pg_editor.core import transforms
from test_snap import ctrl_drag
from test_tools import at, grab, place, transform


def turned(win, *rot):
    entity_id = place(win, "cube", .2, 1.3, .1)
    win.doc.patch("x", "scene", entity_id, ["components", "Transform", "Rotation"], list(rot))
    return entity_id


def pull(win, tool, axis, fraction=1.0, do=drag):
    line_start, line_end = grab(win, tool, axis).lines[0]
    do(win.viewport, (line_start + line_end) / 2, (line_start + line_end) / 2 + (line_end - line_start) * fraction)


@pytest.mark.parametrize("space,expected", [("local", QQuaternion.fromEulerAngles(0, 40, 30).rotatedVector(QVector3D(1, 0, 0))),
                                            ("global", QVector3D(1, 0, 0)), ("grid", QVector3D(1, 0, 0))])
def test_move_direction(win, space, expected):
    entity_id = turned(win, 0, 40, 30)
    win.scene_page.use_space(space)
    old = at(win, entity_id)
    pull(win, "move", "x")
    way = at(win, entity_id) - old
    assert way.length() > .2
    assert QVector3D.dotProduct(way.normalized(), expected) > .999


def test_local_rotation_turns_around_own_axis(win):
    entity_id = turned(win, 0, 0, 50)
    before = transforms.world_rotation(win.doc.data["scene"], entity_id)
    up = before.rotatedVector(QVector3D(0, 1, 0))
    win.scene_page.use_space("local")
    ring = grab(win, "rotate", "y").lines
    drag(win.viewport, ring[5][0], ring[9][0])
    after = transforms.world_rotation(win.doc.data["scene"], entity_id)
    assert QVector3D.dotProduct(after.rotatedVector(QVector3D(0, 1, 0)), up) > .999      # своя ось Y на месте
    assert QVector3D.dotProduct(after.rotatedVector(QVector3D(1, 0, 0)), before.rotatedVector(QVector3D(1, 0, 0))) < .99


def test_grid_lands_exactly_on_lines(win):
    entity_id = turned(win, 0, 0, 0)
    win.scene_page.use_space("grid")
    pull(win, "move", "x", .8)
    x = transform(win, entity_id)["Position"][0]
    assert x % .5 == 0 and x > .2               # начинал с 0.2: встал на линию, а не на 0.2 + шаг
    pull(win, "move", "x", .37, ctrl_drag)      # Ctrl отпускает
    assert transform(win, entity_id)["Position"][0] % .5 != 0


def test_grid_rotation_steps(win):
    entity_id = turned(win, 0, 0, 0)
    win.scene_page.use_space("grid")
    ring = grab(win, "rotate", "y").lines
    drag(win.viewport, ring[5][0], ring[10][0])
    turn = transform(win, entity_id)["Rotation"][1]
    assert turn and abs(turn / 15 - round(turn / 15)) < 1e-3


def test_grid_center_drag(win):
    entity_id = turned(win, 0, 0, 0)
    win.scene_page.use_space("grid")
    from test_snap import hub
    from PyQt6.QtCore import QPointF
    win.scene_page.use("move")
    drag(win.viewport, hub(win, entity_id), hub(win, entity_id) + QPointF(80, -50))
    assert all(abs(coordinate / .5 - round(coordinate / .5)) < 1e-3 for coordinate in transform(win, entity_id)["Position"])


def test_x_key_cycles(win):
    win.activateWindow()
    win.viewport.setFocus()
    seen = []
    for _ in range(3):
        QTest.keyClick(win.viewport, Qt.Key.Key_X)
        seen.append(win.viewport.context.space_name)
    assert sorted(seen) == ["global", "grid", "local"] and win.scene_page.spaces.currentData() == seen[-1]
