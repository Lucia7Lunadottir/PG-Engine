import pytest
from PyQt6.QtCore import QPoint, QPointF, Qt
from PyQt6.QtGui import QGuiApplication, QVector3D
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from helpers import LEFT, RIGHT, drag, pony
from pg_editor import commands
from pg_editor.core import presets, scene_ops as so, transforms as tf


def at(win, item_id):
    return tf.origin(win.doc.data["scene"], item_id)


def screen(win, point):
    return win.viewport.context.projector().point(point)


def place(win, preset, *pos, parent=None):
    i = presets.create(win.doc, preset, parent)
    win.doc.patch("x", "scene", i, ["components", "Transform", "Position"], list(pos))
    return i


def transform(win, i):
    return win.doc.data["scene"][i]["components"]["Transform"]


def key(command_key):
    return next(c for c in commands.EDIT + commands.ORGANIZE + commands.ARRANGE + commands.UI_ARRANGE
                if c.key == command_key)


def grab(win, tool, name):
    win.scene_page.use(tool)
    return next(h for h in win.viewport.tool.all_handles() if h.name == name)


# --- выбор и камера ---------------------------------------------------------------
def test_click_select_deselect_and_orbit(win):
    v = win.viewport
    QTest.mouseClick(v, LEFT, pos=screen(win, at(win, pony(win))).toPoint())
    assert win.doc.selection["scene"] == [pony(win)]
    QTest.mouseClick(v, LEFT, pos=QPoint(3, 3))
    assert win.doc.selection["scene"] == []
    yaw = v.camera.yaw
    drag(v, QPoint(100, 100), QPoint(160, 100), RIGHT)
    assert v.camera.yaw != yaw and not win.doc.undo.canUndo()


def test_box_select(win):
    a, b = place(win, "cube", -2, 0, 0), place(win, "cube", -2.5, 0, .5)
    win.doc.select("scene", [])
    win.scene_page.use("select")
    p = [screen(win, at(win, i)) for i in (a, b)]
    lo = QPointF(min(q.x() for q in p) - 30, min(q.y() for q in p) - 30)
    hi = QPointF(max(q.x() for q in p) + 30, max(q.y() for q in p) + 30)
    drag(win.viewport, lo, hi)
    assert {a, b} <= set(win.doc.selection["scene"]) and pony(win) not in win.doc.selection["scene"]


# --- ручки --------------------------------------------------------------------------
@pytest.mark.parametrize("axis", "xyz")
def test_move_along_axis_is_one_undo(win, axis):
    i = pony(win)
    win.doc.select("scene", [i])
    a, b = grab(win, "move", axis).lines[0]
    before, count = at(win, i), win.doc.undo.count()
    mid = (a + b) / 2
    drag(win.viewport, mid, mid + (b - a))
    d = at(win, i) - before
    n = "xyz".index(axis)
    assert d[n] > .3 and all(abs(d[k]) < 1e-3 for k in range(3) if k != n)
    assert win.doc.undo.count() == count + 1
    win.doc.undo.undo()
    assert (at(win, i) - before).length() < 1e-5


def test_move_snaps_to_grid(win):
    i = place(win, "cube", 0, 0, 0)
    win.scene_page.snap_box.setChecked(True)
    a, b = grab(win, "move", "x").lines[0]
    drag(win.viewport, (a + b) / 2, (a + b) / 2 + (b - a) * .8)
    x = transform(win, i)["Position"][0]
    assert x >= .5 and x % .5 == 0


def test_child_of_rotated_parent_moves_along_world_axis(win):
    parent = place(win, "empty", 0, 0, 0)
    win.doc.patch("x", "scene", parent, ["components", "Transform", "Rotation"], [0, 90, 0])
    child = place(win, "cube", 1, 0, 0, parent=parent)
    old = at(win, child)
    assert abs(old.z() + 1) < 1e-4
    a, b = grab(win, "move", "x").lines[0]
    drag(win.viewport, (a + b) / 2, (a + b) / 2 + (b - a))
    assert at(win, child).x() > old.x() + .2 and abs(at(win, child).z() - old.z()) < 1e-3


@pytest.mark.parametrize("axis", "xyz")
@pytest.mark.parametrize("yaw", [35, 215])
def test_rotation_follows_mouse(win, axis, yaw):
    """Точка кольца, за которую взялись, едет за курсором — с любой стороны объекта."""
    win.viewport.camera.yaw = yaw
    i = place(win, "cube", 0, 1, 0)
    ring = grab(win, "rotate", axis).lines
    start, end = ring[5][0], ring[9][0]
    drag(win.viewport, start, end)
    from PyQt6.QtGui import QQuaternion
    q = QQuaternion.fromEulerAngles(QVector3D(*transform(win, i)["Rotation"]))
    vec, angle = q.getAxisAndAngle()
    n = "xyz".index(axis)
    assert vec[n] * angle > 5, (vec, angle)     # кольцо идёт в положительную сторону оси


def test_scale_one_side_and_whole(win):
    i = place(win, "cube", 0, 0, 0)
    a, b = grab(win, "scale", "x").lines[0]
    drag(win.viewport, (a + b) / 2, (a + b) / 2 + (b - a) * .5)
    s = transform(win, i)["Scale"]
    assert s[0] > 1.2 and s[1:] == [1, 1]
    win.doc.undo.undo()
    a, b = grab(win, "scale", "all").lines[0]
    drag(win.viewport, (a + b) / 2, (a + b) / 2 + (b - a) * .5)
    s = transform(win, i)["Scale"]
    assert s[0] > 1.2 and s[0] == s[1] == s[2]


# --- по земле -------------------------------------------------------------------------
def test_zone_tool_draws_darkness(win):
    win.scene_page.use("zone")
    win.viewport.tool.values["Mode"] = "Darkness"
    a, b = QVector3D(-2, 0, -1), QVector3D(2, 0, 2)
    drag(win.viewport, screen(win, a), screen(win, b))
    zone = win.doc.data["scene"][win.doc.selection["scene"][0]]["components"]
    assert zone["LightZone"]["Mode"] == "Darkness"
    assert zone["LightZone"]["Size"] == pytest.approx([4, 4, 3], abs=.1)
    assert zone["Transform"]["Position"] == pytest.approx([0, 2, .5], abs=.1)
    count = win.doc.undo.count()
    QTest.mouseClick(win.viewport, LEFT, pos=QPoint(400, 300))      # просто щелчок зону не создаёт
    assert win.doc.undo.count() == count


def test_brush_fills_folder_with_one_undo(win):
    tree = place(win, "tree", 0, .5, 0)
    n, count = len(win.doc.data["scene"]), win.doc.undo.count()
    win.scene_page.use("brush")
    drag(win.viewport, screen(win, QVector3D(-2, 0, 0)), screen(win, QVector3D(3, 0, 0)))
    scene = win.doc.data["scene"]
    folder = next(i for i, e in scene.items() if e["folder"])
    trees = [i for i, e in scene.items() if e["parent"] == folder]
    assert len(trees) > 5 and win.doc.undo.count() == count + 1
    points = [at(win, i) for i in trees]
    flat = [QVector3D(p.x(), 0, p.z()) for p in points]
    assert min((a - b).length() for k, a in enumerate(flat) for b in flat[:k]) > 1.49
    assert all(abs(p.y() - tf.half_height(scene, i)) < .02 for p, i in zip(points, trees))
    assert win.doc.selection["scene"] == [tree]
    win.doc.undo.undo()
    assert len(win.doc.data["scene"]) == n


def test_switching_tool_mid_stroke_keeps_undo_working(win):
    place(win, "tree", 0, .5, 0)
    win.scene_page.use("brush")
    QTest.mousePress(win.viewport, LEFT, pos=screen(win, QVector3D(2, 0, 0)).toPoint())
    win.scene_page.use("move")
    QTest.mouseRelease(win.viewport, LEFT, pos=QPoint(10, 10))
    assert win.doc.undo.canUndo()
    n = len(win.doc.data["scene"])
    win.doc.undo.undo()
    assert len(win.doc.data["scene"]) < n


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
    win.hierarchy.search.setFocus()
    QTest.keyClicks(win.hierarchy.search, "wr")
    assert win.hierarchy.search.text() == "wr" and win.viewport.tool.name == "rotate"
    win.hierarchy.search.clear()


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
    a, b = place(win, "cube", 1, 0, 0), place(win, "cube", 2, 0, 0)
    win.doc.select("scene", [a, b])
    count = win.doc.undo.count()
    win.run_in_scene(key("folder.new"))
    folder = win.doc.selection["scene"][0]
    scene = win.doc.data["scene"]
    assert scene[folder]["folder"] and scene[a]["parent"] == scene[b]["parent"] == folder
    assert scene[folder]["components"] == {} and at(win, a).x() == 1 and win.doc.undo.count() == count + 1
    QApplication.processEvents()
    win.viewport.grab()
    # двигаем папку — едет содержимое
    h = grab(win, "move", "y").lines[0]
    drag(win.viewport, (h[0] + h[1]) / 2, (h[0] + h[1]) / 2 + (h[1] - h[0]))
    assert at(win, a).y() > .2 and abs(at(win, a).y() - at(win, b).y()) < 1e-4
    win.run_in_scene(key("folder.ungroup"))
    assert folder not in win.doc.data["scene"] and win.doc.data["scene"][a]["parent"] is None
    win.doc.undo.undo()
    assert win.doc.data["scene"][a]["parent"] == folder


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
    a, b = win.files.new_folder(tmp_path), win.files.new_folder(tmp_path)
    assert a.is_dir() and b.is_dir() and a != b


def test_reparent_keeps_place_in_world(win):
    parent = place(win, "empty", 5, 1, 2)
    win.doc.patch("x", "scene", parent, ["components", "Transform", "Rotation"], [0, 40, 0])
    win.doc.patch("x", "scene", parent, ["components", "Transform", "Scale"], [2, 2, 2])
    cube = place(win, "cube", 1, 2, 3)
    old = tf.world_matrix(win.doc.data["scene"], cube)
    so.reparent(win.doc, [cube], parent)
    new = tf.world_matrix(win.doc.data["scene"], cube)
    assert win.doc.data["scene"][cube]["parent"] == parent
    assert all(abs(x - y) < 1e-3 for x, y in zip(old.data(), new.data()))


# --- команды ----------------------------------------------------------------------------
def test_align_distribute_drop(win):
    ids = [place(win, "cube", x, 3, x) for x in (0, 1, 8)]
    so.distribute(win.doc, ids, "x")
    assert [at(win, i).x() for i in ids] == [0, 4, 8]
    win.doc.select("scene", ids)
    so.align(win.doc, ids, "z")
    assert [at(win, i).z() for i in ids] == [8, 8, 8]
    so.drop_to_ground(win.doc, ids)
    assert [at(win, i).y() for i in ids] == [.5, .5, .5]


def test_copy_paste_cut(win):
    parent = place(win, "empty", 0, 0, 0)
    place(win, "cube", 1, 0, 0, parent=parent)
    win.doc.select("scene", [parent])
    n = len(win.doc.data["scene"])
    win.run_in_scene(key("edit.copy"))
    win.run_in_scene(key("edit.paste"))
    assert len(win.doc.data["scene"]) == n + 2
    new = win.doc.selection["scene"][0]
    assert new != parent and sum(e["parent"] == new for e in win.doc.data["scene"].values()) == 1
    win.run_in_scene(key("edit.cut"))
    assert len(win.doc.data["scene"]) == n
    for junk in ("", "привет", "[]", '{"pg-engine":"scene"}', '{"pg-engine":"scene","items":{"a":{}},"ids":["a"]}'):
        QGuiApplication.clipboard().setText(junk)
        win.run_in_scene(key("edit.paste"))
    assert len(win.doc.data["scene"]) == n


def test_search_shows_parents(win):
    folder = so.create_folder(win.doc, "Лес")
    tree = place(win, "tree", 0, 0, 0, parent=folder)
    win.hierarchy.search.setText("TREE")
    hidden = {i: item.isHidden() for i, item in win.hierarchy.items.items()}
    assert not hidden[tree] and not hidden[folder] and hidden[pony(win)]
    win.hierarchy.search.clear()
    assert not any(item.isHidden() for item in win.hierarchy.items.values())


def test_ui_pin_and_restack(win):
    win.tabs.setCurrentIndex(2)
    view = win.tabs.currentWidget().view
    a, b = view.add("Panel"), view.add("Button")
    win.doc.select("ui", [a])
    win.run(key("ui.pin_right"))
    win.run(key("ui.pin_bottom"))
    item = view.items_by_id[a]
    assert (item.x() + item.rect.width(), item.y() + item.rect.height()) == view.screen_size
    win.run(key("ui.front"))
    assert [i for i, _ in win.doc.ordered("ui")] == [b, a]
    win.run(key("arrange.drop"))        # команда сцены на вкладке интерфейса молчит
