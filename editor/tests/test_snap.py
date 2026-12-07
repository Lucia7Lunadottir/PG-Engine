import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QMouseEvent, QQuaternion, QVector3D
from PyQt6.QtWidgets import QApplication

from helpers import drag, pony
from pg_editor.core import picking, schema, transforms as tf
from pg_editor.scene.tools.placers import PLACERS
from test_tools import at, grab, place, screen, transform

CTRL = Qt.KeyboardModifier.ControlModifier


def ctrl_drag(widget, a, b):
    for kind, pos, button, held in ((QMouseEvent.Type.MouseButtonPress, a, Qt.MouseButton.LeftButton, Qt.MouseButton.LeftButton),
                                    (QMouseEvent.Type.MouseMove, b, Qt.MouseButton.NoButton, Qt.MouseButton.LeftButton),
                                    (QMouseEvent.Type.MouseButtonRelease, b, Qt.MouseButton.LeftButton, Qt.MouseButton.NoButton)):
        QApplication.sendEvent(widget, QMouseEvent(kind, pos, QPointF(widget.mapToGlobal(pos.toPoint())), button, held, CTRL))


def hub(win, i):
    return screen(win, at(win, i))


def ground(win):
    return next(i for i, e in win.doc.data["scene"].items() if e["name"] == "Ground")


# --- Ctrl -----------------------------------------------------------------------------
def test_ctrl_snaps_and_release_does_not(win):
    i = place(win, "cube", 0, 0, 0)
    a, b = grab(win, "move", "x").lines[0]
    ctrl_drag(win.viewport, (a + b) / 2, (a + b) / 2 + (b - a) * .83)
    x = transform(win, i)["Position"][0]
    assert x > 0 and x % .5 == 0
    a, b = grab(win, "move", "x").lines[0]
    drag(win.viewport, (a + b) / 2, (a + b) / 2 + (b - a) * .37)
    assert transform(win, i)["Position"][0] % .5 != 0


def test_ctrl_inverts_enabled_magnet(win):
    i = place(win, "cube", 0, 0, 0)
    win.scene_page.snap_box.setChecked(True)
    a, b = grab(win, "move", "x").lines[0]
    ctrl_drag(win.viewport, (a + b) / 2, (a + b) / 2 + (b - a) * .37)
    assert transform(win, i)["Position"][0] % .5 != 0


# --- за середину ----------------------------------------------------------------------
def test_free_drag_follows_cursor(win):
    i = place(win, "cube", 0, 1, 0)
    start = hub(win, i)
    drag(win.viewport, start, start + QPointF(70, -30))
    assert (hub(win, i) - start - QPointF(70, -30)).manhattanLength() < 3


def test_surface_puts_cube_on_top_of_another(win):
    base = place(win, "cube", 2, .5, 0)
    win.doc.patch("x", "scene", base, ["components", "Transform", "Scale"], [2, 1, 2])
    i = place(win, "cube", -2, .5, 0)
    win.scene_page.use("move")
    win.viewport.context.snap.target = "surface"
    ctrl_drag(win.viewport, hub(win, i), screen(win, QVector3D(2, 1, 0)))
    assert (at(win, i) - QVector3D(2, 1.5, 0)).length() < .05
    # на землю
    ctrl_drag(win.viewport, hub(win, i), screen(win, QVector3D(-3, 0, 1)))
    assert (at(win, i) - QVector3D(-3, .5, 1)).length() < .05


def test_surface_never_sticks_to_itself(win):
    i = place(win, "cube", 0, 3, 0)
    win.scene_page.use("move")
    win.viewport.context.snap.target = "surface"
    p = hub(win, i)
    ctrl_drag(win.viewport, p, p + QPointF(4, 4))
    assert at(win, i).y() < 2


def test_surface_align_tilts(win):
    slope = place(win, "cube", 2, .5, 0)
    win.doc.patch("x", "scene", slope, ["components", "Transform", "Rotation"], [0, 0, -30])
    i = place(win, "cube", -2, .5, 0)
    win.scene_page.use("move")
    win.viewport.context.snap.target = "surface"
    win.scene_page.align_box.setChecked(True)
    q = QQuaternion.fromEulerAngles(0, 0, -30)
    top = QVector3D(2, .5, 0) + q.rotatedVector(QVector3D(0, .5, 0))
    ctrl_drag(win.viewport, hub(win, i), screen(win, top))
    up = tf.world_rotation(win.doc.data["scene"], i).rotatedVector(QVector3D(0, 1, 0))
    assert QVector3D.dotProduct(up, q.rotatedVector(QVector3D(0, 1, 0))) > .999
    assert abs((at(win, i) - QVector3D(2, .5, 0)).length() - 1) < .05


def test_vertex_joins_corners(win):
    place(win, "cube", 2, .5, 0)
    i = place(win, "cube", -2, .5, 0)
    win.scene_page.use("move")
    win.viewport.context.snap.target = "vertex"
    ctrl_drag(win.viewport, hub(win, i), screen(win, QVector3D(1.5, 1, .5)) + QPointF(5, 5))
    mine = picking.corners(win.doc.data["scene"], i)
    assert min((c - QVector3D(1.5, 1, .5)).length() for c in mine) < 1e-3


def test_all_placers_in_menu(win):
    assert [win.scene_page.targets.itemData(i) for i in range(win.scene_page.targets.count())] == list(PLACERS)


# --- выбор по телу ----------------------------------------------------------------------
def test_click_anywhere_on_body_selects_nearest(win):
    far, near = place(win, "cube", 0, 1, -3), place(win, "cube", 0, 1, 0)
    for i in (far, near):
        win.doc.patch("x", "scene", i, ["components", "Transform", "Scale"], [2, 2, 2])
    assert win.viewport.context.pick(screen(win, QVector3D(.8, 1.8, 1))) == near
    assert win.viewport.context.pick(screen(win, QVector3D(4.5, 0, 4.5))) == ground(win)
    win.doc.patch("x", "scene", near, ["active"], False)
    assert win.viewport.context.pick(screen(win, QVector3D(0, 1.5, 0))) != near


@pytest.mark.parametrize("mesh,hit", [("Cube", True), ("Sphere", False)])
def test_ray_knows_shape(win, mesh, hit):
    """Угол коробки у куба есть, у сферы — нет."""
    scene = {"a": {"parent": None, "active": True, "folder": False, "components": {
        "Transform": {"Position": [0, 0, 0], "Rotation": [0, 0, 0], "Scale": [1, 1, 1]}, "MeshRenderer": {"Mesh": mesh}}}}
    found = picking.cast(scene, QVector3D(.45, .45, 5), QVector3D(0, 0, -1))
    assert bool(found) is hit
    centre = picking.cast(scene, QVector3D(0, 0, 5), QVector3D(0, 0, -1))
    assert (centre.point - QVector3D(0, 0, .5)).length() < 1e-4 and centre.normal.z() > .99


def test_mesh_lists_agree():
    field = next(f for f in schema.COMPONENTS["MeshRenderer"] if f.name == "Mesh")
    assert list(field.options) == list(schema.MESHES)
