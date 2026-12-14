"""Её 12.12: дописала узел в logic_nodes.json (его больше нет — проверка та же для shader_nodes.json) — редактор не запускался, и было непонятно почему."""
from pg_editor.core import data_check
from pg_editor.engine.logic_compiler import LogicCompiler


def test_shipped_data_files_are_fine():
    assert data_check.problems() == []


def test_her_broken_node_is_explained(tmp_path):
    (tmp_path / "shader_nodes.json").write_text('{\n "Exists": {"category": "Objects"},\n  "code": "Tatget.Active;",\n'
                                               '  "fields": {"Scale": {"kind": "bool", "default": true,}}\n}\n')
    (key, values), = data_check.problems(tmp_path)
    assert key == "data_check.json" and values["line"] == 4 and values["hint"] == "data_check.comma"
    (tmp_path / "shader_nodes.json").write_text('{"Exists": {"category": "Objects"}, "code": "Tatget.Active;", "Odd": {"in": {}}}')
    found = data_check.problems(tmp_path)
    assert ("data_check.not_node", {"file": "shader_nodes.json", "name": "code"}) in found
    assert ("data_check.no_category", {"file": "shader_nodes.json", "name": "Odd"}) in found


def test_is_active_node():
    graph = {"u": {"type": "OnUpdate", "x": 0, "y": 0, "values": {}}, "a": {"type": "IsActive", "x": 0, "y": 0, "values": {}},
             "b": {"type": "Branch", "x": 0, "y": 0, "values": {}},
             "1": {"type": "link", "from": ["u", "Do"], "to": ["b", "Do"]}, "2": {"type": "link", "from": ["a", "Result"], "to": ["b", "If"]}}
    c = LogicCompiler(graph, "Watch")
    assert "if (global::PG.Logic.ObjectsNodes.IsActive(self))" in c.code() and not c.problems
