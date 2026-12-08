import json
import re

import pytest
from PyQt6.QtCore import QPoint, QPointF
from PyQt6.QtWidgets import QApplication

from pg_editor import commands, kit
from pg_editor.core import presets, scene_ops as so, schema
from pg_editor.core.document import validate
from pg_editor.scene.tools import TOOLS
from helpers import drag, pony
from pg_editor.core.ui_ops import layout_axis, offset_axis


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
    assert len(win.inspector.editors) == sum(
        f.kind not in ("hidden", "header") for fields in schema.COMPONENTS.values() for f in fields)
    path, editor = next(e for e in win.inspector.editors if list(e[0][-2:]) == ["RigidBody", "Mass"])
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


def test_reparent_refuses_cycle_and_delete_takes_children(win):
    a = presets.create(win.doc, "empty")
    b = presets.create(win.doc, "cube", a)
    so.reparent(win.doc, [a], b, "into")
    assert win.doc.data["scene"][a]["parent"] is None
    so.reparent(win.doc, [b], pony(win), "above")
    assert win.doc.data["scene"][b]["parent"] is None
    names = [i for i, e in win.doc.ordered("scene") if e["parent"] is None]
    assert names.index(b) == names.index(pony(win)) - 1
    so.reparent(win.doc, [b], a, "into")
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
    win.tabs.setCurrentIndex(2)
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
    win.tabs.setCurrentIndex(4)
    QApplication.processEvents()
    view = win.tabs.currentWidget().view
    color, out = view.add("Color", QPointF(-300, 0)), view.add("Surface", QPointF(100, 0))
    tex, sine = view.add("Texture", QPointF(-300, 200)), view.add("Sine", QPointF(-300, 300))
    # мышью
    a = view.mapFromScene(view.items_by_id[color].port_point("RGB", False))
    b = view.mapFromScene(view.items_by_id[out].port_point("Color", True))
    places = {i: n.pos() for i, n in view.nodes().items()}
    drag(view.viewport(), a, b)
    assert {i: n.pos() for i, n in view.nodes().items()} == places       # тянем провод — узел стоит на месте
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
    monkeypatch.setattr("pg_editor.app.workspace.QMessageBox.warning", lambda *a: None)
    win.workspace.make_project(tmp_path)
    scene = tmp_path / "Scenes/Main.pgscene"
    assert scene.exists() and win.doc.path == str(scene) and not win.isWindowModified()
    for name in presets.PRESETS:
        presets.create(win.doc, name)
    for tab in (2, 4, 5):
        view = win.tabs.widget(tab).view
        kinds = schema.UI_TYPES if tab == 2 else schema.GRAPHS[view.section]
        for k in kinds:
            view.add(k) if tab == 2 else view.add(k, QPointF())
    assert win.isWindowModified() and win.workspace.save() and not win.isWindowModified()
    expected = json.loads(json.dumps(win.doc.data))
    win.doc.reset()
    assert win.workspace.load(scene) and win.doc.data == expected
    for bad in ("", "[]", '{"format":99}', '{"format":1,"scene":{"a":{}}}', '{"format":1,"ui":{"a":{"type":"Nope"}}}'):
        f = tmp_path / "bad.pgscene"
        f.write_text(bad)
        assert not win.workspace.load(f) and win.doc.data == expected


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
        assert win.menus.create.title() == "Create" and win.menus.undo.text() == "Undo"
    finally:
        kit.catalog.set_language("ru", persist=False)


def test_locales_complete():
    tables = {c: set(kit.catalog.translations[c]) for c in ("ru", "en")}
    assert tables["ru"] == tables["en"]
    used = set()
    for f in kit.ROOT.rglob("*.py"):
        used |= set(re.findall(r'tr\(f?"([a-z_]+\.[a-z_.]+)"', f.read_text()))
    used |= {f"preset.{p}" for p in presets.PRESETS} | {f"ui.{k}" for k in schema.UI_TYPES}
    used |= {c.key for c in commands.EDIT + commands.ORGANIZE + commands.ARRANGE + commands.UI_ARRANGE + commands.PREFAB}
    for tool in TOOLS:
        used |= {f"tool.{tool.name}", f"tool.{tool.name}.hint"} | {f"option.{f.name}" for f in tool.options}
    missing = {k for k in used if not k.endswith(".")} - tables["en"]
    assert not missing
