"""Вкладка «Логика» (Blueprint, её 10.12): «Создать → Новая логика», граф сохраняется и сам собирается в компонент C#;
после Ctrl+B его вешают на объект — и в игре он работает."""
import json

from pg_editor.core import logic_files
from test_engine import built, wait
from test_play import errors, game, play                         # noqa: F401
from test_prefabs import project  # noqa: F401
from test_tools import place
from test_logic_code import node, wire


def test_new_logic_is_made_opened_and_compiled_on_save(project, tmp_path):     # noqa: F811
    win = project
    win.files.logic_requested.emit(str(tmp_path))
    made = next(tmp_path.glob("*.pglogic"))
    win.links.logic.actions.open(made)
    assert win.tabs.currentWidget() is win.links.logic.page
    assert any(v["type"] == "Turn" for v in win.doc.data["logic"].values())          # заготовка: вращать каждый кадр
    page = win.links.logic.page
    page.variables.add()                                          # «＋ Переменная»: узел с именем, сразу выделен
    assert page.variables.list.count() == 1 and win.doc.selection["logic"]
    win.workspace.save()
    code = logic_files.code_path(tmp_path, made.relative_to(tmp_path).as_posix()).read_text()
    assert "transform.Rotate(new Vector3(0f, 90f, 0f) * time.Delta);" in code and "public float Variable = 2f;" in code


@built
def test_logic_runs_in_game(game, tmp_path):                     # noqa: F811
    win = game
    graph = {"s": node("OnStart"), "u": node("OnUpdate"), "a": node("Log", Text="ЛОГИКА СТАРТ"), "b": node("Branch"),
             "c": node("Compare", Op=">"), "t": node("TotalTime"), "w": node("Variable", Name="Wait", Type="float", Float=.3),
             "l": node("Log", Text="ЛОГИКА ПОРА"),
             "1": wire("s", "Do", "a", "Do"), "2": wire("u", "Do", "b", "Do"), "3": wire("b", "True", "l", "Do"),
             "4": wire("c", "Result", "b", "If"), "5": wire("t", "Value", "c", "A"), "6": wire("w", "Value", "c", "B")}
    (tmp_path / "Timer.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Timer.pglogic")
    page = win.links.logic.page
    page.button.click()                                           # «Собрать»: сохранить, в C#, собрать скрипты
    assert (tmp_path / "Scripts/Logic/Timer.cs").exists()
    wait(lambda: "Timer" in page.status.text(), 90000)
    assert not errors(win), errors(win)
    cube = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [cube])
    win.inspector.show_section("scene")                         # после вкладки «Логика» «Свойства» показывали граф
    win.inspector.add_component("Timer")
    assert win.doc.data["scene"][cube]["components"]["Timer"]["Wait"] == .3        # переменная — поле в «Свойствах»
    play(win)
    wait(lambda: any("ЛОГИКА ПОРА" in x for _l, x in win.lines), 20000)
    heard = [x for _l, x in win.lines]
    assert sum("ЛОГИКА СТАРТ" in x for x in heard) == 1, heard               # при старте — один раз
    assert not errors(win), errors(win)
    win.play.stop()


def test_build_without_file_asks_for_a_name(project, tmp_path, monkeypatch):     # noqa: F811
    """Её 10.12: «не даёт назвать, не говорит, что нужен файл» — граф без файла: «Собрать» спрашивает имя."""
    from PyQt6.QtWidgets import QInputDialog
    win, page = project, project.links.logic.page
    win.tabs.setCurrentWidget(page)
    page.editor.open_file("")
    assert "без файла" in page.status.text()
    view = page.editor.view
    view.add("OnStart", view.mapToScene(0, 0))                     # нарисовала, не создав файла
    monkeypatch.setattr(QInputDialog, "getText", lambda *a, **k: ("Door", True))
    page.button.click()
    assert (tmp_path / "Logic/Door.pglogic").exists() and page.editor.file == "Logic/Door.pglogic"
    assert not [v for v in win.doc.data["logic"].values() if not v.get("file")]          # граф переехал в файл
    assert "public partial struct Door" in (tmp_path / "Scripts/Logic/Door.cs").read_text()
    page.new.emit()                                                # «＋ Новая логика»: имя сразу, файл с заготовкой
    assert (tmp_path / "Logic/Door2.pglogic").exists() or (tmp_path / "Logic/Door 2.pglogic").exists()
