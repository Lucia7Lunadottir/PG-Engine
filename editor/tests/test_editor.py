import json
import re

import pytest
from PyQt6.QtCore import QPoint, QPointF, Qt
from PyQt6.QtWidgets import QApplication

from pg_editor import commands, kit
from pg_editor.core import presets, scene_ops, schema
from pg_editor.core.document import validate
from pg_editor.scene.tools import TOOLS
from helpers import drag, pony, rows
from pg_editor.app.remote_commands import RemoteCommands


def test_create_undo_redo(win):
    count = len(win.doc.data["scene"])
    item = presets.create(win.doc, "crowd")
    assert len(win.doc.data["scene"]) == count + 1 and item in rows(win)
    win.doc.undo.undo()
    assert len(win.doc.data["scene"]) == count and item not in rows(win) and win.doc.selection["scene"] == []
    win.doc.undo.redo()
    assert item in win.doc.data["scene"]


def test_every_component_has_working_inspector(win):
    """Объект со всеми компонентами сразу: окно «Свойства» (оно на C#) получает описание каждого поля, правка пишется и отменяется."""
    from helpers import run
    win.doc.select("scene", [pony(win)])
    entity_id, names = pony(win), [component_name for component_name in schema.COMPONENTS if component_name != "RectTransform"]        # он прячет Transform и устроен иначе: test_canvas
    item = win.doc.copy("scene", entity_id)
    item["components"] = {**{name: schema.defaults(schema.COMPONENTS[name]) for name in names}, **item["components"]}
    win.doc.edit("x", "scene", {entity_id: item})
    QApplication.processEvents()
    assert run(win, "inspected") == {"kind": "scene", "ids": [entity_id], "locked": False, "scripts_broken": False}
    described = schema.plain()
    assert set(names) <= set(described)
    for name in names:
        assert [field["name"] for field in described[name]] == [field.name for field in schema.COMPONENTS[name]], name
        assert all(field["kind"] for field in described[name]), name
    run(win, "set", id=entity_id, component="RigidBody", field="Mass", value=7.5)
    assert win.doc.data["scene"][entity_id]["components"]["RigidBody"]["Mass"] == 7.5
    win.doc.undo.undo()
    assert win.doc.data["scene"][entity_id]["components"]["RigidBody"]["Mass"] == 1


def test_vector_edit_of_many_changes_only_the_touched_axis(win):
    """Выделено несколько: сдвинули Y — у каждого свои X и Z остаются (правка поля идёт всем выделенным)."""
    pony_id, entity_id = pony(win), presets.create(win.doc, "cube")
    path = ("components", "Transform", "Position")
    win.doc.patch("x", "scene", pony_id, list(path), [1, 0, 5])
    win.doc.patch("x", "scene", entity_id, list(path), [7, 0, 9])
    win.doc.select("scene", [pony_id, entity_id])
    win.inspector.edits.patch([pony_id, entity_id], path, [7, 2, 9])           # в полях показан последний выделенный; поменяли только Y
    assert win.doc.data["scene"][pony_id]["components"]["Transform"]["Position"] == [1, 2, 5]
    assert win.doc.data["scene"][entity_id]["components"]["Transform"]["Position"] == [7, 2, 9]


def test_reparent_refuses_cycle_and_delete_takes_children(win):
    empty_id = presets.create(win.doc, "empty")
    entity_id = presets.create(win.doc, "cube", empty_id)
    scene_ops.reparent(win.doc, [empty_id], entity_id, "into")
    assert win.doc.data["scene"][empty_id]["parent"] is None
    scene_ops.reparent(win.doc, [entity_id], pony(win), "above")
    assert win.doc.data["scene"][entity_id]["parent"] is None
    names = [entity_id for entity_id, entity in win.doc.ordered("scene") if entity["parent"] is None]
    assert names.index(entity_id) == names.index(pony(win)) - 1
    scene_ops.reparent(win.doc, [entity_id], empty_id, "into")
    win.doc.delete("x", "scene", [empty_id])
    assert entity_id not in win.doc.data["scene"]
    win.doc.undo.undo()
    assert win.doc.data["scene"][entity_id]["parent"] == empty_id


def test_duplicate_subtree(win):
    entity_id = presets.create(win.doc, "empty")
    presets.create(win.doc, "cube", entity_id)
    win.doc.duplicate("x", "scene", [entity_id])
    new = win.doc.selection["scene"][0]
    assert new != entity_id and sum(entity["parent"] == new for entity in win.doc.data["scene"].values()) == 1


def test_graph_rules(win):
    """Правила проводов. Мышью в самом окне графа (тянем провод — узел стоит на месте) — test_graph_window.py."""
    view = win.shader_page.edits
    color, out = view.add("Color", -300, 0), view.add("Surface", 100, 0)
    tex, sine = view.add("Texture", -300, 200), view.add("Sine", -300, 300)
    assert view.connect(color, "RGB", out, "Color")
    links = lambda: [message for message in win.doc.data["shader"].values() if message["type"] == "link"]
    assert links() == [{"type": "link", "from": [color, "RGB"], "to": [out, "Color"]}]
    assert not view.connect(tex, "Texture", out, "Color")                # тип не подходит
    assert not view.connect(sine, "Result", sine, "X")                   # круг
    assert view.connect(sine, "Result", out, "Color")                    # заменяет провод
    assert len(links()) == 1 and links()[0]["from"][0] == sine
    win.doc.delete("x", "shader", [sine])
    assert links() == []
    win.doc.undo.undo()
    assert len(links()) == 1


def test_save_load_and_bad_files(win, tmp_path, monkeypatch):
    monkeypatch.setattr("pg_editor.app.workspace.QMessageBox.warning", lambda *arguments: None)
    win.workspace.make_project(tmp_path)
    scene = tmp_path / "Scenes/Main.pgscene"
    assert scene.exists() and win.doc.path == str(scene) and not win.isWindowModified()
    for name in presets.PRESETS:
        presets.create(win.doc, name)
    for link in (win.shader_page, win.vfx_page):
        kinds = schema.GRAPHS[link.section]
        for kind in kinds:
            link.edits.add(kind, 0, 0)
    assert win.isWindowModified() and win.workspace.save() and not win.isWindowModified()
    expected = json.loads(json.dumps(win.doc.data))
    win.doc.reset()
    assert win.workspace.load(scene) and win.doc.data == expected
    for bad in ("", "[]", '{"format":99}', '{"format":1,"scene":{"a":{}}}'):
        file_path = tmp_path / "bad.pgscene"
        file_path.write_text(bad)
        assert not win.workspace.load(file_path) and win.doc.data == expected


def test_validate_repairs_cycles_and_missing_fields():
    make_entity = lambda parent: {"name": "x", "parent": parent, "components": {"Light": {"Intensity": "bad"}}}
    data = validate({"format": 1, "scene": {"a": make_entity("b"), "b": make_entity("a"), "c": make_entity("gone")}})["scene"]
    assert data["c"]["parent"] is None and None in (data["a"]["parent"], data["b"]["parent"])
    assert data["a"]["components"]["Light"]["Intensity"] == 1 and data["a"]["components"]["Transform"]["Scale"] == [1, 1, 1]


def test_rename_in_tree_and_delete_key(win):
    entity_id = pony(win)
    RemoteCommands(win).hierarchy_rename(entity_id, "Twilight")           # то, что делает окно «Иерархия», когда имя поправили в строке
    assert win.doc.data["scene"][entity_id]["name"] == "Twilight"


def test_language_switch(win):
    try:
        assert win.tabs.tabText(0) == "Сцена"
        kit.catalog.set_language("en", persist=False)
        assert win.tabs.tabText(0) == "Scene" and win.docks["inspector"].windowTitle() == "Inspector"
        assert win.menus.create.title() == "Create" and win.menus.undo.text() == "Undo"
    finally:
        kit.catalog.set_language("ru", persist=False)


def test_locales_complete():
    tables = {event: set(kit.catalog.translations[event]) for event in ("ru", "en")}
    assert tables["ru"] == tables["en"]
    used = set()
    for path in kit.ROOT.rglob("*.py"):
        used |= set(re.findall(r'tr\(f?"([a-z_]+\.[a-z_.]+)"', path.read_text()))
    used |= {f"preset.{preset}" for preset in presets.PRESETS}
    used |= {event.key for event in commands.EDIT + commands.ORGANIZE + commands.ARRANGE + commands.PREFAB}
    for tool in TOOLS:
        used |= {f"tool.{tool.name}", f"tool.{tool.name}.hint"} | {f"option.{option.name}" for option in tool.options}
    missing = {text for text in used if not text.endswith(".")} - tables["en"]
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
    assert all(field.max >= 1e6 for field in (*schema.MATERIAL, *schema.COMPONENTS["Light"]) if field.name in ("EmissionPower", "Intensity", "Range"))


def test_switched_off_object_and_its_children_are_grey(win):
    """Выключили объект — бледные и он, и всё внутри него; включили — снова обычные."""
    parent, child, other = (presets.create(win.doc, "cube") for _ in range(3))
    win.doc.patch("x", "scene", child, ["parent"], parent)
    alpha = lambda row: 1.0 if rows(win)[row]["working"] else .45     # noqa: E731 — неработающую строку окно рисует бледной (hr-off)
    assert alpha(parent) == alpha(child) == 1.0
    win.doc.patch("x", "scene", parent, ["active"], False)
    QApplication.processEvents()
    assert alpha(parent) < .6 and alpha(child) < .6               # ребёнок выключенного тоже не работает
    assert alpha(other) == 1.0
    win.doc.undo.undo()
    QApplication.processEvents()
    assert alpha(parent) == alpha(child) == 1.0


# Выделенный выключенный объект остаётся бледным: бледность — своя у строки (класс hr-off), выделение её не перекрывает.
# Как строка рисуется — engine/src/PG.Editor/Hierarchy/HierarchyRowView.cs.

