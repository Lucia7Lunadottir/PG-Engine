"""Квадратики у стрелок и видимость выделения."""
import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest

from helpers import LEFT, drag, rows
from pg_editor.core import scene_ops
from test_snap import ctrl_drag
from test_tools import at, grab, place, screen, transform


def middle(handle):
    return sum((handle.square.at(index) for index in range(4)), QPointF()) / 4


@pytest.mark.parametrize("name,fixed", [("xy", 2), ("yz", 0), ("xz", 1)])
def test_square_moves_two_axes_only(win, name, fixed):
    entity_id = place(win, "cube", 0, 1, 0)
    count = win.doc.undo.count()
    start = middle(grab(win, "move", name))
    drag(win.viewport, start, start + QPointF(50, -35))
    position = transform(win, entity_id)["Position"]
    base = [0, 1, 0]
    assert abs(position[fixed] - base[fixed]) < 1e-3
    assert all(abs(position[index] - base[index]) > .05 for index in range(3) if index != fixed)
    assert win.doc.undo.count() == count + 1


def test_square_snaps_with_ctrl(win):
    entity_id = place(win, "cube", 0, 1, 0)
    start = middle(grab(win, "move", "xz"))
    ctrl_drag(win.viewport, start, start + QPointF(60, 25))
    position = transform(win, entity_id)["Position"]
    assert position[0] % .5 == 0 and position[2] % .5 == 0 and (position[0] or position[2])


def test_square_scales_two_axes(win):
    entity_id = place(win, "cube", 0, 1, 0)
    start = middle(grab(win, "scale", "xy"))
    hub = screen(win, at(win, entity_id))
    drag(win.viewport, start, hub + (start - hub) * 2)
    scale = transform(win, entity_id)["Scale"]
    assert scale[0] == scale[1] and 1.8 < scale[0] < 2.2 and scale[2] == 1


def test_selecting_in_scene_reveals_in_tree(win):
    cube = place(win, "cube", 0, 1, 0)
    folder = scene_ops.create_folder(win.doc, "F", [cube])
    for step in range(60):
        place(win, "cube", 20 + step, 0, 0)
    win.doc.select("scene", [])
    win.scene_page.use("select")
    win.viewport.camera.target = at(win, cube)
    QTest.mouseClick(win.viewport, LEFT, pos=screen(win, at(win, cube)).toPoint())
    assert win.doc.selection["scene"] == [cube]
    assert win.hierarchy.state()["selection"] == [cube] and rows(win)[cube]["parent"] == folder
    # раскрыть папку и прокрутить к объекту — дело окна на C#: HierarchyTreeTests.RowsAreShownByParentsAndFoldersFold


def test_box_selects_while_dragging(win):
    entity_id = place(win, "cube", -2, 0, 0)
    win.doc.select("scene", [])
    win.scene_page.use("select")
    tool, screen_point = win.viewport.tool, screen(win, at(win, entity_id))
    tool.press(screen_point - QPointF(40, 40), False)
    tool.move(screen_point + QPointF(40, 40))
    assert entity_id in win.doc.selection["scene"]                       # мышь ещё не отпущена
    tool.move(screen_point - QPointF(30, 30))
    assert entity_id not in win.doc.selection["scene"]
    tool.release(screen_point - QPointF(30, 30))
