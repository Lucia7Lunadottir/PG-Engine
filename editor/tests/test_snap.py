import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QMouseEvent, QQuaternion, QVector3D
from PyQt6.QtWidgets import QApplication

from helpers import drag, pony
from pg_editor.core import picking, schema, transforms
from pg_editor.scene.tools.placers import PLACERS
from test_tools import at, grab, place, screen, transform

CTRL = Qt.KeyboardModifier.ControlModifier


def ctrl_drag(widget, start, end):
    for kind, pos, button, held in ((QMouseEvent.Type.MouseButtonPress, start, Qt.MouseButton.LeftButton, Qt.MouseButton.LeftButton),
                                    (QMouseEvent.Type.MouseMove, end, Qt.MouseButton.NoButton, Qt.MouseButton.LeftButton),
                                    (QMouseEvent.Type.MouseButtonRelease, end, Qt.MouseButton.LeftButton, Qt.MouseButton.NoButton)):
        QApplication.sendEvent(widget, QMouseEvent(kind, pos, QPointF(widget.mapToGlobal(pos.toPoint())), button, held, CTRL))


def hub(win, entity_id):
    return screen(win, at(win, entity_id))


def ground(win):
    return next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Ground")


# --- Ctrl -----------------------------------------------------------------------------
def test_ctrl_snaps_and_release_does_not(win):
    entity_id = place(win, "cube", 0, 0, 0)
    line_start, line_end = grab(win, "move", "x").lines[0]
    ctrl_drag(win.viewport, (line_start + line_end) / 2, (line_start + line_end) / 2 + (line_end - line_start) * .83)
    x = transform(win, entity_id)["Position"][0]
    assert x > 0 and x % .5 == 0
    line_start, line_end = grab(win, "move", "x").lines[0]
    drag(win.viewport, (line_start + line_end) / 2, (line_start + line_end) / 2 + (line_end - line_start) * .37)
    assert transform(win, entity_id)["Position"][0] % .5 != 0


def test_ctrl_inverts_enabled_magnet(win):
    entity_id = place(win, "cube", 0, 0, 0)
    win.scene_page.snap_box.setChecked(True)
    line_start, line_end = grab(win, "move", "x").lines[0]
    ctrl_drag(win.viewport, (line_start + line_end) / 2, (line_start + line_end) / 2 + (line_end - line_start) * .37)
    assert transform(win, entity_id)["Position"][0] % .5 != 0


# --- за середину ----------------------------------------------------------------------
def test_free_drag_follows_cursor(win):
    entity_id = place(win, "cube", 0, 1, 0)
    start = hub(win, entity_id)
    drag(win.viewport, start, start + QPointF(70, -30))
    assert (hub(win, entity_id) - start - QPointF(70, -30)).manhattanLength() < 3


def test_surface_puts_cube_on_top_of_another(win):
    base = place(win, "cube", 2, .5, 0)
    win.doc.patch("x", "scene", base, ["components", "Transform", "Scale"], [2, 1, 2])
    entity_id = place(win, "cube", -2, .5, 0)
    win.scene_page.use("move")
    win.viewport.context.snap.target = "surface"
    ctrl_drag(win.viewport, hub(win, entity_id), screen(win, QVector3D(2, 1, 0)))
    assert (at(win, entity_id) - QVector3D(2, 1.5, 0)).length() < .05
    # на землю
    ctrl_drag(win.viewport, hub(win, entity_id), screen(win, QVector3D(-3, 0, 1)))
    assert (at(win, entity_id) - QVector3D(-3, .5, 1)).length() < .05


def test_surface_never_sticks_to_itself(win):
    entity_id = place(win, "cube", 0, 3, 0)
    win.scene_page.use("move")
    win.viewport.context.snap.target = "surface"
    hub_point = hub(win, entity_id)
    ctrl_drag(win.viewport, hub_point, hub_point + QPointF(4, 4))
    assert at(win, entity_id).y() < 2


def test_surface_align_tilts(win):
    slope = place(win, "cube", 2, .5, 0)
    win.doc.patch("x", "scene", slope, ["components", "Transform", "Rotation"], [0, 0, -30])
    entity_id = place(win, "cube", -2, .5, 0)
    win.scene_page.use("move")
    win.viewport.context.snap.target = "surface"
    win.scene_page.align_box.setChecked(True)
    rotation = QQuaternion.fromEulerAngles(0, 0, -30)
    top = QVector3D(2, .5, 0) + rotation.rotatedVector(QVector3D(0, .5, 0))
    ctrl_drag(win.viewport, hub(win, entity_id), screen(win, top))
    up = transforms.world_rotation(win.doc.data["scene"], entity_id).rotatedVector(QVector3D(0, 1, 0))
    assert QVector3D.dotProduct(up, rotation.rotatedVector(QVector3D(0, 1, 0))) > .999
    assert abs((at(win, entity_id) - QVector3D(2, .5, 0)).length() - 1) < .05


def test_vertex_joins_corners(win):
    place(win, "cube", 2, .5, 0)
    entity_id = place(win, "cube", -2, .5, 0)
    win.scene_page.use("move")
    win.viewport.context.snap.target = "vertex"
    ctrl_drag(win.viewport, hub(win, entity_id), screen(win, QVector3D(1.5, 1, .5)) + QPointF(5, 5))
    mine = picking.corners(win.doc.data["scene"], entity_id)
    assert min((corner - QVector3D(1.5, 1, .5)).length() for corner in mine) < 1e-3


def test_all_placers_in_menu(win):
    assert [win.scene_page.targets.itemData(index) for index in range(win.scene_page.targets.count())] == list(PLACERS)


# --- выбор по телу ----------------------------------------------------------------------
def test_click_anywhere_on_body_selects_nearest(win):
    far, near = place(win, "cube", 0, 1, -3), place(win, "cube", 0, 1, 0)
    for entity_id in (far, near):
        win.doc.patch("x", "scene", entity_id, ["components", "Transform", "Scale"], [2, 2, 2])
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
    field = next(field for field in schema.COMPONENTS["MeshRenderer"] if field.name == "Mesh")
    assert list(field.options) == list(schema.MESHES)
