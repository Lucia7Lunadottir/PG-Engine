"""Квадратики у стрелок и видимость выделения."""
import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest

from helpers import LEFT, drag
from pg_editor.core import scene_ops as so
from test_snap import ctrl_drag
from test_tools import at, grab, place, screen, transform


def middle(handle):
    return sum((handle.square.at(i) for i in range(4)), QPointF()) / 4


@pytest.mark.parametrize("name,fixed", [("xy", 2), ("yz", 0), ("xz", 1)])
def test_square_moves_two_axes_only(win, name, fixed):
    i = place(win, "cube", 0, 1, 0)
    count = win.doc.undo.count()
    start = middle(grab(win, "move", name))
    drag(win.viewport, start, start + QPointF(50, -35))
    p = transform(win, i)["Position"]
    base = [0, 1, 0]
    assert abs(p[fixed] - base[fixed]) < 1e-3
    assert all(abs(p[k] - base[k]) > .05 for k in range(3) if k != fixed)
    assert win.doc.undo.count() == count + 1


def test_square_snaps_with_ctrl(win):
    i = place(win, "cube", 0, 1, 0)
    start = middle(grab(win, "move", "xz"))
    ctrl_drag(win.viewport, start, start + QPointF(60, 25))
    p = transform(win, i)["Position"]
    assert p[0] % .5 == 0 and p[2] % .5 == 0 and (p[0] or p[2])


def test_square_scales_two_axes(win):
    i = place(win, "cube", 0, 1, 0)
    start = middle(grab(win, "scale", "xy"))
    hub = screen(win, at(win, i))
    drag(win.viewport, start, hub + (start - hub) * 2)
    s = transform(win, i)["Scale"]
    assert s[0] == s[1] and 1.8 < s[0] < 2.2 and s[2] == 1


def test_selecting_in_scene_reveals_in_tree(win):
    cube = place(win, "cube", 0, 1, 0)
    folder = so.create_folder(win.doc, "F", [cube])
    for n in range(60):
        place(win, "cube", 20 + n, 0, 0)
    win.hierarchy.items[folder].setExpanded(False)
    win.doc.select("scene", [])
    win.scene_page.use("select")
    win.viewport.camera.target = at(win, cube)
    QTest.mouseClick(win.viewport, LEFT, pos=screen(win, at(win, cube)).toPoint())
    assert win.doc.selection["scene"] == [cube]
    item = win.hierarchy.items[cube]
    assert item.parent().isExpanded() and item.isSelected()
    assert win.hierarchy.tree.viewport().rect().intersects(win.hierarchy.tree.visualItemRect(item))


def test_box_selects_while_dragging(win):
    a = place(win, "cube", -2, 0, 0)
    win.doc.select("scene", [])
    win.scene_page.use("select")
    tool, p = win.viewport.tool, screen(win, at(win, a))
    tool.press(p - QPointF(40, 40), False)
    tool.move(p + QPointF(40, 40))
    assert a in win.doc.selection["scene"]                       # мышь ещё не отпущена
    tool.move(p - QPointF(30, 30))
    assert a not in win.doc.selection["scene"]
    tool.release(p - QPointF(30, 30))
