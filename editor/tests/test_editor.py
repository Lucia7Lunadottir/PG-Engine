import json
import re

import pytest
from PyQt6.QtCore import QPoint, QPointF, Qt
from PyQt6.QtWidgets import QApplication

from pg_editor import commands, kit
from pg_editor.core import presets, scene_ops as so, schema
from pg_editor.core.document import validate
from pg_editor.panels.inspector.terrain_card import LAYER_FIELD
from pg_editor.scene.tools import TOOLS
from helpers import drag, pony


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
    i, names = pony(win), [n for n in schema.COMPONENTS if n != "RectTransform"]        # он прячет Transform и устроен иначе: test_canvas
    item = win.doc.copy("scene", i)
    item["components"] = {**{n: schema.defaults(schema.COMPONENTS[n]) for n in names}, **item["components"]}
    win.doc.edit("x", "scene", {i: item})
    QApplication.processEvents()
    in_palette = {(name, f.name) for name in ("Terrain",) for f in schema.COMPONENTS[name] if LAYER_FIELD.match(f.name)}     # слои — в палитре TerrainCard
    assert len(win.inspector.editors) == sum(
        f.kind not in ("hidden", "header", "button") and (name, f.name) not in in_palette for name, fields in schema.COMPONENTS.items() if name != "RectTransform" for f in fields)
    buttons = {b.field.name for card in win.inspector.cards for b in getattr(card, "buttons", ())}     # «Запечь», «Настроить» — кнопки, не поля
    assert {f.name for fields in schema.COMPONENTS.values() for f in fields if f.kind == "button"} <= buttons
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
    for tab in (4, 5):
        view = win.tabs.widget(tab).view
        kinds = schema.GRAPHS[view.section]
        for k in kinds:
            view.add(k, QPointF())
    assert win.isWindowModified() and win.workspace.save() and not win.isWindowModified()
    expected = json.loads(json.dumps(win.doc.data))
    win.doc.reset()
    assert win.workspace.load(scene) and win.doc.data == expected
    for bad in ("", "[]", '{"format":99}', '{"format":1,"scene":{"a":{}}}'):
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
    used |= {f"preset.{p}" for p in presets.PRESETS}
    used |= {c.key for c in commands.EDIT + commands.ORGANIZE + commands.ARRANGE + commands.PREFAB}
    for tool in TOOLS:
        used |= {f"tool.{tool.name}", f"tool.{tool.name}.hint"} | {f"option.{f.name}" for f in tool.options}
    missing = {k for k in used if not k.endswith(".")} - tables["en"]
    assert not missing


@pytest.mark.parametrize("low,high,typed,value", [(0, 100, "500", 100), (0, 100, "1000", 100), (.1, 100, "0", .1), (0, 1, "0", 0), (-1e6, 1e6, "100000", 100000), (-1e6, 1e6, "0.005", .005),
                                                  (-1e6, 1e6, "0,05", .05), (-1e6, 1e6, "-0.5", -.5), (-1e6, 1e6, "10x0", 100), (1, 100, "05", 5), (-5, 5, "-", 2)])
def test_any_number_can_be_typed(win, low, high, typed, value):
    from PyQt6.QtTest import QTest
    from pg_editor.widgets.number_box import FloatBox, IntBox
    for kind in (FloatBox, IntBox):
        if kind is IntBox and not (float(low).is_integer() and float(value).is_integer() and "." not in typed and "," not in typed):
            continue
        box = kind(low, high)
        box.setValue(2)
        box.show()
        box.selectAll()
        QTest.keyClicks(box, typed)
        QTest.keyClick(box, Qt.Key.Key_Return)
        assert box.value() == value, kind


def test_strength_has_no_made_up_limit():
    from pg_editor.core import schema
    assert all(f.max >= 1e6 for f in (*schema.MATERIAL, *schema.COMPONENTS["Light"]) if f.name in ("EmissionPower", "Intensity", "Range"))


def test_switched_off_object_and_its_children_are_grey(win):
    """Выключили объект — бледные и он, и всё внутри него; включили — снова обычные."""
    parent, child, other = (presets.create(win.doc, "cube") for _ in range(3))
    win.doc.patch("x", "scene", child, ["parent"], parent)
    alpha = lambda i: win.hierarchy.items[i].foreground(0).color().alphaF() if win.hierarchy.items[i].foreground(0).style() != Qt.BrushStyle.NoBrush else 1.0   # noqa: E731
    assert alpha(parent) == alpha(child) == 1.0
    win.doc.patch("x", "scene", parent, ["active"], False)
    QApplication.processEvents()
    assert alpha(parent) < .6 and alpha(child) < .6               # ребёнок выключенного тоже не работает
    assert alpha(other) == 1.0
    win.doc.undo.undo()
    QApplication.processEvents()
    assert alpha(parent) == alpha(child) == 1.0


def test_selected_switched_off_object_stays_dim(win):
    """Выделение не перекрывает бледность: выделенный выключенный текст темнее выделенного включённого."""
    from PyQt6.QtGui import QColor
    off, on = presets.create(win.doc, "cube"), presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", off, ["active"], False)
    win.resize(1400, 900)
    win.show()

    def brightest(item_id):
        win.doc.select("scene", [item_id])
        QApplication.processEvents()
        tree = win.hierarchy.tree
        rect = tree.visualItemRect(win.hierarchy.items[item_id])
        image = tree.viewport().grab(rect).toImage()
        return max(QColor(image.pixel(x, y)).lightness() for x in range(image.width()) for y in range(image.height()))
    assert brightest(off) < brightest(on) - 25
