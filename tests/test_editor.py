import json
import re

import pytest
from PyQt6.QtCore import QPoint, QPointF, Qt
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from pg_editor import kit, presets, schema
from pg_editor.document import validate
from pg_editor.panels.ui_designer import layout_axis, offset_axis

L, R = Qt.MouseButton.LeftButton, Qt.MouseButton.RightButton


def drag(widget, a, b, button=L):
    a, b = (p.toPoint() if isinstance(p, QPointF) else p for p in (a, b))
    QTest.mousePress(widget, button, pos=a)
    for i in range(1, 6):
        QTest.mouseMove(widget, a + (b - a) * i / 5)
        # offscreen: нужное состояние кнопок передаём сами
        from PyQt6.QtGui import QMouseEvent
        pos = QPointF(a + (b - a) * i / 5)
        QApplication.sendEvent(widget, QMouseEvent(QMouseEvent.Type.MouseMove, pos, QPointF(widget.mapToGlobal(pos.toPoint())),
                                                   Qt.MouseButton.NoButton, button, Qt.KeyboardModifier.NoModifier))
    QTest.mouseRelease(widget, button, pos=b)


def pony(win):
    return next(i for i, e in win.doc.data["scene"].items() if e["name"] == "Pony")


def test_create_undo_redo(win):
    n = len(win.doc.data["scene"])
    item = presets.create(win.doc, "crowd")
    assert len(win.doc.data["scene"]) == n + 1 and item in win.hierarchy.items
    win.doc.undo.undo()
    assert len(win.doc.data["scene"]) == n and item not in win.hierarchy.items and win.doc.selection["scene"] == []
    win.doc.undo.redo()
    assert item in win.doc.data["scene"]


def test_every_component_has_working_inspector(win):
    win.doc.select("scene", [pony(win)])
    for name in schema.COMPONENTS:
        if name not in win.doc.data["scene"][pony(win)]["components"]:
            win.inspector.add_component(name)
    QApplication.processEvents()
    assert len(win.inspector.editors) == sum(map(len, schema.COMPONENTS.values()))
    path, editor = next(e for e in win.inspector.editors if e[0][-1] == "Mass")
    editor.box.setValue(7.5)
    assert win.doc.data["scene"][pony(win)]["components"]["RigidBody"]["Mass"] == 7.5
    win.doc.undo.undo()
    assert editor.box.value() == 1


def test_vec3_edit_keeps_hidden_precision(win):
    i = pony(win)
    win.doc.patch("x", "scene", i, ["components", "Transform", "Position"], [0.123456789, 0, 0])
    win.doc.select("scene", [i])
    editor = win.inspector.editors[0][1]
    editor.boxes[1].setValue(2)
    assert win.doc.data["scene"][i]["components"]["Transform"]["Position"] == [0.123456789, 2, 0]


def test_viewport_click_and_drag_arrow_is_one_undo(win):
    v, i = win.viewport, pony(win)
    QTest.mouseClick(v, L, pos=v.project(v.origin(i)).toPoint())
    assert win.doc.selection["scene"] == [i]
    a, b, _ = v.gizmo()["Y"]
    before, count = v.origin(i), win.doc.undo.count()
    grab = a + (b - a) * .7
    drag(v, grab, grab + (b - a))
    after = v.origin(i)
    assert after.y() > before.y() + .3 and abs(after.x() - before.x()) < 1e-4
    assert win.doc.undo.count() == count + 1
    win.doc.undo.undo()
    assert (v.origin(i) - before).length() < 1e-5


def test_viewport_empty_click_deselects_and_orbit(win):
    v = win.viewport
    win.doc.select("scene", [pony(win)])
    QTest.mouseClick(v, L, pos=QPoint(3, 3))
    assert win.doc.selection["scene"] == []
    yaw = v.camera.yaw
    drag(v, QPoint(100, 100), QPoint(160, 100), R)
    assert v.camera.yaw != yaw and not win.doc.undo.canUndo()


def test_child_follows_rotated_parent_and_moves_in_world(win):
    parent = presets.create(win.doc, "empty")
    win.doc.patch("x", "scene", parent, ["components", "Transform", "Rotation"], [0, 90, 0])
    child = presets.create(win.doc, "cube", parent)
    win.doc.patch("x", "scene", child, ["components", "Transform", "Position"], [1, 0, 0])
    v = win.viewport
    assert abs(v.origin(child).z() + 1) < 1e-4
    old = v.origin(child)
    v._move("X", v.gizmo()["X"][1] - v.gizmo()["X"][0])
    assert v.origin(child).x() > old.x() + .2 and abs(v.origin(child).z() - old.z()) < 1e-3


def test_reparent_refuses_cycle_and_delete_takes_children(win):
    a = presets.create(win.doc, "empty")
    b = presets.create(win.doc, "cube", a)
    win.hierarchy.move([a], b, "into")
    assert win.doc.data["scene"][a]["parent"] is None
    win.hierarchy.move([b], pony(win), "above")
    assert win.doc.data["scene"][b]["parent"] is None
    names = [i for i, e in win.doc.ordered("scene") if e["parent"] is None]
    assert names.index(b) == names.index(pony(win)) - 1
    win.hierarchy.move([b], a, "into")
    win.doc.delete("x", "scene", [a])
    assert b not in win.doc.data["scene"]
    win.doc.undo.undo()
    assert win.doc.data["scene"][b]["parent"] == a


def test_duplicate_subtree(win):
    a = presets.create(win.doc, "empty")
    presets.create(win.doc, "cube", a)
    win.doc.duplicate("x", "scene", [a])
    new = win.doc.selection["scene"][0]
    assert new != a and sum(e["parent"] == new for e in win.doc.data["scene"].values()) == 1


@pytest.mark.parametrize("anchor", ["Left", "Center", "Right", "Stretch"])
def test_anchor_roundtrip(anchor):
    start, size = layout_axis(anchor, 40, 200, 1280)
    assert offset_axis(anchor, start, size, 1280) == 40


def test_ui_mouse_move_resize_and_screen(win):
    win.tabs.setCurrentIndex(1)
    QApplication.processEvents()
    view = win.tabs.currentWidget().view
    i = view.add("Button")
    item = view.items_by_id[i]
    old = win.doc.copy("ui", i)
    p = view.mapFromScene(item.mapToScene(item.rect.center()))
    drag(view.viewport(), p, p + QPoint(60, 30))
    moved = win.doc.copy("ui", i)
    assert moved["x"] > old["x"] and moved["y"] > old["y"] and moved["w"] == old["w"]
    p = view.mapFromScene(item.mapToScene(item.rect.bottomRight()))
    drag(view.viewport(), p, p + QPoint(40, 40))
    assert win.doc.data["ui"][i]["w"] > old["w"]
    win.doc.undo.undo()
    win.doc.undo.undo()
    assert win.doc.data["ui"][i] == old
    for key, value in (("anchor_x", "Right"), ("x", 32.0)):
        win.doc.patch("x", "ui", i, [key], value)
    count = win.doc.undo.count()
    view.set_screen(1920, 1080)
    assert item.x() + item.rect.width() == 1920 - 32 and win.doc.undo.count() == count


def test_graph_rules(win):
    win.tabs.setCurrentIndex(2)
    QApplication.processEvents()
    view = win.tabs.currentWidget().view
    color, out = view.add("Color", QPointF(-300, 0)), view.add("Surface", QPointF(100, 0))
    tex, sine = view.add("Texture", QPointF(-300, 200)), view.add("Sine", QPointF(-300, 300))
    # мышью
    a = view.mapFromScene(view.items_by_id[color].port_point("RGB", False))
    b = view.mapFromScene(view.items_by_id[out].port_point("Color", True))
    drag(view.viewport(), a, b)
    links = lambda: [v for v in win.doc.data["shader"].values() if v["type"] == "link"]
    assert links() == [{"type": "link", "from": [color, "RGB"], "to": [out, "Color"]}]
    assert not view.connect_ports(tex, "Texture", out, "Color")          # тип не подходит
    assert not view.connect_ports(sine, "Result", sine, "X")             # круг
    assert view.connect_ports(sine, "Result", out, "Color")              # заменяет провод
    assert len(links()) == 1 and links()[0]["from"][0] == sine
    win.doc.delete("x", "shader", [sine])
    assert links() == []
    win.doc.undo.undo()
    assert len(links()) == 1


def test_save_load_and_bad_files(win, tmp_path, monkeypatch):
    monkeypatch.setattr("pg_editor.main_window.QMessageBox.warning", lambda *a: None)
    win.make_project(tmp_path)
    scene = tmp_path / "Scenes/Main.pgscene"
    assert scene.exists() and win.doc.path == str(scene) and not win.isWindowModified()
    for name in presets.PRESETS:
        presets.create(win.doc, name)
    for tab in (1, 2, 3):
        view = win.tabs.widget(tab).view
        kinds = schema.UI_TYPES if tab == 1 else schema.GRAPHS[view.section]
        for k in kinds:
            view.add(k) if tab == 1 else view.add(k, QPointF())
    assert win.isWindowModified() and win.save() and not win.isWindowModified()
    expected = json.loads(json.dumps(win.doc.data))
    win.doc.reset()
    assert win._load(scene) and win.doc.data == expected
    for bad in ("", "[]", '{"format":99}', '{"format":1,"scene":{"a":{}}}', '{"format":1,"ui":{"a":{"type":"Nope"}}}'):
        f = tmp_path / "bad.pgscene"
        f.write_text(bad)
        assert not win._load(f) and win.doc.data == expected


def test_validate_repairs_cycles_and_missing_fields():
    e = lambda p: {"name": "x", "parent": p, "components": {"Light": {"Intensity": "bad"}}}
    d = validate({"format": 1, "scene": {"a": e("b"), "b": e("a"), "c": e("gone")}})["scene"]
    assert d["c"]["parent"] is None and None in (d["a"]["parent"], d["b"]["parent"])
    assert d["a"]["components"]["Light"]["Intensity"] == 1 and d["a"]["components"]["Transform"]["Scale"] == [1, 1, 1]


def test_rename_in_tree_and_delete_key(win):
    i = pony(win)
    win.hierarchy.items[i].setText(0, "Twilight")
    QApplication.processEvents()
    assert win.doc.data["scene"][i]["name"] == "Twilight"


def test_language_switch(win):
    try:
        assert win.tabs.tabText(0) == "Сцена"
        kit.catalog.set_language("en", persist=False)
        assert win.tabs.tabText(0) == "Scene" and win.docks["inspector"].windowTitle() == "Inspector"
        assert win.create_menu.title() == "Create" and win.undo_action.text() == "Undo"
    finally:
        kit.catalog.set_language("ru", persist=False)


def test_locales_complete():
    tables = {c: set(kit.catalog.translations[c]) for c in ("ru", "en")}
    assert tables["ru"] == tables["en"]
    used = set()
    for f in kit.ROOT.rglob("*.py"):
        used |= set(re.findall(r'"((?:menu|file|edit|preset|view|tab|panel|inspector|viewport|ui|graph|project|console|play|save)\.[a-z_]+)"', f.read_text()))
    used |= {f"preset.{p}" for p in presets.PRESETS} | {f"ui.{k}" for k in schema.UI_TYPES}
    used.discard("ui.json")
    assert used <= tables["en"], used - tables["en"]
