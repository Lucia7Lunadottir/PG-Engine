"""Вкладка «Логика» (Blueprint, её 10.12): «Создать → Новая логика», граф сохраняется и сам собирается в компонент C#;
после Ctrl+B его вешают на объект — и в игре он работает."""
import json

from pg_editor.core import logic_files, schema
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


@built
def test_trigger_adds_component_in_game(game, tmp_path):        # noqa: F811
    """Её 10.12: «триггеры не проверить», «AddComponent нужен»: пони в зоне — логика узнаёт, кто это (Other), и вешает
    на зону другую логику (Flag), которая сама начинает работать."""
    from pg_editor.core import presets
    win = game
    pony = next(i for i, e in win.doc.data["scene"].items() if e["name"] == "Pony")
    zone = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", zone, ["name"], "Zone")
    zone_graph = {"t": node("OnTriggerEnter"), "say": node("Log"), "name": node("ObjectName"), "add": node("AddComponent", Component="Flag"),
                  "1": wire("t", "Do", "say", "Do"), "2": wire("t", "Other", "name", "Target"), "3": wire("name", "Value", "say", "Text"),
                  "4": wire("say", "Then", "add", "Do"), "5": wire("t", "Other", "add", "Target")}
    flag_graph = {"s": node("OnStart"), "l": node("Log", Text="ФЛАГ ЕСТЬ"), "1": wire("s", "Do", "l", "Do")}
    page = win.links.logic.page
    for name, graph in (("Flag", flag_graph), ("Sensor", zone_graph)):
        (tmp_path / f"{name}.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
        win.links.logic.actions.open(tmp_path / f"{name}.pglogic")
        page.button.click()
        wait(lambda n=name: n in page.status.text(), 90000)
    assert not errors(win), errors(win)
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    for name in ("Sensor", "RigidBody"):
        win.inspector.add_component(name)
    win.doc.patch("x", "scene", pony, ["components", "RigidBody", "Kinematic"], True)
    place = win.doc.data["scene"][pony]["components"]["Transform"]["Position"]
    win.doc.patch("x", "scene", zone, ["components", "Transform", "Position"], place)
    win.doc.patch("x", "scene", zone, ["components", "Transform", "Scale"], [2, 2, 2])
    win.doc.patch("x", "scene", zone, ["components", "Collider", "IsTrigger"], True)
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any("ФЛАГ ЕСТЬ" in x for _l, x in win.lines), 20000)
    heard = [x for _l, x in win.lines]
    assert any(x.strip().endswith("Zone") for x in heard), heard               # ObjectName(Other) — зона
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_array_field_and_loop_in_game(game, tmp_path):        # noqa: F811
    """Массив объектов в «Свойствах» — список; ForEach в игре проходит по нему."""
    win = game
    pony = next(i for i, e in win.doc.data["scene"].items() if e["name"] == "Pony")
    graph = {"s": node("OnStart"), "list": node("Variable", Name="Targets", Type="Object[]"), "each": node("ForEach"),
             "name": node("ObjectName"), "log": node("Log"), "for": node("ForLoop", First=1, Last=3), "count": node("Log"),
             "1": wire("s", "Do", "each", "Do"), "2": wire("list", "Value", "each", "Array"), "3": wire("each", "Body", "log", "Do"),
             "4": wire("each", "Item", "name", "Target"), "5": wire("name", "Value", "log", "Text"), "6": wire("each", "Completed", "for", "Do"),
             "7": wire("for", "Body", "count", "Do"), "8": wire("for", "Index", "count", "Text")}
    (tmp_path / "Lister.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    page = win.links.logic.page
    win.links.logic.actions.open(tmp_path / "Lister.pglogic")
    page.button.click()
    wait(lambda: "Lister" in page.status.text(), 90000)
    assert not errors(win), errors(win)
    targets = next(f for f in schema.COMPONENTS["Lister"] if f.name == "Targets")
    assert targets.kind == "list" and [f.kind for f in targets.item] == ["entity"]          # в «Свойствах» — список объектов
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Lister")
    win.doc.patch("x", "scene", pony, ["components", "Lister", "Targets"], [{"Value": pony}, {"Value": pony}])
    win.doc.select("scene", [])
    play(win)
    wait(lambda: sum(x.strip().endswith("3") for _l, x in win.lines) >= 1, 20000)
    heard = [x.strip() for _l, x in win.lines]
    assert sum(x.endswith("Pony") for x in heard) >= 2, heard
    assert not errors(win), errors(win)
    win.play.stop()
