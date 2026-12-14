"""Её 12.12: «у полей TextField нет многострочности — у компонента Text и узла Log»."""
import json

from PyQt6.QtCore import Qt
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from pg_editor.core.logic_code import LogicCompiler, literal
from pg_editor.widgets.text_box import TextBox
from test_logic import node
from test_prefabs import project  # noqa: F401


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
    item = next(i for i, e in win.doc.data["scene"].items() if "Transform" in e["components"])
    win.doc.select("scene", [item])
    win.inspector.add_component("Text")
    editor = next(e for p, e in win.inspector.editors if p[-2:] == ("Text", "Value"))
    one = editor.box.height()
    _type_lines(editor)
    assert win.doc.data["scene"][item]["components"]["Text"]["Value"] == "First\nSecond"
    assert editor.box.height() >= one                                         # две строки видны целиком
    name = next(e for p, e in win.inspector.editors if p[-1] == "Placeholder" or p[-1] == "Font")
    assert not isinstance(getattr(name, "box", None), TextBox)               # имена и файлы — в одну строку


def test_log_node_text_takes_several_lines_and_compiles(project, tmp_path):     # noqa: F811
    win, page = project, project.links.logic.page
    (tmp_path / "Say.pglogic").write_text(json.dumps({"format": 1, "nodes": {"l": node("Log", Text="Привет")}}))
    win.links.logic.actions.open(tmp_path / "Say.pglogic")
    items = win.doc.data["logic"]
    log = next(i for i, v in items.items() if v.get("type") == "Log")
    win.tabs.setCurrentWidget(page)
    win.doc.select("logic", [log])
    win.inspector.show_section("logic")
    editor = next(e for p, e in win.inspector.editors if p[-1] == "Text")
    _type_lines(editor)
    assert items[log]["values"]["Text"] == "First\nSecond"
    assert literal("str", "Первая\nВторая") == '"Первая\\nВторая"'          # в C# — \n, а не перенос внутри кавычек
    graph = {"s": node("OnStart"), "l": node("Log", Text="Первая\nВторая"), "1": {"type": "link", "from": ["s", "Do"], "to": ["l", "Do"]}}
    assert 'global::PG.Logic.ActionsNodes.Log("Первая\\nВторая");' in LogicCompiler(graph, "Say").code()
