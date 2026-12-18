import pytest
from PyQt6.QtCore import QPoint, QPointF, Qt
from PyQt6.QtGui import QGuiApplication, QVector3D
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from helpers import LEFT, RIGHT, drag, pony
from pg_editor import commands
from pg_editor.core import presets, scene_ops, transforms


def at(win, item_id):
    return transforms.origin(win.doc.data["scene"], item_id)


def screen(win, point):
    return win.viewport.context.projector().point(point)


def place(win, preset, *pos, parent=None):
    entity_id = presets.create(win.doc, preset, parent)
    win.doc.patch("x", "scene", entity_id, ["components", "Transform", "Position"], list(pos))
    return entity_id


def transform(win, entity_id):
    return win.doc.data["scene"][entity_id]["components"]["Transform"]


def key(command_key):
    return next(event for event in commands.EDIT + commands.ORGANIZE + commands.ARRANGE
                if event.key == command_key)


def grab(win, tool, name):
    win.scene_page.use(tool)
    return next(all_handle for all_handle in win.viewport.tool.all_handles() if all_handle.name == name)


# --- выбор и камера ---------------------------------------------------------------
def test_click_select_deselect_and_orbit(win):
    viewport = win.viewport
    QTest.mouseClick(viewport, LEFT, pos=screen(win, at(win, pony(win))).toPoint())
    assert win.doc.selection["scene"] == [pony(win)]
    QTest.mouseClick(viewport, LEFT, pos=QPoint(3, 3))
    assert win.doc.selection["scene"] == []
    yaw = viewport.camera.yaw
    drag(viewport, QPoint(100, 100), QPoint(160, 100), RIGHT)
    assert viewport.camera.yaw != yaw and not win.doc.undo.canUndo()


def test_box_select(win):
    first_cube, entity_id = place(win, "cube", -2, 0, 0), place(win, "cube", -2.5, 0, .5)
    win.doc.select("scene", [])
    win.scene_page.use("select")
    points = [screen(win, at(win, item_id)) for item_id in (first_cube, entity_id)]
    lo = QPointF(min(point.x() for point in points) - 30, min(point.y() for point in points) - 30)
    hi = QPointF(max(point.x() for point in points) + 30, max(point.y() for point in points) + 30)
    drag(win.viewport, lo, hi)
    assert {first_cube, entity_id} <= set(win.doc.selection["scene"]) and pony(win) not in win.doc.selection["scene"]


# --- ручки --------------------------------------------------------------------------
@pytest.mark.parametrize("axis", "xyz")
def test_move_along_axis_is_one_undo(win, axis):
    pony_id = pony(win)
    win.doc.select("scene", [pony_id])
    line_start, line_end = grab(win, "move", axis).lines[0]
    before, count = at(win, pony_id), win.doc.undo.count()
    mid = (line_start + line_end) / 2
    drag(win.viewport, mid, mid + (line_end - line_start))
    moved = at(win, pony_id) - before
    axis_index = "xyz".index(axis)
    assert moved[axis_index] > .3 and all(abs(moved[index]) < 1e-3 for index in range(3) if index != axis_index)
    assert win.doc.undo.count() == count + 1
    win.doc.undo.undo()
    assert (at(win, pony_id) - before).length() < 1e-5


def test_move_snaps_to_grid(win):
    entity_id = place(win, "cube", 0, 0, 0)
    win.scene_page.snap_box.setChecked(True)
    line_start, line_end = grab(win, "move", "x").lines[0]
    drag(win.viewport, (line_start + line_end) / 2, (line_start + line_end) / 2 + (line_end - line_start) * .8)
    x = transform(win, entity_id)["Position"][0]
    assert x >= .5 and x % .5 == 0


def test_child_of_rotated_parent_moves_along_world_axis(win):
    parent = place(win, "empty", 0, 0, 0)
    win.doc.patch("x", "scene", parent, ["components", "Transform", "Rotation"], [0, 90, 0])
    child = place(win, "cube", 1, 0, 0, parent=parent)
    old = at(win, child)
    assert abs(old.z() + 1) < 1e-4
    line_start, line_end = grab(win, "move", "x").lines[0]
    drag(win.viewport, (line_start + line_end) / 2, (line_start + line_end) / 2 + (line_end - line_start))
    assert at(win, child).x() > old.x() + .2 and abs(at(win, child).z() - old.z()) < 1e-3


@pytest.mark.parametrize("axis", "xyz")
@pytest.mark.parametrize("yaw", [35, 215])
def test_rotation_follows_mouse(win, axis, yaw):
    """Точка кольца, за которую взялись, едет за курсором — с любой стороны объекта."""
    win.viewport.camera.yaw = yaw
    entity_id = place(win, "cube", 0, 1, 0)
    ring = grab(win, "rotate", axis).lines
    start, end = ring[5][0], ring[9][0]
    drag(win.viewport, start, end)
    from PyQt6.QtGui import QQuaternion
    rotation = QQuaternion.fromEulerAngles(QVector3D(*transform(win, entity_id)["Rotation"]))
    vec, angle = rotation.getAxisAndAngle()
    axis_index = "xyz".index(axis)
    assert vec[axis_index] * angle > 5, (vec, angle)     # кольцо идёт в положительную сторону оси


def test_scale_one_side_and_whole(win):
    entity_id = place(win, "cube", 0, 0, 0)
    line_start, line_end = grab(win, "scale", "x").lines[0]
    drag(win.viewport, (line_start + line_end) / 2, (line_start + line_end) / 2 + (line_end - line_start) * .5)
    scale = transform(win, entity_id)["Scale"]
    assert scale[0] > 1.2 and scale[1:] == [1, 1]
    win.doc.undo.undo()
    line_start, line_end = grab(win, "scale", "all").lines[0]
    drag(win.viewport, (line_start + line_end) / 2, (line_start + line_end) / 2 + (line_end - line_start) * .5)
    scale = transform(win, entity_id)["Scale"]
    assert scale[0] > 1.2 and scale[0] == scale[1] == scale[2]


# --- по земле -------------------------------------------------------------------------
def test_zone_tool_draws_darkness(win):
    win.scene_page.use("zone")
    win.viewport.tool.values["Mode"] = "Darkness"
    direction, vector = QVector3D(-2, 0, -1), QVector3D(2, 0, 2)
    drag(win.viewport, screen(win, direction), screen(win, vector))
    zone = win.doc.data["scene"][win.doc.selection["scene"][0]]["components"]
    assert zone["LightZone"]["Mode"] == "Darkness"
    assert zone["LightZone"]["Size"] == pytest.approx([4, 4, 3], abs=.1)
    assert zone["Transform"]["Position"] == pytest.approx([0, 2, .5], abs=.1)
    count = win.doc.undo.count()
    QTest.mouseClick(win.viewport, LEFT, pos=QPoint(400, 300))      # просто щелчок зону не создаёт
    assert win.doc.undo.count() == count


def test_brush_fills_folder_with_one_undo(win):
    tree = place(win, "tree", 0, .5, 0)
    count_before, count = len(win.doc.data["scene"]), win.doc.undo.count()
    win.scene_page.use("brush")
    drag(win.viewport, screen(win, QVector3D(-2, 0, 0)), screen(win, QVector3D(3, 0, 0)))
    scene = win.doc.data["scene"]
    folder = next(item_key for item_key, value in scene.items() if value["folder"])
    trees = [item_key for item_key, value in scene.items() if value["parent"] == folder]
    assert len(trees) > 5 and win.doc.undo.count() == count + 1
    points = [at(win, tree) for tree in trees]
    flat = [QVector3D(point.x(), 0, point.z()) for point in points]
    assert min((first_point - second_point).length() for index, first_point in enumerate(flat) for second_point in flat[:index]) > 1.49
    assert all(abs(point.y() - transforms.half_height(scene, tree)) < .02 for point, tree in zip(points, trees))
    assert win.doc.selection["scene"] == [tree]
    win.doc.undo.undo()
    assert len(win.doc.data["scene"]) == count_before


def test_switching_tool_mid_stroke_keeps_undo_working(win):
    place(win, "tree", 0, .5, 0)
    win.scene_page.use("brush")
    QTest.mousePress(win.viewport, LEFT, pos=screen(win, QVector3D(2, 0, 0)).toPoint())
    win.scene_page.use("move")
    QTest.mouseRelease(win.viewport, LEFT, pos=QPoint(10, 10))
    assert win.doc.undo.canUndo()
    count = len(win.doc.data["scene"])
    win.doc.undo.undo()
    assert len(win.doc.data["scene"]) < count


def test_tool_options_and_paint(win):
    for name in win.viewport.tools:
        win.scene_page.use(name)
        win.doc.select("scene", [pony(win)])
        drag(win.viewport, QPoint(200, 300), QPoint(260, 330))
        win.viewport.grab()
        assert win.scene_page.options.layout().count() == 2 * len(win.viewport.tool.options)


def test_tool_shortcuts_do_not_steal_typing(win):
    win.activateWindow()
    win.doc.select("scene", [pony(win)])
    win.scene_page.use("move")
    win.viewport.setFocus()
    QTest.keyClick(win.viewport, Qt.Key.Key_E)
    assert win.viewport.tool.name == "rotate"
    from PyQt6.QtWidgets import QLineEdit
    box = QLineEdit(win)                                          # печатают в поле ввода — инструмент не переключается
    box.show()
    box.setFocus()
    QTest.keyClicks(box, "wr")
    assert box.text() == "wr" and win.viewport.tool.name == "rotate"
    box.deleteLater()


def test_measure_freezes_after_release(win):
    win.scene_page.use("measure")
    drag(win.viewport, screen(win, QVector3D(-1, 0, 0)), screen(win, QVector3D(2, 0, 0)))
    tool = win.viewport.tool
    length = (tool.b - tool.a).length()
    assert abs(length - 3) < .1
    tool.move(QPointF(10, 400))
    assert (tool.b - tool.a).length() == length


# --- папки ------------------------------------------------------------------------------
def test_folder_groups_and_ungroups(win):
    first_cube, entity_id = place(win, "cube", 1, 0, 0), place(win, "cube", 2, 0, 0)
    win.doc.select("scene", [first_cube, entity_id])
    count = win.doc.undo.count()
    win.run_in_scene(key("folder.new"))
    folder = win.doc.selection["scene"][0]
    scene = win.doc.data["scene"]
    assert scene[folder]["folder"] and scene[first_cube]["parent"] == scene[entity_id]["parent"] == folder
    assert scene[folder]["components"] == {} and at(win, first_cube).x() == 1 and win.doc.undo.count() == count + 1
    QApplication.processEvents()
    win.viewport.grab()
    # двигаем папку — едет содержимое
    handle_line = grab(win, "move", "y").lines[0]
    drag(win.viewport, (handle_line[0] + handle_line[1]) / 2, (handle_line[0] + handle_line[1]) / 2 + (handle_line[1] - handle_line[0]))
    assert at(win, first_cube).y() > .2 and abs(at(win, first_cube).y() - at(win, entity_id).y()) < 1e-4
    win.run_in_scene(key("folder.ungroup"))
    assert folder not in win.doc.data["scene"] and win.doc.data["scene"][first_cube]["parent"] is None
    win.doc.undo.undo()
    assert win.doc.data["scene"][first_cube]["parent"] == folder


def test_empty_folder_and_save(win, tmp_path):
    win.doc.select("scene", [])
    win.run_in_scene(key("folder.new"))
    folder = win.doc.selection["scene"][0]
    for name in win.viewport.tools:         # ни один инструмент не падает на пустой папке
        win.scene_page.use(name)
        drag(win.viewport, QPoint(200, 300), QPoint(230, 330))
    win.doc.save(tmp_path / "a.pgscene")
    win.doc.load(tmp_path / "a.pgscene")
    assert win.doc.data["scene"][folder]["folder"] and "Transform" not in win.doc.data["scene"][folder]["components"]


def test_project_folder_names_do_not_collide(win, tmp_path):
    win.files.set_root(tmp_path)
    first_folder, second_folder = win.files.new_folder(tmp_path), win.files.new_folder(tmp_path)
    assert first_folder.is_dir() and second_folder.is_dir() and first_folder != second_folder


def test_reparent_keeps_place_in_world(win):
    parent = place(win, "empty", 5, 1, 2)
    win.doc.patch("x", "scene", parent, ["components", "Transform", "Rotation"], [0, 40, 0])
    win.doc.patch("x", "scene", parent, ["components", "Transform", "Scale"], [2, 2, 2])
    cube = place(win, "cube", 1, 2, 3)
    old = transforms.world_matrix(win.doc.data["scene"], cube)
    scene_ops.reparent(win.doc, [cube], parent)
    new = transforms.world_matrix(win.doc.data["scene"], cube)
    assert win.doc.data["scene"][cube]["parent"] == parent
    assert all(abs(x - y) < 1e-3 for x, y in zip(old.data(), new.data()))


# --- команды ----------------------------------------------------------------------------
def test_align_distribute_drop(win):
    ids = [place(win, "cube", x, 3, x) for x in (0, 1, 8)]
    scene_ops.distribute(win.doc, ids, "x")
    assert [at(win, item_id).x() for item_id in ids] == [0, 4, 8]
    win.doc.select("scene", ids)
    scene_ops.align(win.doc, ids, "z")
    assert [at(win, item_id).z() for item_id in ids] == [8, 8, 8]
    scene_ops.drop_to_ground(win.doc, ids)
    assert [at(win, item_id).y() for item_id in ids] == [.5, .5, .5]


def test_copy_paste_cut(win):
    parent = place(win, "empty", 0, 0, 0)
    place(win, "cube", 1, 0, 0, parent=parent)
    win.doc.select("scene", [parent])
    count = len(win.doc.data["scene"])
    win.run_in_scene(key("edit.copy"))
    win.run_in_scene(key("edit.paste"))
    assert len(win.doc.data["scene"]) == count + 2
    new = win.doc.selection["scene"][0]
    assert new != parent and sum(entity["parent"] == new for entity in win.doc.data["scene"].values()) == 1
    win.run_in_scene(key("edit.cut"))
    assert len(win.doc.data["scene"]) == count
    for junk in ("", "привет", "[]", '{"pg-engine":"scene"}', '{"pg-engine":"scene","items":{"a":{}},"ids":["a"]}'):
        QGuiApplication.clipboard().setText(junk)
        win.run_in_scene(key("edit.paste"))
    assert len(win.doc.data["scene"]) == count


# Поиск в «Иерархии» оставляет подходящие объекты и их родителей — это дерево окна на C#:
# engine/tests/PG.Editor.Tests/HierarchyTreeTests.cs (SearchKeepsMatchesAndTheirParents).
