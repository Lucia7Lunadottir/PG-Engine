"""Её 12.12: «у полей TextField нет многострочности — у компонента Text и узла Log»."""
import json

from PyQt6.QtCore import Qt
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from pg_editor.engine.logic_compiler import LogicCompiler
from pg_editor.widgets.text_box import TextBox
from test_logic import node
from test_prefabs import project  # noqa: F401
from helpers import editors


def _type_lines(editor):
    """Набрать две строки, как она: Enter — новая строка, Ctrl+Enter — готово."""
    box = editor.box
    assert isinstance(box, TextBox)
    box.setFocus()
    box.clear()
    QTest.keyClicks(box, "First")       # латиницей: QTest.keyClicks падает на кириллице
    QTest.keyClick(box, Qt.Key.Key_Return)
    QTest.keyClicks(box, "Second")
    tall = box.height()
    QTest.keyClick(box, Qt.Key.Key_Return, Qt.KeyboardModifier.ControlModifier)
    QApplication.processEvents()
    return tall


def test_text_component_takes_several_lines(win):
    item = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if "Transform" in entity["components"])
    win.doc.select("scene", [item])
    win.inspector.add_component("Text")
    editor = next(field_editor for path, field_editor in editors(win) if path[-2:] == ("Text", "Value"))
    one = editor.box.height()
    _type_lines(editor)
    assert win.doc.data["scene"][item]["components"]["Text"]["Value"] == "First\nSecond"
    assert editor.box.height() >= one                                         # две строки видны целиком
    name = next(field_editor for path, field_editor in editors(win) if path[-1] == "Placeholder" or path[-1] == "Font")
    assert not isinstance(getattr(name, "box", None), TextBox)               # имена и файлы — в одну строку


def test_log_node_text_takes_several_lines_and_compiles(project, tmp_path):     # noqa: F811
    win, page = project, project.links.logic.page
    (tmp_path / "Say.pglogic").write_text(json.dumps({"format": 1, "nodes": {"l": node("Log", Text="Привет")}}))
    win.links.logic.actions.open(tmp_path / "Say.pglogic")
    items = win.doc.data["logic"]
    log = next(item_key for item_key, item in items.items() if item.get("type") == "Log")
    win.tabs.setCurrentWidget(page.editor.host)
    win.doc.select("logic", [log])
    win.inspector.show_section("logic")
    editor = next(field_editor for path, field_editor in editors(win) if path[-1] == "Text")
    _type_lines(editor)
    assert items[log]["values"]["Text"] == "First\nSecond"
    graph = {"s": node("OnStart"), "l": node("Log", Text="Первая\nВторая"), "1": {"type": "link", "from": ["s", "Do"], "to": ["l", "Do"]}}
    assert 'global::PG.Logic.ActionsNodes.Log("Первая\\nВторая");' in LogicCompiler(graph, "Say").code()
