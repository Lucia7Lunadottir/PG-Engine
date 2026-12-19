"""Вкладка «Логика» (Blueprint, её 10.12): «Создать → Новая логика», граф сохраняется и сам собирается в компонент C#;
после Ctrl+B его вешают на объект — и в игре он работает."""
import json
from pathlib import Path

from pg_editor.core import presets, schema
from pg_editor.core.logic import files as logic_files
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401
from test_prefabs import project  # noqa: F401
from test_tools import place
from test_logic_code import node, wire
from helpers import editors, node_probes, run


def test_new_logic_is_made_opened_and_compiled_on_save(project, tmp_path):     # noqa: F811
    win = project
    win.files.logic_requested.emit(str(tmp_path))
    made = next(tmp_path.glob("*.pglogic"))
    win.links.logic.actions.open(made)
    assert win.tabs.currentWidget() is win.links.logic.page.editor.host
    assert any(record["type"] == "Turn" for record in win.doc.data["logic"].values())          # заготовка: вращать каждый кадр
    page = win.links.logic.page
    page.variables.add()                                          # «＋ Переменная»: узел с именем, сразу выделен
    assert len(page.variables.state()) == 1 and win.doc.selection["logic"]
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
    win.links.logic.build()                                           # «Собрать»: сохранить, в C#, собрать скрипты
    assert (tmp_path / "Scripts/Logic/Timer.cs").exists()
    wait(lambda: "Timer" in page.status, 90000)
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
    win, page = project, project.links.logic.page
    win.tabs.setCurrentWidget(page.editor.host)
    page.editor.open_file("")
    assert "без файла" in page.status
    page.editor.edits.add("OnStart", 0, 0)                         # нарисовала, не создав файла
    assert not win.links.logic.build()                             # без имени не собрать: окно сначала спросит его
    win.links.logic.build("Door")
    assert (tmp_path / "Logic/Door.pglogic").exists() and page.editor.file == "Logic/Door.pglogic"
    assert not [record for record in win.doc.data["logic"].values() if not record.get("file")]          # граф переехал в файл
    assert "public partial struct Door" in (tmp_path / "Scripts/Logic/Door.cs").read_text()
    win.links.logic.new("Door")                                             # «＋ Новая логика»: имя сразу, файл с заготовкой
    assert (tmp_path / "Logic/Door2.pglogic").exists() or (tmp_path / "Logic/Door 2.pglogic").exists()


@built
def test_trigger_adds_component_in_game(game, tmp_path):        # noqa: F811
    """Её 10.12: «триггеры не проверить», «AddComponent нужен»: пони в зоне — логика узнаёт, кто это (Other), и вешает
    на зону другую логику (Flag), которая сама начинает работать."""
    from pg_editor.core import presets
    win = game
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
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
        win.links.logic.build()
        wait(lambda name=name: name in page.status, 90000)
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
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    graph = {"s": node("OnStart"), "list": node("Variable", Name="Targets", Type="Object[]"), "each": node("ForEach"),
             "name": node("ObjectName"), "log": node("Log"), "for": node("ForLoop", First=1, Last=3), "count": node("Log"),
             "1": wire("s", "Do", "each", "Do"), "2": wire("list", "Value", "each", "Array"), "3": wire("each", "Body", "log", "Do"),
             "4": wire("each", "Item", "name", "Target"), "5": wire("name", "Value", "log", "Text"), "6": wire("each", "Completed", "for", "Do"),
             "7": wire("for", "Body", "count", "Do"), "8": wire("for", "Index", "count", "Text")}
    (tmp_path / "Lister.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    page = win.links.logic.page
    win.links.logic.actions.open(tmp_path / "Lister.pglogic")
    win.links.logic.build()
    wait(lambda: "Lister" in page.status, 90000)
    assert not errors(win), errors(win)
    targets = next(field for field in schema.COMPONENTS["Lister"] if field.name == "Targets")
    assert targets.kind == "list" and [field.kind for field in targets.item] == ["entity"]          # в «Свойствах» — список объектов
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


@built
def test_interface_message_and_ui_text_in_game(game, tmp_path):        # noqa: F811
    """Интерфейс в игре: зона шлёт Interact тому, кто вошёл; ответит только реализующий. Текст холста меняется из логики."""
    from pg_editor.core import presets
    from pg_editor.core.logic import interfaces as logic_interfaces
    win = game
    page = win.links.logic.page
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    zone = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", zone, ["name"], "Zone")
    logic_interfaces.save(tmp_path / "Logic/IInteractable.pginterface", [{"Name": "Interact", "Takes": "Object"}])
    page.interfaces.refresh()
    assert len(page.interfaces.paths) == 1
    pony_graph = {"m": node("Method", Name="Interact"), "n": node("ObjectName"), "l": node("Log"),
                  "1": wire("m", "Do", "l", "Do"), "2": wire("m", "Value", "n", "Target"), "3": wire("n", "Value", "l", "Text")}
    zone_graph = {"t": node("OnTriggerEnter"), "s": node("SendMessage", Interface="IInteractable", Method="Interact"), "me": node("Self"),
                  "1": wire("t", "Do", "s", "Do"), "2": wire("t", "Other", "s", "Target"), "3": wire("me", "Value", "s", "Value")}
    for name, graph in (("Talker", pony_graph), ("Asker", zone_graph)):
        (tmp_path / f"{name}.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
        win.links.logic.actions.open(tmp_path / f"{name}.pglogic")
        if name == "Talker":
            page.interfaces.toggle(True)                              # галочка «Этот граф реализует»
            assert page.interfaces.marks("IInteractable")
        win.links.logic.build()
        wait(lambda name=name: name in page.status, 90000)
    assert not errors(win), errors(win)
    assert "IInteractable" in (tmp_path / "Scripts/Logic/Talker.cs").read_text()
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    for name in ("Talker", "RigidBody"):
        win.inspector.add_component(name)
    win.doc.patch("x", "scene", pony, ["components", "RigidBody", "Kinematic"], True)
    win.doc.select("scene", [zone])
    win.inspector.add_component("Asker")
    place = win.doc.data["scene"][pony]["components"]["Transform"]["Position"]
    win.doc.patch("x", "scene", zone, ["components", "Transform", "Position"], place)
    win.doc.patch("x", "scene", zone, ["components", "Transform", "Scale"], [2, 2, 2])
    win.doc.patch("x", "scene", zone, ["components", "Collider", "IsTrigger"], True)
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any(x.strip().endswith("Zone") for _l, x in win.lines), 20000)        # пони ответил: позвала зона
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_ui_nodes_build_and_run(game, tmp_path):        # noqa: F811
    """Узлы интерфейса игры собираются C#-компилятором и работают без ошибок: надпись, полоса, страница, курсор."""
    win = game
    graph = {"s": node("OnStart"), "t": node("SetUiText", Text="HP"), "f": node("SetFill", Amount=0.5), "sl": node("SetSlider", Value=3),
             "p": node("PageText"), "g": node("PageProgress"), "h": node("PageShow"), "c": node("CursorFree"), "l": node("Log", Text="UI ГОТОВ"),
             "1": wire("s", "Do", "t", "Do"), "2": wire("t", "Then", "f", "Do"), "3": wire("f", "Then", "sl", "Do"), "4": wire("sl", "Then", "p", "Do"),
             "5": wire("p", "Then", "g", "Do"), "6": wire("g", "Then", "h", "Do"), "7": wire("h", "Then", "c", "Do"), "8": wire("c", "Then", "l", "Do")}
    (tmp_path / "Hud.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    page = win.links.logic.page
    win.links.logic.actions.open(tmp_path / "Hud.pglogic")
    win.links.logic.build()
    wait(lambda: "Hud" in page.status, 90000)
    assert not errors(win), errors(win)
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Hud")
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any("UI ГОТОВ" in x for _l, x in win.lines), 20000)
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_navigation_and_animation_nodes_in_game(game, tmp_path):        # noqa: F811
    """Её 10.12: «А Navigation и Animation как?» — узлы собираются и работают: агент идёт, аниматор получает параметры."""
    win = game
    graph = {"s": node("OnStart"), "r": node("RandomPlace"), "me": node("Self"), "go": node("MoveTo"), "f": node("AnimSetFloat"),
             "t": node("AnimSetTrigger"), "a": node("AnimPlayAction"), "look": node("AnimLookAt"), "stop": node("StopAgent", Stop=False),
             "l": node("Log", Text="ХОДИТ"), "u": node("OnUpdate"), "b": node("Branch"), "arr": node("Arrived"), "st": node("AnimState"),
             "dist": node("RemainingDistance"), "g": node("Log"),
             "1": wire("s", "Do", "go", "Do"), "2": wire("me", "Value", "r", "Center"), "3": wire("r", "Value", "go", "Destination"),
             "4": wire("go", "Then", "f", "Do"), "5": wire("f", "Then", "t", "Do"), "6": wire("t", "Then", "a", "Do"), "7": wire("a", "Then", "look", "Do"),
             "8": wire("me", "Value", "look", "Point"), "9": wire("look", "Then", "stop", "Do"), "10": wire("stop", "Then", "l", "Do"),
             "11": wire("u", "Do", "b", "Do"), "12": wire("arr", "Result", "b", "If"), "13": wire("b", "False", "g", "Do"), "14": wire("dist", "Value", "g", "Text")}
    (tmp_path / "Walker.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    page = win.links.logic.page
    win.links.logic.actions.open(tmp_path / "Walker.pglogic")
    win.links.logic.build()
    wait(lambda: "Walker" in page.status, 90000)
    assert not errors(win), errors(win)
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    for name in ("Walker", "NavAgent"):
        if name not in win.doc.data["scene"][pony]["components"]:
            win.inspector.add_component(name)
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any("ХОДИТ" in x for _l, x in win.lines), 20000)
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_delay_spawn_and_scene_change_in_game(game, tmp_path):        # noqa: F811
    """Её 10.12: Delay, Spawn и переход на другую сцену. Delay из OnUpdate не копится: раз в 0,25 с, а не каждый кадр."""
    from pg_editor.core.document import Document
    from test_scenes import cube
    win = game
    page = win.links.logic.page
    hopper = {"s": node("OnStart"), "d": node("Delay", Duration=0.6), "l": node("Log", Text="ПОСЛЕ"), "go": node("LoadScene", Scene="Level2"),
              "e": node("Variable", Name="Enemy", Type="Prefab"), "sp": node("Spawn", Prefab="Enemy"), "me": node("Self"),
              "u": node("OnUpdate"), "d2": node("Delay", Duration=0.25), "t": node("Log", Text="ТИК"),
              "1": wire("s", "Do", "sp", "Do"), "2": wire("me", "Value", "sp", "Position"), "3": wire("sp", "Then", "d", "Do"),
              "4": wire("d", "Completed", "l", "Do"), "5": wire("l", "Then", "go", "Do"), "6": wire("u", "Do", "d2", "Do"), "7": wire("d2", "Completed", "t", "Do")}
    arrive = {"s": node("OnStart"), "c": node("CurrentScene"), "l": node("Log"), "1": wire("s", "Do", "l", "Do"), "2": wire("c", "Value", "l", "Text")}
    for name, graph in (("Arrive", arrive), ("Hopper", hopper)):
        (tmp_path / f"{name}.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
        win.links.logic.actions.open(tmp_path / f"{name}.pglogic")
        win.links.logic.build()
        wait(lambda name=name: name in page.status, 90000)
    assert not errors(win), errors(win)
    assert "PgLater_" not in json.dumps(win.play.calls if hasattr(win.play, "calls") else {})
    doc = Document()
    there = cube(doc, 0)
    there["components"]["Arrive"] = {}
    doc.reset({"scene": {"there": there}})
    doc.save(tmp_path / "Scenes/Level2.pgscene")
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Hopper")
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any(x.strip().endswith("Level2") for _l, x in win.lines), 20000)        # Arrive в новой сцене
    heard = [x.strip() for _l, x in win.lines]
    assert "ПОСЛЕ" in heard
    ticks = heard[:heard.index("ПОСЛЕ")].count("ТИК")
    assert 1 <= ticks <= 4, heard                                    # за 0,6 с — около двух, не по тику на кадр
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_fired_nodes_glow_while_playing(game, tmp_path):        # noqa: F811
    """Её 10.12: видно, какие узлы сработали, как отладка Blueprint. Работающий каждый кадр — горит, не тронутый — нет."""
    win = game
    graph = {"u": node("OnUpdate"), "turn": node("Turn"), "b": node("OnButton", Action="Jump"), "never": node("Log", Text="нет"),
             "1": wire("u", "Do", "turn", "Do"), "2": wire("b", "Do", "never", "Do")}
    (tmp_path / "Glow.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    page = win.links.logic.page
    win.links.logic.actions.open(tmp_path / "Glow.pglogic")
    win.links.logic.build()
    wait(lambda: "Glow" in page.status, 90000)
    assert not errors(win), errors(win)
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Glow")
    win.doc.select("scene", [])
    play(win)
    kinds = {node_key: node_record["type"] for node_key, node_record in page.editor.nodes().items()}             # в документе номера свои
    lit = set()                                                    # что вспыхивало: окну графа об этом говорят отметки
    page.editor.marked.connect(lambda: lit.update(kinds.get(node_key, "") for node_key in page.editor.marks.flashed))
    wait(lambda: {"Turn", "OnUpdate"} <= lit, 20000)
    assert "Log" not in lit and "OnButton" not in lit
    assert not any("[Logic]" in x for _l, x in win.lines)          # отметки не сыплются в консоль
    win.play.stop()


@built
def test_method_params_and_returned_object_in_game(game, tmp_path):        # noqa: F811
    """Метод с тремя параметрами возвращает объект; в окне графа у Method и Call — свои кружки, провода к ним тянутся."""
    win = game
    page = win.links.logic.page
    params = [{"Name": "A", "Type": "Object"}, {"Name": "B", "Type": "Object"}, {"Name": "First", "Type": "bool"}]
    graph = {"m": node("Method", Name="Pick", Params=params, Returns="Object"), "b": node("Branch"), "ra": node("Return"), "rb": node("Return"),
             "1": wire("m", "Do", "b", "Do"), "2": wire("m", "First", "b", "If"), "3": wire("b", "True", "ra", "Do"), "4": wire("m", "A", "ra", "Value"),
             "5": wire("b", "False", "rb", "Do"), "6": wire("m", "B", "rb", "Value"),
             "s": node("OnStart"), "call": node("Call", Name="Pick"), "me": node("Self"), "f": node("FindObject", Name="Floor"), "no": node("Bool", Value=False),
             "say": node("Log"), "nm": node("ObjectName"),
             "7": wire("s", "Do", "call", "Do"), "8": wire("me", "Value", "call", "A"), "9": wire("f", "Value", "call", "B"),
             "11": wire("call", "Then", "say", "Do"), "12": wire("call", "Result", "nm", "Target"), "13": wire("nm", "Value", "say", "Text")}
    (tmp_path / "Picker.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Picker.pglogic")
    view = page.editor.edits
    by_type = {}
    for item in node_probes(page.editor).values():
        by_type.setdefault(item.kind, []).append(item)
    method, call = by_type["Method"][0], by_type["Call"][0]
    assert list(method.outputs) == ["Do", "A", "B", "First"]                       # параметр — кружок-выход
    assert list(call.inputs) == ["Do", "A", "B", "First"] and "Result" in call.outputs
    bool_id = next(key for key, value in win.doc.data["logic"].items() if value.get("type") == "Bool")
    assert view.connect(bool_id, "Value", call.item_id, "First")             # провод к параметру тянется
    win.links.logic.build()
    wait(lambda: "Picker" in page.status, 90000)
    assert not errors(win), errors(win)
    floor = presets.create(win.doc, "plane")
    win.doc.patch("x", "scene", floor, ["name"], "Floor")
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Picker")
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any(x.strip() == "Floor" for _l, x in win.lines), 20000)        # First = false → вернул B (Floor)
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_turn_based_walk_and_end_turn_in_game(game, tmp_path):        # noqa: F811
    """Её 11.12: «помощь для пошаговки». Ход игрока: путь по клеткам в обход камня, потратить шаги, дойти, закончить ход —
    и ходит враг; в начале его хода зовётся его OnTurnStart."""
    win = game
    page = win.links.logic.page
    mover = {"s": node("OnTurnStart"), "me": node("Self"), "to": node("Vector3", X=2.5, Z=0.5), "path": node("GridPath"),
             "steps": node("GridSteps"), "spend": node("SpendMoves"), "walk": node("Walk", Speed=20), "log": node("Log", Text="ДОШЁЛ"), "end": node("EndTurn"),
             "1": wire("s", "Do", "spend", "Do"), "2": wire("me", "Value", "path", "From"), "3": wire("to", "Value", "path", "To"), "4": wire("me", "Value", "path", "Who"),
             "5": wire("me", "Value", "steps", "A"), "6": wire("to", "Value", "steps", "B"), "7": wire("steps", "Value", "spend", "Count"),
             "8": wire("me", "Value", "spend", "Target"), "9": wire("spend", "True", "walk", "Do"), "10": wire("path", "Value", "walk", "Path"),
             "11": wire("walk", "Completed", "log", "Do"), "12": wire("log", "Then", "end", "Do")}
    enemy = {"s": node("OnTurnStart"), "t": node("CurrentTeam"), "log": node("Log"), "1": wire("s", "Do", "log", "Do"), "2": wire("t", "Value", "log", "Text")}
    for name, graph in (("Mover", mover), ("Foe", enemy)):
        (tmp_path / f"{name}.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
        win.links.logic.actions.open(tmp_path / f"{name}.pglogic")
        win.links.logic.build()
        wait(lambda name=name: name in page.status, 90000)
    assert not errors(win), errors(win)

    def put(name, place, parts):
        item = presets.create(win.doc, "cube")
        win.doc.patch("x", "scene", item, ["name"], name)
        win.doc.patch("x", "scene", item, ["components", "Transform", "Position"], place)
        for part, values in parts.items():
            win.doc.patch("x", "scene", item, ["components", part], values)
        return item

    put("Board", [0, -5, 0], {"GridMap": {"Width": 6, "Height": 6}, "TurnManager": {"Teams": [{"Value": "Ponies"}, {"Value": "Wolves"}]}})
    put("Rock", [1.5, 0.5, 0.5], {"GridBlocker": {}})
    hero = put("Hero", [0.5, 0.5, 0.5], {"TurnUnit": {"Team": "Ponies", "Moves": 6}, "Mover": {}})
    put("Wolf", [5.5, 0.5, 5.5], {"TurnUnit": {"Team": "Wolves"}, "Foe": {}})
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] in ("Board", "Rock", "Hero", "Wolf")]:
        win.doc.patch("x", "scene", item, ["components", "Collider", "IsTrigger"], True)       # кубы не толкают друг друга
    play(win)
    wait(lambda: any(x.strip() == "Wolves" for _l, x in win.lines), 20000)          # ход перешёл к волкам: их OnTurnStart
    heard = [x.strip() for _l, x in win.lines]
    assert heard.index("ДОШЁЛ") < heard.index("Wolves"), heard
    code = (tmp_path / "Scripts/Logic/Mover.cs").read_text()
    assert "public void PgLater_" in code and 'global::PG.Logic.ActionsNodes.Log("ДОШЁЛ");' in code     # продолжение после Walk собрано
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_build_error_points_to_the_node(game, tmp_path):        # noqa: F811
    """Её 11.12 («Логика» до production, пункт 1): ошибка C# — красный узел с текстом, двойной щелчок по ошибке в «Консоли»
    открывает граф на нём, а не сгенерированный .cs."""
    from pg_editor.engine.scripts import PROBLEM  # noqa: F401
    win = game
    page = win.links.logic.page
    graph = {"s": node("OnStart"), "ok": node("Log", Text="fine"), "bad": node("SetField", Component="Nope", Field="Value"),
             "1": wire("s", "Do", "ok", "Do"), "2": wire("ok", "Then", "bad", "Do")}
    (tmp_path / "Broken.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Broken.pglogic")
    win.links.logic.build()
    problems = lambda: page.editor.marks.problems              # noqa: E731  красная рамка узла в окне графа
    bad = next(key for key, value in win.doc.data["logic"].items() if value.get("type") == "SetField")
    log_node = next(key for key, value in win.doc.data["logic"].items() if value.get("type") == "Log")
    wait(lambda: bad in problems(), 90000)
    assert "Nope" in problems()[bad] and log_node not in problems()
    errors_now = [x for _l, x in win.lines if "Broken.cs:" in x]
    assert errors_now, win.lines[-10:]
    from pg_editor.core.logic import errors as logic_errors
    file, line, _text = logic_errors.parse(errors_now[0])
    win.tabs.setCurrentIndex(0)
    win.doc.select("logic", [])
    win.console.open_code.emit(file, line)                        # как двойной щелчок по строке в «Консоли»
    assert win.tabs.currentWidget() is page.editor.host and win.doc.selection["logic"] == [bad]
    win.doc.patch("x", "logic", bad, ["values", "Component"], "Transform")      # починила: поле Position, вектор по проводу
    win.doc.patch("x", "logic", bad, ["values", "Field"], "Position")
    view = page.editor.edits
    vector = view.add("Vector3", 0, 0)
    assert view.connect(vector, "Value", bad, "Value")
    win.links.logic.build()
    wait(lambda: not win.play.building, 90000)
    wait(lambda: bad not in problems(), 5000)                    # новая сборка — старая красная метка снята


def test_names_are_chosen_from_lists_and_follow_renames(project, tmp_path):        # noqa: F811
    """Её 11.12 («Логика» до production, пункт 2): переменные, методы, компоненты — из списка; переименовала — ссылки следом,
    опечатка видна красной рамкой сразу, а не ошибкой C#."""
    from pg_editor.core.logic import choices as logic_choices
    from pg_editor.widgets.choice_field import ChoiceEditor
    win, page = project, project.links.logic.page
    graph = {"v": node("Variable", Name="Speed"), "a": node("Variable", Name="Doors", Type="Object[]"), "m": node("Method", Name="Open"),
             "set": node("SetVariable", Name="Speed"), "add": node("ArrayAdd", Name="Doors"), "call": node("Call", Name="Open"),
             "get": node("GetField", Component="Transform", Field="Position")}
    (tmp_path / "Refs.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    (tmp_path / "Other.pglogic").write_text(json.dumps({"format": 1, "nodes": {"s2": node("SetVariable", Name="Speed")}}))
    win.links.logic.actions.open(tmp_path / "Other.pglogic")
    win.links.logic.actions.open(tmp_path / "Refs.pglogic")
    items = win.doc.data["logic"]
    of = lambda kind, file="Refs.pglogic": next(item_key for item_key, item in items.items() if item.get("type") == kind and item.get("file") == file)      # noqa: E731
    assert logic_choices.options("variables", win.doc, of("SetVariable")) == ["Speed", "Doors"]
    assert logic_choices.options("variables:[]", win.doc, of("ArrayAdd")) == ["Doors"]               # только массивы
    assert logic_choices.options("methods", win.doc, of("Call")) == ["Open"]
    assert "Rotation" in logic_choices.options("fields", win.doc, of("GetField"))                    # поля выбранного компонента
    assert "Transform" in logic_choices.options("components", win.doc, of("GetField"))
    win.doc.patch("x", "logic", of("Variable"), ["values", "Name"], "Pace")                        # переименовала переменную
    win.doc.patch("x", "logic", of("Method"), ["values", "Name"], "Unlock")
    from PyQt6.QtWidgets import QApplication
    QApplication.processEvents()
    assert items[of("SetVariable")]["values"]["Name"] == "Pace" and items[of("Call")]["values"]["Name"] == "Unlock"
    assert items[of("ArrayAdd")]["values"]["Name"] == "Doors"                                       # чужое имя не тронуто
    assert items[of("SetVariable", "Other.pglogic")]["values"]["Name"] == "Speed"                    # другой граф — свои переменные
    win.tabs.setCurrentWidget(page.editor.host)
    win.doc.select("logic", [of("SetVariable")])
    win.inspector.show_section("logic")
    editor = next(field_editor for _p, field_editor in editors(win) if isinstance(field_editor, ChoiceEditor))
    assert "Pace" in editor.known() and not editor.box.styleSheet()                                 # своё имя — без красного
    editor.set_value("Spede")
    assert "red" in editor.box.styleSheet() or "#" in editor.box.styleSheet()                       # опечатка — красная рамка


def test_component_field_searches(project, tmp_path):        # noqa: F811
    """Её 12.12: «HasComponent не имеет поиска, чисто Dropdown». Интерфейс проверяет DoesImplementInterface, а не HasComponent."""
    from PyQt6.QtCore import Qt
    from PyQt6.QtTest import QTest
    from pg_editor.core.logic import interfaces as logic_interfaces
    from pg_editor.widgets.choice_field import ChoiceEditor
    win, page = project, project.links.logic.page
    logic_interfaces.save(tmp_path / "Logic/IUse.pginterface", [{"Name": "Interact", "Takes": "none"}])
    logic_interfaces.compile_all(tmp_path)
    (tmp_path / "Ask.pglogic").write_text(json.dumps({"format": 1, "nodes": {"h": node("HasComponent", Component="Health")}}))
    win.links.logic.actions.open(tmp_path / "Ask.pglogic")
    items = win.doc.data["logic"]
    has = next(item_key for item_key, item in items.items() if item.get("type") == "HasComponent")
    win.tabs.setCurrentWidget(page.editor.host)
    win.doc.select("logic", [has])
    win.inspector.show_section("logic")
    editor = next(field_editor for _p, field_editor in editors(win) if isinstance(field_editor, ChoiceEditor))
    assert "Transform" in editor.known() and "IUse" not in editor.known()               # только компоненты
    editor.box.setFocus()
    editor.box.lineEdit().clear()
    QTest.keyClicks(editor.box.lineEdit(), "ransf")                                      # буквы из середины имени
    finder = editor.box.completer()
    shown = [finder.completionModel().index(step, 0).data() for step in range(finder.completionModel().rowCount())]
    assert shown == ["RectTransform", "Transform"], shown
    editor.box.lineEdit().setText("Transform")
    QTest.keyClick(editor.box.lineEdit(), Qt.Key.Key_Return)
    assert items[has]["values"]["Component"] == "Transform" and not editor.box.styleSheet()


def test_rename_interface_and_its_methods(project, tmp_path, monkeypatch, caplog):        # noqa: F811
    """Её 11.12: переименование интерфейса и его методов — ссылки следом: в открытом графе (Ctrl+Z) и в графе на диске;
    свой C#-скрипт с этим именем не трогаем, а называем в «Консоли»."""
    from PyQt6.QtWidgets import QApplication
    from pg_editor.core.logic import files as logic_files
    from pg_editor.core.logic import interfaces as logic_interfaces
    win, page = project, project.links.logic.page
    logic_interfaces.save(tmp_path / "Logic/IUse.pginterface", [{"Name": "Interact", "Takes": "none"}, {"Name": "Hit", "Takes": "float"}])
    logic_interfaces.compile_all(tmp_path)
    opened = {"i": node("Implements", Interface="IUse"), "m": node("Method", Name="Interact"), "c": node("Call", Name="Interact"),
              "s": node("SendMessage", Interface="IUse", Method="Interact")}
    (tmp_path / "Door.pglogic").write_text(json.dumps({"format": 1, "nodes": opened}))
    (tmp_path / "Logic/Far.pglogic").write_text(json.dumps({"format": 1, "nodes": {"s": node("SendMessage", Interface="IUse", Method="Hit")}}))
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Chest.cs").write_text("public partial struct Chest : IComponent, IUse { }\n")
    win.links.logic.actions.open(tmp_path / "Door.pglogic")
    panel = page.interfaces
    panel.refresh()
    panel.choose(panel.paths[0])
    panel.rename("IPress")
    assert (tmp_path / "Logic/IPress.pginterface").exists() and not (tmp_path / "Logic/IUse.pginterface").exists()
    assert (tmp_path / "Scripts/Logic/IPress.cs").exists() and not (tmp_path / "Scripts/Logic/IUse.cs").exists()
    items = win.doc.data["logic"]
    of = lambda kind: next(item for item in items.values() if item.get("type") == kind)      # noqa: E731
    assert of("Implements")["values"]["Interface"] == "IPress" and of("SendMessage")["values"]["Interface"] == "IPress"
    far = logic_files.load(tmp_path / "Logic/Far.pglogic")
    assert next(iter(far.values()))["values"]["Interface"] == "IPress"                 # граф на диске — тоже
    assert "Chest.cs" in caplog.text                                                     # свой скрипт назван, не тронут
    assert "IUse" in (tmp_path / "Scripts/Chest.cs").read_text()
    panel.write([{"Name": "Press", "Takes": "none"}, {"Name": "Hit", "Takes": "float"}])  # переименовала метод в списке
    QApplication.processEvents()
    assert of("Method")["values"]["Name"] == "Press" and of("SendMessage")["values"]["Method"] == "Press"
    assert of("Call")["values"]["Name"] == "Press"                                       # и вызов своего метода следом
    assert "void Press(ObjectLink self);" in (tmp_path / "Scripts/Logic/IPress.cs").read_text()


def test_frames_and_reroutes_in_the_graph(project, tmp_path):        # noqa: F811
    """Её 11.12 (пункт 3): C — рамка вокруг выделенного; тянешь рамку — узлы внутри едут; угол — размер; провод через перегиб."""
    win, page = project, project.links.logic.page
    graph = {"s": node("OnStart"), "l": node("Log"), "far": node("Log", Text="вне")}
    graph["l"]["x"], graph["far"]["x"], graph["far"]["y"] = 260, 900, 600
    (tmp_path / "Tidy.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Tidy.pglogic")
    win.tabs.setCurrentWidget(page.editor.host)
    link, items = page.editor, win.doc.data["logic"]
    start, log = (next(item_key for item_key, item in items.items() if item["type"] == node_type and item["values"].get("Text") != "вне") for node_type in ("OnStart", "Log"))
    far = next(item_key for item_key, item in items.items() if item["values"].get("Text") == "вне")
    win.doc.select("logic", [start, log])
    frame_id = run(win, "graph_frame", section="logic", ids=[start, log])        # клавиша C в окне графа (мышью — test_graph_window.py)
    frame = next(node_record for node_record in link.state()["nodes"] if node_record["id"] == frame_id)
    assert frame["look"] == "frame" and win.doc.selection["logic"] == [frame_id]
    assert frame["x"] < items[log]["x"] and frame["x"] + frame["width"] > items[log]["x"] + 190 and frame["y"] < items[log]["y"]
    before = {node_key: (items[node_key]["x"], items[node_key]["y"]) for node_key in (start, log, far)}
    moved = {key: [x + 100, y + 50] for key, (x, y) in before.items() if key != far}       # рамку тянут — узлы внутри едут с ней
    run(win, "graph_move", section="logic", places={frame_id: [frame["x"] + 100, frame["y"] + 50], **moved})
    assert (items[log]["x"], items[log]["y"]) == (before[log][0] + 100, before[log][1] + 50)
    assert (items[far]["x"], items[far]["y"]) == before[far]                                 # вне рамки — на месте
    run(win, "graph_resize", section="logic", id=frame_id, width=777, height=333)
    assert items[frame_id]["values"]["Width"] == 777
    dot = link.edits.add("Reroute", 150, 200)
    assert next(node_record for node_record in link.state()["nodes"] if node_record["id"] == dot)["look"] == "reroute"
    assert link.edits.connect(start, "Do", dot, "In") and link.edits.connect(dot, "Out", log, "Do")        # порядок через перегиб
    win.links.logic.build()                                                                       # и собирается


def test_collapse_selection_into_a_method(project, tmp_path, monkeypatch):        # noqa: F811
    """Её 11.12 (пункт 3): выделенное — в свой метод: Call на его месте, значение снаружи — параметр, одна отмена."""
    from pg_editor.engine.logic_compiler import LogicCompiler
    win, page = project, project.links.logic.page
    graph = {"s": node("OnStart"), "a": node("Log"), "b": node("Turn"), "c": node("Log", Text="after"),
             "me": node("Self"), "door": node("Variable", Name="Door", Type="Object"), "d": node("Distance"),
             "1": wire("s", "Do", "a", "Do"), "2": wire("a", "Then", "b", "Do"), "3": wire("b", "Then", "c", "Do"),
             "4": wire("me", "Value", "d", "A"), "5": wire("door", "Value", "d", "B"), "6": wire("d", "Result", "a", "Text")}
    (tmp_path / "Fold.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Fold.pglogic")
    items = win.doc.data["logic"]
    first_log = next(item_key for item_key, item in items.items() if item["type"] == "Log" and item["values"]["Text"] != "after")
    turn = next(item_key for item_key, item in items.items() if item["type"] == "Turn")
    win.doc.select("logic", [first_log, turn])
    count = win.doc.undo.count()
    win.links.logic.collapse("Greet")
    assert win.doc.undo.count() == count + 1                                 # одна правка
    nodes = {item_key: {key: x for key, x in item.items() if key != "file"} for item_key, item in items.items() if item.get("file") == "Fold.pglogic"}
    code = LogicCompiler(nodes, "Fold").code()
    assert "public void Greet(ObjectLink self, float arg_Text)" in code
    start = code[code.index("void Start("):code.index("public void Greet")]
    assert "Greet(self, global::PG.Logic.ObjectsNodes.Distance(self.Position, Door.Position));" in start and 'global::PG.Logic.ActionsNodes.Log("after");' in start
    body = code[code.index("public void Greet"):]
    assert "global::PG.Logic.ActionsNodes.Log(arg_Text);" in body and "transform.Rotate" in body
    assert any(item["type"] == "Comment" and item["values"]["Text"] == "Greet" for item in items.values())       # метод — в рамке
    win.doc.undo.undo()
    assert not any(item["type"] in ("Method", "Call") for item in items.values())                             # Ctrl+Z — как было
    start_id = next(item_key for item_key, item in items.items() if item["type"] == "OnStart")
    win.doc.select("logic", [start_id, first_log])
    win.links.logic.collapse("Greet")
    assert "OnStart" in page.status or "событие" in page.status.lower()                   # событие не свернуть


@built
def test_breakpoint_pauses_and_shows_values(game, tmp_path):        # noqa: F811
    """Её 11.12 (пункт 4): F9 — точка остановки; игра встаёт на узле, у входа — значение; «дальше» — снова на следующем кадре;
    сняла точку — идёт без остановок. Пересобирать для точек не нужно."""
    from PyQt6.QtCore import Qt
    from PyQt6.QtTest import QTest
    win = game
    page = win.links.logic.page
    graph = {"u": node("OnUpdate"), "t": node("TotalTime"), "l": node("Log"), "1": wire("u", "Do", "l", "Do"), "2": wire("t", "Value", "l", "Text"),
             "v": node("Variable", Name="Score", Type="float", Float=5), "m": node("Multiply", B=2), "l2": node("Log"),
             "3": wire("v", "Value", "m", "A"), "4": wire("m", "Result", "l2", "Text"), "5": wire("l", "Then", "l2", "Do")}
    (tmp_path / "Clock.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Clock.pglogic")
    win.links.logic.build()
    wait(lambda: "Clock" in page.status, 90000)
    assert not errors(win), errors(win)
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Clock")
    win.tabs.setCurrentWidget(page.editor.host)
    log_id = next(key for key, value in win.doc.data["logic"].items() if value.get("type") == "Log" and value.get("file") == "Clock.pglogic")
    win.doc.select("logic", [log_id])
    run(win, "graph_break", section="logic", ids=[log_id])                     # F9 в окне графа
    marks = page.editor.marks
    assert log_id in marks.breaks
    values = lambda: marks.values.get(log_id, {})                              # noqa: E731
    win.play.toggle()                                                          # не play(): та ждёт кадров, а игра встанет сразу
    wait(lambda: win.play.paused and values(), 60000)                        # встала на узле
    first = float(values()["Text"])
    assert "Text" in page.status
    wires = {key: value for key, value in win.doc.data["logic"].items() if value["type"] == "link" and value.get("file") == "Clock.pglogic"}
    labels = {wire_record["from"][1] + ">" + wire_record["to"][1]: marks.wires.get(wire_key, "") for wire_key, wire_record in wires.items()}
    assert labels["Value>A"] == "5" and labels["Result>Text"] == "10", labels     # значения на проводах: переменная и её математика
    assert labels["Value>Text"] == "", labels                                       # время берётся в миг вызова — его на проводе нет
    win.play.toggle_pause()                                                    # дальше
    wait(lambda: win.play.paused and values() and float(values()["Text"]) > first, 20000)     # и снова, уже позже
    run(win, "graph_break", section="logic", ids=[log_id])                     # сняла точку
    assert log_id not in page.editor.marks.breaks
    win.play.toggle_pause()
    pause(1500)
    assert not win.play.paused                                                 # без точки — не встаёт
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_delay_inside_loop_and_after_contact(game, tmp_path):        # noqa: F811
    """Её 11.12 (пункт 5): Delay в цикле — по одному, с паузой, Completed после последнего; после Delay касание (Other) помнится."""
    import time
    win = game
    page = win.links.logic.page
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    zone = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", zone, ["name"], "Gate")
    walker = {"s": node("OnStart"), "list": node("Variable", Name="Targets", Type="Object[]"), "each": node("ForEach"), "name": node("ObjectName"),
              "say": node("Log"), "wait": node("Delay", Duration=0.4), "end": node("Log", Text="ВСЁ"), "clock": node("TotalTime"), "when": node("Log"),
              "1": wire("s", "Do", "each", "Do"), "2": wire("list", "Value", "each", "Array"), "3": wire("each", "Body", "say", "Do"),
              "4": wire("each", "Item", "name", "Target"), "5": wire("name", "Value", "say", "Text"), "6": wire("say", "Then", "wait", "Do"),
              "7": wire("each", "Completed", "end", "Do"), "8": wire("wait", "Completed", "when", "Do"), "9": wire("clock", "Value", "when", "Text")}
    sensor = {"t": node("OnTriggerEnter"), "wait": node("Delay", Duration=0.2), "name": node("ObjectName"), "say": node("Log"),
              "1": wire("t", "Do", "wait", "Do"), "2": wire("wait", "Completed", "say", "Do"), "3": wire("t", "Other", "name", "Target"),
              "4": wire("name", "Value", "say", "Text")}
    for name, graph in (("Walker", walker), ("Sensor2", sensor)):
        (tmp_path / f"{name}.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
        win.links.logic.actions.open(tmp_path / f"{name}.pglogic")
        win.links.logic.build()
        wait(lambda name=name: name in page.status, 90000)
    assert not errors(win), errors(win)
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    for name in ("Walker", "Sensor2", "RigidBody"):
        win.inspector.add_component(name)
    win.doc.patch("x", "scene", pony, ["components", "RigidBody", "Kinematic"], True)
    win.doc.patch("x", "scene", pony, ["components", "Walker", "Targets"], [{"Value": pony}, {"Value": zone}])
    win.doc.patch("x", "scene", zone, ["components", "Transform", "Position"], win.doc.data["scene"][pony]["components"]["Transform"]["Position"])
    win.doc.patch("x", "scene", zone, ["components", "Transform", "Scale"], [2, 2, 2])
    win.doc.patch("x", "scene", zone, ["components", "Collider", "IsTrigger"], True)
    win.doc.select("scene", [])
    heard = []
    play(win)
    start = time.time()
    while time.time() - start < 6 and "ВСЁ" not in [text for text, _t in heard]:
        for _l, x in win.lines[len(heard):]:
            heard.append((x.strip(), time.time()))
        pause(30)
    said = [text for text, _t in heard]
    assert "ВСЁ" in said, said
    clocks = [float(text.replace(",", ".")) for text in said if text.replace(",", ".").replace(".", "", 1).isdigit()]
    assert len(clocks) == 2 and clocks[0] >= .35 and clocks[1] - clocks[0] >= .35, said     # игровое время после каждого Delay: по 0,4 с
    assert said.index("ВСЁ") > max(index for index, text in enumerate(said) if text.replace(",", ".").replace(".", "", 1).isdigit()), said   # «ВСЁ» — после последнего
    assert said.count("Gate") == 2, said                               # второй элемент цикла и датчик касания после Delay (Other помнится)
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_call_method_of_other_objects_logic(game, tmp_path):        # noqa: F811
    """Её 11.12 (пункт 5): CallOn — метод логики ДРУГОГО объекта, два значения туда, результат обратно; поля той логики
    меняются по-настоящему (второй вызов видит первый). Кружки CallOn — по методу той логики, даже когда её граф закрыт."""
    win = game
    page = win.links.logic.page
    bank = {"v": node("Variable", Name="Coins", Type="float", Float=0), "m": node("Method", Name="Pay", Returns="float",
            Params=[{"Name": "Amount", "Type": "float"}, {"Name": "Bonus", "Type": "float"}]),
            "a": node("Add"), "b": node("Add"), "set": node("SetVariable", Name="Coins"), "r": node("Return"), "v2": node("Variable", Name="Coins", Type="float"),
            "1": wire("m", "Do", "set", "Do"), "2": wire("v", "Value", "a", "A"), "3": wire("m", "Amount", "a", "B"), "4": wire("a", "Result", "b", "A"),
            "5": wire("m", "Bonus", "b", "B"), "6": wire("b", "Result", "set", "Value"), "7": wire("set", "Then", "r", "Do"), "8": wire("v2", "Value", "r", "Value")}
    buyer = {"s": node("OnStart"), "f": node("FindObject", Name="Gate"), "c1": node("CallOn", Logic="Bank", Method="Pay"),
             "c2": node("CallOn", Logic="Bank", Method="Pay"), "three": node("Float", Value=3), "four": node("Float", Value=4), "say": node("Log"),
             "1": wire("s", "Do", "c1", "Do"), "2": wire("f", "Value", "c1", "Target"), "3": wire("three", "Value", "c1", "Amount"),
             "4": wire("four", "Value", "c1", "Bonus"), "5": wire("c1", "Then", "c2", "Do"), "6": wire("f", "Value", "c2", "Target"),
             "7": wire("three", "Value", "c2", "Amount"), "8": wire("four", "Value", "c2", "Bonus"), "9": wire("c2", "Then", "say", "Do"),
             "10": wire("c2", "Result", "say", "Text")}
    for name, graph in (("Bank", bank), ("Buyer", buyer)):
        (tmp_path / f"{name}.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
        win.links.logic.actions.open(tmp_path / f"{name}.pglogic")
        win.links.logic.build()
        wait(lambda name=name: name in page.status, 90000)
    call = next(node_probe for node_probe in node_probes(page.editor).values() if node_probe.kind == "CallOn")
    assert list(call.inputs) == ["Do", "Target", "Amount", "Bonus"] and "Result" in call.outputs
    assert not errors(win), errors(win)
    gate = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", gate, ["name"], "Gate")
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    for target, comp in ((gate, "Bank"), (pony, "Buyer")):
        win.doc.select("scene", [target])
        win.inspector.show_section("scene")
        win.inspector.add_component(comp)
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any(x.strip() == "14" for _l, x in win.lines), 20000)          # 0+3+4 = 7, потом 7+3+4 = 14
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_own_types_enum_struct_map(game, tmp_path):        # noqa: F811
    """Её 11.12 (пункт 6): своё перечисление, структура и словарь в одном графе — собирается и работает в игре;
    перечисление в «Свойствах» объекта — список. Типы делаются на панели «Свои типы» справа от графа."""
    from pg_editor.core.logic import types as logic_types
    win = game
    page = win.links.logic.page
    root = win.workspace.project
    for name, data in (("State", {"kind": "enum", "values": ["Idle", "Walk"]}), ("Stats", {"kind": "struct", "fields": [{"Name": "Health", "Type": "float"}]})):
        logic_types.save(tmp_path / "Logic" / f"{name}.pgtype", data)
    page.types.refresh()
    assert len(page.types.paths) == 2
    page.types.choose(page.types.paths[1])                            # Stats: добавила поле Name — файл и C# следом
    page.types.write("struct", [{"Name": "Health", "Type": "float"}, {"Name": "Name", "Type": "Text"}])
    assert logic_types.members("Stats") == [("Health", "float"), ("Name", "Text")]
    graph = {"s": node("OnStart"), "mode": node("Variable", Name="Mode", Type="State"), "me": node("Variable", Name="Me", Type="Stats"),
             "map": node("Variable", Name="Scores", Type="Text→float"), "walk": node("EnumValue", Type="State", Value="Walk"),
             "setmode": node("SetVariable", Name="Mode"), "eq": node("Equals"), "br": node("Branch"),
             "make": node("Make", Type="Stats"), "five": node("Float", Value=5), "rose": node("Text", Value="Rose"),
             "setme": node("SetVariable", Name="Me"), "seven": node("Float", Value=7), "member": node("SetMember", Name="Me", Member="Health"),
             "put": node("MapSet", Name="Scores", Key="a"), "three": node("Float", Value=3), "get": node("MapGet", Name="Scores", Key="a"),
             "split": node("Split", Type="Stats"), "add": node("Add"), "say": node("Log"), "say2": node("Log"), "split2": node("Split", Type="Stats"),
             "1": wire("s", "Do", "setmode", "Do"), "2": wire("walk", "Value", "setmode", "Value"), "3": wire("setmode", "Then", "br", "Do"),
             "4": wire("mode", "Value", "eq", "A"), "5": wire("walk", "Value", "eq", "B"), "6": wire("eq", "Result", "br", "If"),
             "7": wire("br", "True", "setme", "Do"), "8": wire("five", "Value", "make", "Health"), "9": wire("rose", "Value", "make", "Name"),
             "10": wire("make", "Value", "setme", "Value"), "11": wire("setme", "Then", "member", "Do"), "12": wire("seven", "Value", "member", "Value"),
             "13": wire("member", "Then", "put", "Do"), "14": wire("three", "Value", "put", "Value"), "15": wire("put", "Then", "say", "Do"),
             "16": wire("me", "Value", "split", "Value"), "17": wire("split", "Health", "add", "A"), "18": wire("get", "Value", "add", "B"),
             "19": wire("add", "Result", "say", "Text"), "20": wire("say", "Then", "say2", "Do"), "21": wire("me", "Value", "split2", "Value"),
             "22": wire("split2", "Name", "say2", "Text")}
    (tmp_path / "Typed.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Typed.pglogic")
    make = next(node_probe for node_probe in node_probes(page.editor).values() if node_probe.kind == "Make")
    assert list(make.inputs) == ["Health", "Name"]                     # кружок на каждое поле структуры
    win.links.logic.build()
    wait(lambda: "Typed" in page.status, 90000)
    assert not errors(win), errors(win)
    mode = next(field for field in schema.COMPONENTS["Typed"] if field.name == "Mode")
    assert mode.kind == "enum" and list(mode.options) == ["Idle", "Walk"]          # в «Свойствах» — список
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Typed")
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any(x.strip() == "Rose" for _l, x in win.lines), 20000)
    said = [x.strip() for _l, x in win.lines]
    assert "10" in said, said[-10:]                                    # Health 5 → 7 (SetMember) + 3 из словаря
    assert not errors(win), errors(win)
    win.play.stop()
    assert root


@built
def test_while_and_break_with_delay_and_long_loop(game, tmp_path):        # noqa: F811
    """While с Delay — по шагам; Break в цикле с Delay — сразу в Completed; ForLoop на 500 кругов, где Delay только на
    одном: место объекта не теряется (каждый круг сдвигает на 1), стек не переполняется (кругов подряд — не больше 50)."""
    win = game
    page = win.links.logic.page
    counter = {"s": node("OnStart"), "n": node("Variable", Name="N", Type="float", Float=0), "loop": node("While"), "less": node("Compare", Op="<", B=3),
               "add": node("Add", B=1), "set": node("SetVariable", Name="N"), "say": node("Log"), "wait": node("Delay", Duration=0.05),
               "end": node("Log", Text="WHILE END"),
               "1": wire("s", "Do", "loop", "Do"), "2": wire("n", "Value", "less", "A"), "3": wire("less", "Result", "loop", "If"),
               "4": wire("loop", "Body", "set", "Do"), "5": wire("n", "Value", "add", "A"), "6": wire("add", "Result", "set", "Value"),
               "7": wire("set", "Then", "say", "Do"), "8": wire("n", "Value", "say", "Text"), "9": wire("say", "Then", "wait", "Do"),
               "10": wire("loop", "Completed", "end", "Do")}
    breaker = {"s": node("OnStart"), "list": node("Variable", Name="Steps", Type="float[]"), "each": node("ForEach"), "big": node("Compare", Op=">=", B=3),
               "br": node("Branch"), "stop": node("Break"), "say": node("Log"), "b": node("Text", Value="b"), "cat": node("Add"),
               "wait": node("Delay", Duration=0.05), "end": node("Log", Text="BREAK END"),
               "1": wire("s", "Do", "each", "Do"), "2": wire("list", "Value", "each", "Array"), "3": wire("each", "Body", "br", "Do"),
               "4": wire("each", "Item", "big", "A"), "5": wire("big", "Result", "br", "If"), "6": wire("br", "True", "stop", "Do"),
               "7": wire("br", "False", "say", "Do"), "8": wire("b", "Value", "cat", "A"), "9": wire("each", "Item", "cat", "B"),
               "10": wire("cat", "Result", "say", "Text"), "11": wire("say", "Then", "wait", "Do"), "12": wire("each", "Completed", "end", "Do")}
    runner = {"s": node("OnStart"), "home": node("SetPosition"), "zero": node("Vector3"), "loop": node("ForLoop", First=1, Last=500),
              "last": node("Compare", Op="==", B=250), "br": node("Branch"), "wait": node("Delay", Duration=0.05),
              "step": node("SetPosition"), "here": node("Position"), "one": node("Vector3", X=1), "plus": node("Add"),
              "far": node("Distance"), "here2": node("Position"), "say": node("Log"),
              "1": wire("s", "Do", "home", "Do"), "2": wire("zero", "Value", "home", "Position"), "3": wire("home", "Then", "loop", "Do"),
              "4": wire("loop", "Body", "br", "Do"), "5": wire("loop", "Index", "last", "A"), "6": wire("last", "Result", "br", "If"),
              "7": wire("br", "True", "wait", "Do"), "8": wire("br", "False", "step", "Do"), "9": wire("here", "Value", "plus", "A"),
              "10": wire("one", "Value", "plus", "B"), "11": wire("plus", "Result", "step", "Position"), "12": wire("loop", "Completed", "say", "Do"),
              "13": wire("here2", "Value", "far", "A"), "14": wire("zero", "Value", "far", "B"), "15": wire("far", "Result", "say", "Text")}
    for name, graph in (("Counter", counter), ("Breaker", breaker), ("Runner", runner)):
        (tmp_path / f"{name}.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
        win.links.logic.actions.open(tmp_path / f"{name}.pglogic")
        win.links.logic.build()
        wait(lambda name=name: name in page.status, 90000)
    assert not errors(win), errors(win)
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    box = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", box, ["components", "Collider", "IsTrigger"], True)
    for target, comps in ((pony, ("Counter", "Breaker")), (box, ("Runner",))):
        win.doc.select("scene", [target])
        win.inspector.show_section("scene")
        for comp in comps:
            win.inspector.add_component(comp)
    win.doc.patch("x", "scene", pony, ["components", "Breaker", "Steps"], [{"Value": number} for number in (1, 2, 3, 4, 5)])
    win.doc.select("scene", [])
    play(win)
    wait(lambda: {"WHILE END", "BREAK END"} <= {x.strip() for _l, x in win.lines} and
         any(x.strip().replace(",", ".").replace(".", "", 1).isdigit() and float(x.strip().replace(",", ".")) > 100 for _l, x in win.lines), 20000)
    said = [x.strip() for _l, x in win.lines]
    assert [text for text in said if text in ("1", "2", "3", "WHILE END")] == ["1", "2", "3", "WHILE END"], said[-20:]
    assert [text for text in said if text.startswith("b") or text == "BREAK END"] == ["b1", "b2", "BREAK END"], said[-20:]
    far = next(float(text.replace(",", ".")) for text in said if text.replace(",", ".").replace(".", "", 1).isdigit() and float(text.replace(",", ".")) > 100)
    assert abs(far - 499) < .01, far                                    # 500 кругов, на одном ждали: сдвигов — 499
    assert not errors(win), errors(win)
    win.play.stop()


def test_rename_own_type_and_enum_value_follows_everywhere(project, tmp_path, monkeypatch):     # noqa: F811
    """Переименовала тип на панели «Свои типы»: переменные, Make, параметры методов в открытом графе (Ctrl+Z), закрытый граф
    на диске и поле другой структуры — следом; значение перечисления — в EnumValue. Метод со своим типом собирается."""
    from pg_editor.core.logic import files as logic_files
    from pg_editor.core.logic import types as logic_types
    win = project
    page = win.links.logic.page
    logic_types.save(tmp_path / "Logic/Mood.pgtype", {"kind": "enum", "values": ["Calm", "Angry"]})
    logic_types.save(tmp_path / "Logic/Stats.pgtype", {"kind": "struct", "fields": [{"Name": "Feel", "Type": "Mood"}]})
    open_graph = {"v": node("Variable", Name="Now", Type="Mood"), "e": node("EnumValue", Type="Mood", Value="Angry"),
                  "m": node("Method", Name="Cheer", Params=[{"Name": "Was", "Type": "Mood"}], Returns="Mood"),
                  "r": node("Return"), "1": wire("m", "Do", "r", "Do"), "2": wire("e", "Value", "r", "Value")}
    closed = {"v": node("Variable", Name="Later", Type="Mood")}
    (tmp_path / "Open.pglogic").write_text(json.dumps({"format": 1, "nodes": open_graph}))
    (tmp_path / "Closed.pglogic").write_text(json.dumps({"format": 1, "nodes": closed}))
    win.links.logic.actions.open(tmp_path / "Open.pglogic")
    page.types.refresh()
    page.types.choose(page.types.paths[0])                            # Mood
    page.types.rename("Feeling")
    of = {record["type"]: record["values"] for record in win.doc.data["logic"].values() if record.get("file") == "Open.pglogic" and record["type"] != "link"}
    assert of["Variable"]["Type"] == "Feeling" and of["EnumValue"]["Type"] == "Feeling"
    assert of["Method"]["Params"][0]["Type"] == "Feeling" and of["Method"]["Returns"] == "Feeling"
    on_disk = logic_files.load(tmp_path / "Closed.pglogic")
    assert next(iter(on_disk.values()))["values"]["Type"] == "Feeling"
    assert logic_types.load(tmp_path / "Logic/Stats.pgtype")["fields"][0]["Type"] == "Feeling"
    assert (tmp_path / "Scripts/Logic/Feeling.cs").exists() and not (tmp_path / "Scripts/Logic/Mood.cs").exists()
    page.types.choose(page.types.paths[0])                            # Feeling: Angry → Furious
    page.types.write("enum", [{"Name": "Calm"}, {"Name": "Furious"}])
    of = {record["type"]: record["values"] for record in win.doc.data["logic"].values() if record.get("file") == "Open.pglogic" and record["type"] != "link"}
    assert of["EnumValue"]["Value"] == "Furious"
    win.doc.undo.undo()                                               # отмена — значение назад
    assert next(record for record in win.doc.data["logic"].values() if record.get("type") == "EnumValue")["values"]["Value"] == "Angry"
    from pg_editor.engine.logic_compiler import LogicCompiler
    code = LogicCompiler({key: value for key, value in win.doc.data["logic"].items() if value.get("file") == "Open.pglogic"}, "Open").code()
    assert "public Feeling Cheer(ObjectLink self, Feeling arg_Was)" in code


@built
def test_save_and_load_game_from_logic(game, tmp_path):        # noqa: F811
    """Её 11.12 (сохранение партии): первая игра — сохранения нет: сдвинула пони, Count = 7, SaveGame. Вторая — сохранение
    есть: LoadGame — Count снова 7 (в сцене 0) и пони там, где была при сохранении."""
    win = game
    page = win.links.logic.page
    graph = {"s": node("OnStart"), "has": node("HasSave"), "br": node("Branch"), "load": node("LoadGame"), "count": node("Variable", Name="Count", Type="float", Float=0),
             "say": node("Log"), "set": node("SetVariable", Name="Count", Value=7), "away": node("SetPosition"), "spot": node("Vector3", X=3, Y=.5, Z=2),
             "save": node("SaveGame"), "done": node("Log", Text="SAVED"), "where": node("Position"), "say2": node("Log"),
             "1": wire("s", "Do", "br", "Do"), "2": wire("has", "Result", "br", "If"), "3": wire("br", "True", "load", "Do"), "4": wire("load", "Then", "say", "Do"),
             "5": wire("count", "Value", "say", "Text"), "6": wire("br", "False", "set", "Do"), "7": wire("set", "Then", "away", "Do"),
             "8": wire("spot", "Value", "away", "Position"), "9": wire("away", "Then", "save", "Do"), "10": wire("save", "Then", "done", "Do"),
             "11": wire("say", "Then", "say2", "Do"), "12": wire("where", "Value", "say2", "Text")}
    (tmp_path / "Saver.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Saver.pglogic")
    win.links.logic.build()
    wait(lambda: "Saver" in page.status, 90000)
    assert not errors(win), errors(win)
    box = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", box, ["components", "Collider", "IsTrigger"], True)
    win.doc.select("scene", [box])
    win.inspector.show_section("scene")
    win.inspector.add_component("Saver")
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any(x.strip() == "SAVED" for _l, x in win.lines), 20000)
    win.play.stop()
    wait(lambda: not win.play.playing, 20000)
    play(win)
    wait(lambda: any(x.strip() == "7" for _l, x in win.lines), 20000)                   # Count из сохранения
    said = [x.strip() for _l, x in win.lines]
    place = said[said.index("7") + 1]
    assert place.startswith("<3") and "2>" in place, place                               # место — тоже из сохранения
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_cells_light_up_without_a_marker_model(game, tmp_path):        # noqa: F811
    """ROADMAP (подсветка клеток не смотрена): Marker не задан — клетки хода подсвечиваются встроенным квадратом цвета
    MarkerMaterial. Видно в окне игры: красного стало много, а без ShowCells его нет."""
    from PyQt6.QtGui import QColor
    win = game
    page = win.links.logic.page
    (tmp_path / "Mark.pgmat").write_text(json.dumps({"Color": "#ff0000", "Emission": "#ff0000", "EmissionPower": 3}))
    graph = {"s": node("OnStart"), "me": node("Self"), "cells": node("ReachableCells", Steps=2), "show": node("ShowCells"),
             "1": wire("s", "Do", "show", "Do"), "2": wire("me", "Value", "cells", "From"), "3": wire("me", "Value", "cells", "Who"),
             "4": wire("cells", "Value", "show", "Places")}
    (tmp_path / "Glow.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Glow.pglogic")
    win.links.logic.build()
    wait(lambda: "Glow" in page.status, 90000)
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    spot = win.doc.data["scene"][pony]["components"]["Transform"]["Position"]
    board = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", board, ["components", "Transform", "Position"], [spot[0] - 5, 0, spot[2] - 5])     # клетки — на высоте сетки
    win.doc.patch("x", "scene", board, ["components", "Transform", "Scale"], [.1, .1, .1])
    win.doc.patch("x", "scene", board, ["components", "GridMap"], {"Width": 10, "Height": 10, "MarkerMaterial": "Mark.pgmat"})

    def red(image):
        return sum(1 for x in range(0, image.width(), 4) for y in range(0, image.height(), 4)
                   if (color := QColor(image.pixel(x, y))).red() > 180 and color.green() < 90 and color.blue() < 90)
    play(win)
    wait(lambda: win.game_view.image is not None, 20000)
    pause(500)
    before = red(win.game_view.image)
    win.play.stop()
    wait(lambda: not win.play.playing, 20000)
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Glow")
    win.doc.select("scene", [])
    play(win)
    wait(lambda: red(win.game_view.image) > before + 40, 20000)
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_fog_of_war_covers_what_is_not_seen(game, tmp_path):        # noqa: F811
    """Туман войны: ShowFog(VisibleCells(Self, 2)) — всё поле, кроме видимого вокруг пони, накрыто FogMaterial (тёмно-синим)."""
    from PyQt6.QtGui import QColor
    win = game
    page = win.links.logic.page
    (tmp_path / "Fog.pgmat").write_text(json.dumps({"Color": "#0000ff", "Emission": "#0000ff", "EmissionPower": 3}))
    graph = {"s": node("OnStart"), "me": node("Self"), "seen": node("VisibleCells", Radius=2), "fog": node("ShowFog"),
             "1": wire("s", "Do", "fog", "Do"), "2": wire("me", "Value", "seen", "From"), "3": wire("seen", "Value", "fog", "Visible")}
    (tmp_path / "Mist.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Mist.pglogic")
    win.links.logic.build()
    wait(lambda: "Mist" in page.status, 90000)
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    spot = win.doc.data["scene"][pony]["components"]["Transform"]["Position"]
    board = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", board, ["components", "Transform", "Position"], [spot[0] - 5, 0, spot[2] - 5])
    win.doc.patch("x", "scene", board, ["components", "Transform", "Scale"], [.1, .1, .1])
    win.doc.patch("x", "scene", board, ["components", "GridMap"], {"Width": 10, "Height": 10, "FogMaterial": "Fog.pgmat"})
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Mist")
    win.doc.select("scene", [])

    def blue(image):
        return sum(1 for x in range(0, image.width(), 4) for y in range(0, image.height(), 4)
                   if (color := QColor(image.pixel(x, y))).blue() > 180 and color.red() < 90 and color.green() < 90)
    play(win)
    wait(lambda: win.game_view.image is not None and blue(win.game_view.image) > 300, 20000)
    image = win.game_view.image
    near = QColor(image.pixel(image.width() // 2, int(image.height() * .62)))      # прямо перед пони — видно, тумана нет
    assert not (near.blue() > 180 and near.red() < 90), near.getRgb()
    image.save(str(tmp_path / "fog.png"))
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_wires_convert_types_in_game(game, tmp_path):        # noqa: F811
    """Её 12.12 («конвертации нет вообще»): число в переменную-текст, текст в число, галочка в математику, Y из вектора —
    собирается и считает в игре."""
    win = game
    page = win.links.logic.page
    graph = {"s": node("OnStart"), "label": node("Variable", Name="Label", Type="Text", Text=""), "set": node("SetVariable", Name="Label"),
             "pi": node("Float", Value=3.25), "show": node("Log"), "num": node("ToNumber", Text="1,5"), "flag": node("Bool", Value=True),
             "add": node("Add"), "add2": node("Add"), "show2": node("Log"), "split": node("SplitVector"), "v": node("Vector3", X=1, Y=4, Z=2),
             "txt": node("ToText", Digits=1), "show3": node("Log"), "label2": node("Variable", Name="Label", Type="Text"),
             "1": wire("s", "Do", "set", "Do"), "2": wire("pi", "Value", "set", "Value"), "3": wire("set", "Then", "show", "Do"),
             "4": wire("label2", "Value", "show", "Text"), "5": wire("show", "Then", "show2", "Do"), "6": wire("num", "Value", "add", "A"),
             "7": wire("flag", "Value", "add", "B"), "8": wire("add", "Result", "add2", "A"), "9": wire("v", "Value", "split", "Vector"),
             "10": wire("split", "Y", "add2", "B"), "11": wire("add2", "Result", "txt", "Value"), "12": wire("txt", "Text", "show2", "Text"),
             "13": wire("show2", "Then", "show3", "Do"), "14": wire("flag", "Value", "show3", "Text")}
    (tmp_path / "Convert.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Convert.pglogic")
    view = page.editor.edits
    ids = {value["type"]: key for key, value in win.doc.data["logic"].items() if value.get("file") == "Convert.pglogic" and value["type"] != "link"}
    assert view.connect(ids["Float"], "Value", ids["ToNumber"], "Text")      # число к тексту тянется: теперь «3,25» вместо «1,5»
    win.links.logic.build()
    wait(lambda: "Convert" in page.status, 90000)
    assert not errors(win), errors(win)
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Convert")
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any(x.strip() == "True" for _l, x in win.lines), 20000)
    said = [x.strip() for _l, x in win.lines]
    assert said[-3] in ("3,25", "3.25"), said[-5:]                       # число → в переменную-текст
    assert said[-2] in ("8,3", "8.3"), said[-5:]                         # 3,25 + галочка (1) + Y (4) = 8,25 — одним знаком 8,3
    assert not errors(win), errors(win)
    win.play.stop()


def test_node_search_finds_by_english_words_and_category(win):
    """Её 12.12: по слову «интерфейс» узел проверки не находился — в русском редакторе «interface» не находил
    DoesImplement: искалось только по имени и подписи на языке редактора."""
    groups = run(win, "graph_node_list", section="logic")          # то, по чему ищет окошко поиска узлов (NodeSearch.cs)
    entries = {name: f"{name} {caption} {words}".casefold() for _category, inside in groups for name, caption, words in inside}
    found = lambda text: {name for name, where in entries.items() if text.casefold() in where}      # noqa: E731
    assert {"DoesImplementInterface", "Implements", "SendMessage"} <= found("interface")
    assert {"DoesImplementInterface", "SendMessage"} <= found("интерфейс")
    assert "DoesImplementInterface" in found("Interfaces")                       # и по категории
    assert "HasComponent" in found("GetComponent")


def test_old_does_implement_node_opens_under_new_name(tmp_path):
    """Её 12.12: DoesImplement → DoesImplementInterface. Её старые графы открываются, провода целы."""
    from pg_editor.core.logic import files as logic_files
    graph = {"d": node("DoesImplement", Interface="IUse"), "b": node("Branch"), "1": wire("d", "Result", "b", "If")}
    (tmp_path / "Old.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    nodes = logic_files.load(tmp_path / "Old.pglogic")
    assert nodes["d"]["type"] == "DoesImplementInterface" and nodes["d"]["values"]["Interface"] == "IUse" and "1" in nodes


def test_implements_node_shows_interface_and_its_methods(project, tmp_path):        # noqa: F811
    """Её 12.12: «как реализовать интерфейс, если Implements не имеет ни одного порта и названия»: на узле — имя интерфейса
    и его методы; нарисованный узлом Method — галочкой, ненарисованный — подсказкой."""
    from pg_editor.core.logic import interfaces as logic_interfaces
    win, page = project, project.links.logic.page
    logic_interfaces.save(tmp_path / "Logic/IDamageable.pginterface", [{"Name": "TakeDamage", "Takes": "float"}, {"Name": "Heal", "Takes": "float"}])
    logic_interfaces.all_in(tmp_path)
    graph = {"i": node("Implements", Interface="IDamageable"), "m": node("Method", Name="TakeDamage")}
    (tmp_path / "Enemy.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Enemy.pglogic")
    items = win.doc.data["logic"]
    implements = lambda: next(node_record for node_record in page.editor.state()["nodes"] if node_record["type"] == "Implements")      # noqa: E731
    done = lambda: [drawn for _text, drawn in implements()["notes"]]               # noqa: E731  строки «метод нарисован / нет» в узле
    assert implements()["title"].startswith("IDamageable") and done() == [True, False]
    assert "TakeDamage" in implements()["notes"][0][0] and "Heal" in implements()["notes"][1][0]
    method = next(item_key for item_key, item in items.items() if item.get("type") == "Method")
    win.doc.patch("x", "logic", method, ["values", "Name"], "Heal")                  # нарисовала другой метод
    assert done() == [False, True]


@built
def test_merge_waits_for_every_input_in_game(game, tmp_path):        # noqa: F811
    """Её 12.12: «Merge и правда нужен» (как AndMerge в её Story Graph): дальше — только когда пришли оба входа."""
    from PyQt6.QtWidgets import QApplication
    win = game
    graph = {"s": node("OnStart"), "q": node("Sequence"), "d": node("Delay", Duration=.4), "m": node("Merge"),
             "early": node("Log", Text="MERGE A"), "l": node("Log", Text="MERGE BOTH"), "x": node("Move", By=[0, 1, 0]),
             "1": wire("s", "Do", "q", "Do"), "2": wire("q", "First", "early", "Do"), "3": wire("early", "Then", "m", "A"),
             "4": wire("q", "Then", "d", "Do"), "5": wire("d", "Completed", "m", "B"), "6": wire("m", "Completed", "l", "Do"),
             "7": wire("l", "Then", "x", "Do")}
    (tmp_path / "Both.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Both.pglogic")
    page = win.links.logic.page
    win.links.logic.build()
    wait(lambda: "Both" in page.status, 90000)
    assert not errors(win), errors(win)
    code = (tmp_path / "Scripts/Logic/Both.cs").read_text()
    assert code.count("public void PgLater_") == 2 and "pgMerge_" in code         # продолжение Merge — один метод
    cube = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [cube])
    win.inspector.show_section("scene")
    win.inspector.add_component("Both")
    play(win)
    wait(lambda: any("MERGE A" in x for _l, x in win.lines), 20000)
    assert not any("MERGE BOTH" in x for _l, x in win.lines)                     # B ещё не пришёл — ждёт
    wait(lambda: any("MERGE BOTH" in x for _l, x in win.lines), 20000)
    QApplication.processEvents()
    assert sum("MERGE BOTH" in x for _l, x in win.lines) == 1
    assert not errors(win), errors(win)
    win.play.stop()


BANK = """using PG;

public static class Bank
{
    [LogicNode("Money", "pay a sum")]
    public static void Pay(ObjectLink who, int sum) => Debug.Log($"PAY {sum}");

    [LogicNode]
    public static float Twice(float x) => x * 2;

    [LogicNode]
    public static void Odd(System.DateTime when) { }
}
"""


@built
def test_project_nodes_from_csharp_in_game(game, tmp_path):        # noqa: F811
    """Её 12.12: «можно ли делать кастомные ноды для отдельного проекта» — метод с [LogicNode] в скрипте проекта
    становится узлом: void — действие (Do → Then), с результатом — значение. Неподходящий — предупреждение."""
    from pg_editor.core import schema
    from pg_editor.app.graph_search import meaning
    win = game
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Bank.cs").write_text(BANK)
    win.play.build()
    wait(lambda: not win.play.building, 90000)
    assert not errors(win), errors(win)
    logic = schema.GRAPHS["logic"]
    assert logic["Bank.Pay"].category == "Money" and set(logic["Bank.Pay"].inputs) == {"Do", "who", "sum"}
    assert logic["Bank.Twice"].outputs == {"Result": "float"} and meaning("Bank.Pay") == "pay a sum"
    assert "Bank.Odd" not in logic and any("Bank.Odd" in x for _l, x in win.lines)          # неподходящий — в «Консоли»
    graph = {"s": node("OnStart"), "p": node("Bank.Pay"), "t": node("Bank.Twice", x=21),
             "1": wire("s", "Do", "p", "Do"), "2": wire("t", "Result", "p", "sum")}
    (tmp_path / "Pays.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Pays.pglogic")
    page = win.links.logic.page
    win.links.logic.build()
    wait(lambda: "Pays" in page.status, 90000)
    assert not errors(win), errors(win)
    cube = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [cube])
    win.inspector.show_section("scene")
    win.inspector.add_component("Pays")
    play(win)
    wait(lambda: any("PAY 42" in x for _l, x in win.lines), 20000)
    assert not errors(win), errors(win)
    win.play.stop()


def test_graph_with_a_removed_project_node_still_opens(tmp_path):
    """Метод [LogicNode] удалили — граф открывается, узел-пустышка держит провода, сборка говорит, чего нет."""
    from pg_editor.core.logic import files as logic_files
    graph = {"s": node("OnStart"), "g": node("Bank.Gone"), "l": node("Log"), "1": wire("s", "Do", "g", "Do"), "2": wire("g", "Then", "l", "Do")}
    (tmp_path / "Old.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    nodes = logic_files.load(tmp_path / "Old.pglogic")
    assert nodes["g"]["type"] == "Bank.Gone" and {"1", "2"} <= set(nodes)
    from pg_editor.engine.logic_compiler import LogicCompiler
    logic_compiler = LogicCompiler(nodes, "Old")
    logic_compiler.code()
    assert any("Bank.Gone" in problem and "LogicNode" in problem for problem in logic_compiler.problems)


@built
def test_file_nodes_in_game(game, tmp_path):        # noqa: F811
    """Её 12.12: «ноды для работы с файлами, как WriteAllText». Файлы — только в папке игры; путь наружу — предупреждение."""
    win = game
    graph = {"s": node("OnStart"), "w": node("WriteFile", Path="notes/day.txt", Text="Hello"),
             "a": node("AppendFile", Path="notes/day.txt", Text=" World"), "r": node("ReadFile", Path="notes/day.txt"),
             "l": node("Log"), "e": node("FileExists", Path="notes/day.txt"), "le": node("Log"),
             "n": node("ListFiles", Folder="notes"), "c": node("Length"), "lc": node("Log"),
             "bad": node("WriteFile", Path="../../evil.txt", Text="x"),
             "1": wire("s", "Do", "w", "Do"), "2": wire("w", "Then", "a", "Do"), "3": wire("a", "Then", "l", "Do"),
             "4": wire("r", "Text", "l", "Text"), "5": wire("l", "Then", "le", "Do"), "6": wire("e", "Result", "le", "Text"),
             "7": wire("le", "Then", "bad", "Do"), "8": wire("bad", "Then", "lc", "Do"), "9": wire("n", "Names", "c", "Array"),
             "10": wire("c", "Result", "lc", "Text")}
    (tmp_path / "Notes.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Notes.pglogic")
    page = win.links.logic.page
    win.links.logic.build()
    wait(lambda: "Notes" in page.status, 90000)
    assert not errors(win), errors(win)
    cube = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [cube])
    win.inspector.show_section("scene")
    win.inspector.add_component("Notes")
    play(win)
    wait(lambda: any("вне папки игры" in x for _l, x in win.lines), 20000)
    heard = [x for _l, x in win.lines]
    assert any("Hello World" in x for x in heard) and any(x.strip().endswith("True") for x in heard), heard
    written = list(tmp_path.parent.rglob("Files/notes/day.txt")) + list(tmp_path.rglob("Files/notes/day.txt"))
    assert written and written[0].read_text() == "Hello World"
    assert not list(tmp_path.parent.parent.rglob("evil.txt"))                          # наружу — не записано
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_json_with_files_in_game(game, tmp_path):        # noqa: F811
    """Её 12.12: «а JsonUtility можем?» — структура → ToJson → файл → ReadFile → FromJson → поле обратно."""
    from pg_editor.core.logic import types as logic_types
    win = game
    page = win.links.logic.page
    logic_types.save(tmp_path / "Logic/Stats.pgtype", {"kind": "struct", "fields": [{"Name": "Health", "Type": "float"}, {"Name": "Name", "Type": "Text"}]})
    page.types.refresh()
    graph = {"s": node("OnStart"), "make": node("Make", Type="Stats"), "hp": node("Float", Value=42), "nm": node("Text", Value="Pony"),
             "tj": node("ToJson", Pretty=True), "w": node("WriteFile", Path="stats.json"), "r": node("ReadFile", Path="stats.json"),
             "fj": node("FromJson", Type="Stats"), "split": node("Split", Type="Stats"), "l": node("Log"), "l2": node("Log"),
             "1": wire("hp", "Value", "make", "Health"), "2": wire("nm", "Value", "make", "Name"), "3": wire("make", "Value", "tj", "Value"),
             "4": wire("s", "Do", "w", "Do"), "5": wire("tj", "Text", "w", "Text"), "6": wire("w", "Then", "l", "Do"),
             "7": wire("r", "Text", "fj", "Text"), "8": wire("fj", "Value", "split", "Value"), "9": wire("split", "Name", "l", "Text"),
             "10": wire("l", "Then", "l2", "Do"), "11": wire("split", "Health", "l2", "Text")}
    (tmp_path / "Saver.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Saver.pglogic")
    win.links.logic.build()
    wait(lambda: "Saver" in page.status, 90000)
    assert not errors(win), errors(win)
    cube = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [cube])
    win.inspector.show_section("scene")
    win.inspector.add_component("Saver")
    play(win)
    wait(lambda: any(x.strip() == "42" for _l, x in win.lines), 20000)
    assert any(x.strip() == "Pony" for _l, x in win.lines)
    written = list(tmp_path.parent.rglob("Files/stats.json")) + list(tmp_path.rglob("Files/stats.json"))
    assert written and '"Health": 42' in written[0].read_text()                   # Pretty — с отступами
    assert not errors(win), errors(win)
    win.play.stop()


def test_empty_choice_says_where_to_make_it(project, tmp_path):        # noqa: F811
    """Её 12.12: «Make — список ничего не показывает»: своих структур не было, а поле молчало."""
    from pg_editor.core.logic import types as logic_types
    from pg_editor.widgets.choice_field import ChoiceEditor
    win, page = project, project.links.logic.page
    logic_types.all_in(tmp_path)
    (tmp_path / "Mk.pglogic").write_text(json.dumps({"format": 1, "nodes": {"m": node("Make")}}))
    win.links.logic.actions.open(tmp_path / "Mk.pglogic")
    make = next(key for key, value in win.doc.data["logic"].items() if value.get("type") == "Make")
    win.tabs.setCurrentWidget(page.editor.host)
    win.doc.select("logic", [make])
    win.inspector.show_section("logic")
    editor = next(field_editor for _p, field_editor in editors(win) if isinstance(field_editor, ChoiceEditor))
    assert "＋ Структура" in editor.box.lineEdit().placeholderText()
    logic_types.save(tmp_path / "Logic/Stats.pgtype", {"kind": "struct", "fields": [{"Name": "Health", "Type": "float"}]})
    page.types.refresh()
    editor.box.showPopup()
    assert editor.known() == ["Stats"] and not editor.box.lineEdit().placeholderText()
    editor.box.hidePopup()


PONY = """using System.Numerics;

namespace Game.Data
{
    public enum Mood { Calm, Angry }

    public struct Pony
    {
        public string Name;
        public int Level;
        public Mood Mood;
        public Vector3 Home;
    }
}
"""


@built
def test_struct_and_enum_from_scripts_in_logic(game, tmp_path):        # noqa: F811
    """Её 12.12: «а я что, другие штуки из кода не смогу использовать?» — public struct и enum из скриптов проекта
    стоят в списках типов «Логики» рядом со «Своими типами»: Make, Split, EnumValue, ToJson."""
    from pg_editor.core.logic import types as logic_types
    win = game
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Pony.cs").write_text(PONY)
    win.play.build()
    wait(lambda: not win.play.building, 90000)
    assert not errors(win), errors(win)
    assert "Pony" in logic_types.structs() and "Mood" in logic_types.enums()
    assert ("Level", "int") in logic_types.members("Pony")
    graph = {"s": node("OnStart"), "make": node("Make", Type="Pony"), "nm": node("Text", Value="Pony"), "lv": node("Float", Value=7),
             "md": node("EnumValue", Type="Mood", Value="Angry"), "tj": node("ToJson"), "l": node("Log"),
             "1": wire("nm", "Value", "make", "Name"), "2": wire("lv", "Value", "make", "Level"), "3": wire("md", "Value", "make", "Mood"),
             "4": wire("make", "Value", "tj", "Value"), "5": wire("s", "Do", "l", "Do"), "6": wire("tj", "Text", "l", "Text")}
    (tmp_path / "UsePony.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "UsePony.pglogic")
    page = win.links.logic.page
    win.links.logic.build()
    wait(lambda: "UsePony" in page.status, 90000)
    assert not errors(win), errors(win)
    assert "using Game.Data;" in (tmp_path / "Scripts/Logic/UsePony.cs").read_text()
    cube = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [cube])
    win.inspector.show_section("scene")
    win.inspector.add_component("UsePony")
    play(win)
    wait(lambda: any('"Level":7' in x for _l, x in win.lines), 20000)
    assert any('"Mood":"Angry"' in x and "Pony" in x for _l, x in win.lines)
    assert not errors(win), errors(win)
    win.play.stop()


ORPHAN = """// Собрано из графа «Логика» InterfaceTest.pglogic — правь граф, а не этот файл: он пишется заново при сохранении.
using PG;

public partial struct InterfaceTest : IComponent
{
    private object?[] PgWires() => ["w", (object)(new Value {  })];
}
"""


@built
def test_deleted_graph_does_not_block_the_build(game, tmp_path):        # noqa: F811
    """Её 12.12: удалила граф InterfaceTest — его сломанный C# остался, и скрипты больше не собирались вовсе."""
    from pg_editor.engine import logic_compiler
    win = game
    (tmp_path / "Scripts/Logic").mkdir(parents=True, exist_ok=True)
    (tmp_path / "Scripts/Logic/InterfaceTest.cs").write_text(ORPHAN)
    win.play.build()
    wait(lambda: not win.play.building, 90000)
    assert not errors(win), errors(win)                                           # собралось, несмотря на сломанный файл
    assert any("InterfaceTest.cs" in x and "удалён" in x for _l, x in win.lines)     # и сказано, что с ним
    from pg_editor.core import layout
    assert "InterfaceTest.cs" in (layout.library(tmp_path) / "Engine.props").read_text()       # исключён из сборки
    make = {"s": node("OnStart"), "m": node("Make"), "j": node("ToJson"), "l": node("Log"),
            "1": wire("s", "Do", "l", "Do"), "2": wire("m", "Value", "j", "Value"), "3": wire("j", "Text", "l", "Text")}
    compiler = logic_compiler.LogicCompiler(make, "Typeless")
    assert "new Value" not in compiler.code() and any("Make: не выбран тип" in problem for problem in compiler.problems)


def test_deleting_a_graph_in_project_removes_its_code(project, tmp_path, monkeypatch):        # noqa: F811
    """Удалила граф в «Проекте»: вкладка его больше не держит и не пересобирает, собранный C# — в корзину следом."""
    from PyQt6.QtCore import QFile
    from pg_editor.core.logic import files as logic_files
    win = project
    trashed = []
    monkeypatch.setattr(QFile, "moveToTrash", lambda path: (trashed.append(path), Path(path).unlink(), (True, ""))[2])
    logic_files.save(tmp_path / "Gone.pglogic", {"s": node("OnStart"), "l": node("Log"), "1": wire("s", "Do", "l", "Do")})
    win.links.logic.actions.open(tmp_path / "Gone.pglogic")
    win.workspace.save()
    code = tmp_path / "Scripts/Logic/Gone.cs"
    assert code.exists()
    (tmp_path / "Gone.pglogic").unlink()                                              # «Проект» уже убрал файл в корзину
    win.files.deleted.emit(str(tmp_path / "Gone.pglogic"))
    assert not code.exists() and str(code) in trashed
    assert "Gone.pglogic" not in win.links.logic.actions.opened
    win.workspace.save()
    assert not (tmp_path / "Gone.pglogic").exists() and not code.exists()             # сохранение их не вернуло


def _pick_from_list(box, steps=1):
    """Как она: стрелка списка, вниз, Enter."""
    from PyQt6.QtCore import QPoint, Qt
    from PyQt6.QtTest import QTest
    from PyQt6.QtWidgets import QApplication
    QTest.mouseClick(box, Qt.MouseButton.LeftButton, pos=QPoint(box.width() - 8, box.height() // 2))
    QApplication.processEvents()
    for _ in range(steps):
        QTest.keyClick(box.view(), Qt.Key.Key_Down)
    QTest.keyClick(box.view(), Qt.Key.Key_Return)
    QApplication.processEvents()


def test_dropdowns_take_the_chosen_item(project, tmp_path):        # noqa: F811
    """Её 12.12: «в старых свойствах сломались все Dropdown: Input, Type в переменной» — открытый список при возврате фокуса
    перестраивался, и выбранное сбрасывалось на первую строку."""
    win, page = project, project.links.logic.page
    (tmp_path / "V.pglogic").write_text(json.dumps({"format": 1, "nodes": {"v": node("Variable", Name="Speed", Type="float"),
                                                                           "b": node("OnButton", Action="")}}))
    win.links.logic.actions.open(tmp_path / "V.pglogic")
    items = win.doc.data["logic"]
    of = lambda kind: next(item_key for item_key, x in items.items() if x.get("type") == kind)      # noqa: E731
    win.tabs.setCurrentWidget(page.editor.host)
    win.doc.select("logic", [of("Variable")])
    win.inspector.show_section("logic")
    _pick_from_list(next(field_editor for path, field_editor in editors(win) if path[-1] == "Type").box)
    assert items[of("Variable")]["values"]["Type"] == "bool"
    actions = [action["name"] for action in sorted(win.doc.data["input"].values(), key=lambda input_action: input_action.get("order", 0))]
    win.doc.select("logic", [of("OnButton")])
    _pick_from_list(next(field_editor for path, field_editor in editors(win) if path[-1] == "Action").box, 2)
    assert items[of("OnButton")]["values"]["Action"] == actions[2], actions         # с первой строки два вниз
    light = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if "Light" in entity["components"])
    win.tabs.setCurrentIndex(0)
    win.doc.select("scene", [light])
    win.inspector.show_section("scene")
    kind = next(field_editor for path, field_editor in editors(win) if path[-1] == "Type" and "Light" in path)
    now = win.doc.data["scene"][light]["components"]["Light"]["Type"]
    _pick_from_list(kind.box)
    assert win.doc.data["scene"][light]["components"]["Light"]["Type"] != now                 # обычный список тоже


@built
def test_call_methods_of_a_project_component(game, tmp_path):        # noqa: F811
    """Её 13.12: в «Логике» нельзя выбрать тип объекта, чтобы вызвать его методы. Узлы CallComponent и CallComponentWith:
    компонент — из списка своих компонентов с открытыми методами, метод — из его методов (без значения или с одним)."""
    from pg_editor.core.logic import choices as logic_choices
    from test_play import build
    win = game
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Door.cs").write_text("""public partial struct Door : IComponent
{
    public float Angle;

    public void Open() { Angle = 90; Debug.Log("ДВЕРЬ ОТКРЫТА " + Angle); }

    public void Hurt(float amount) { Debug.Log("ДВЕРИ БОЛЬНО " + amount); }
}
""")
    build(win)
    assert schema.CALLS.get("Door", {}) == {"Open": "", "Hurt": "float"}, schema.CALLS.get("Door")
    graph = {"s": node("OnStart"), "hurt": node("CallComponentWith", Component="Door", Method="Hurt", Value=5),
             "open": node("CallComponent", Component="Door", Method="Open"),
             "1": wire("s", "Do", "hurt", "Do"), "2": wire("hurt", "Then", "open", "Do")}
    (tmp_path / "Knock.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    page = win.links.logic.page
    win.links.logic.actions.open(tmp_path / "Knock.pglogic")
    of = lambda kind: next(key for key, value in win.doc.data["logic"].items() if value.get("type") == kind)      # noqa: E731
    assert "Door" in logic_choices.options("callable", win.doc, of("CallComponent"))
    assert logic_choices.options("component_methods:none", win.doc, of("CallComponent")) == ["Open"]
    assert logic_choices.options("component_methods:value", win.doc, of("CallComponentWith")) == ["Hurt"]
    win.links.logic.build()
    wait(lambda: "Knock" in page.status, 90000)
    assert not errors(win), errors(win)
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    for name in ("Door", "Knock"):
        win.inspector.add_component(name)
    play(win)
    wait(lambda: any("ДВЕРЬ ОТКРЫТА 90" in x for _l, x in win.lines), 20000)
    heard = [x for _l, x in win.lines]
    assert any("ДВЕРИ БОЛЬНО 5" in x for x in heard), heard
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_component_typed_variable_picks_only_such_objects(game, tmp_path):        # noqa: F811
    """Её 14.12: переменная типа Light — в «Свойствах» объекта выбор только среди объектов со светом; в игре работает."""
    win = game
    graph = {"s": node("OnStart"), "lamp": node("Variable", Name="Lamp", Type="Light"), "name": node("ObjectName"), "log": node("Log"),
             "1": wire("s", "Do", "log", "Do"), "2": wire("lamp", "Value", "name", "Target"), "3": wire("name", "Value", "log", "Text")}
    (tmp_path / "Lamps.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    page = win.links.logic.page
    win.links.logic.actions.open(tmp_path / "Lamps.pglogic")
    win.links.logic.build()
    wait(lambda: "Lamps" in page.status, 90000)
    assert not errors(win), errors(win)
    lamp = next(field for field in schema.COMPONENTS["Lamps"] if field.name == "Lamp")
    assert (lamp.kind, list(lamp.options)) == ("entity", ["Light"])
    sun = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if "Light" in entity["components"])
    cube = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [cube])
    win.inspector.show_section("scene")
    win.inspector.add_component("Lamps")
    win.doc.patch("x", "scene", cube, ["components", "Lamps", "Lamp"], sun)
    win.doc.select("scene", [])
    play(win)
    name = win.doc.data["scene"][sun]["name"]
    wait(lambda: any(x.strip() == name for _l, x in win.lines), 20000)
    assert not errors(win), errors(win)
    win.play.stop()


SHOP = """
public partial struct Shop : IComponent
{
    public float Coins;

    public float Pay(float amount, int times, string note)
    {
        Coins += amount * times;
        Console.WriteLine($"PAID {note} {Coins:0}");
        return Coins;
    }

    public void Close(ObjectLink who, bool loud, Vector3 at) => Console.WriteLine($"CLOSED {who.Exists} {loud} {at.Y:0}");
}
"""


@built
def test_call_script_method_with_many_values(game, tmp_path):        # noqa: F811
    """Её 14.12: «с двумя или больше параметрами не вызвать — звучит ущербно». Любой public-метод скрипта C# — узлом CallOn:
    кружок на каждый параметр (число, целое, текст, объект, галочка, вектор), результат — обратно, поля скрипта меняются."""
    from pg_editor.core.logic import ports as logic_ports
    win = game
    page = win.links.logic.page
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Shop.cs").write_text(SHOP)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    wait(lambda: "Shop" in logic_ports.foreign, 20000)
    assert logic_ports.foreign["Shop"]["Pay"] == ([("amount", "float"), ("times", "int"), ("note", "Text")], "float", "script")
    buyer = {"s": node("OnStart"), "f": node("FindObject", Name="Gate"), "pay": node("CallOn", Logic="Shop", Method="Pay"),
             "pay2": node("CallOn", Logic="Shop", Method="Pay"), "close": node("CallOn", Logic="Shop", Method="Close"),
             "three": node("Float", Value=3), "two": node("Float", Value=2), "word": node("Text", Value="apples"), "say": node("Log"),
             "yes": node("Bool", Value=True), "up": node("Vector3", X=0, Y=7, Z=0),
             "1": wire("s", "Do", "pay", "Do"), "2": wire("f", "Value", "pay", "Target"), "3": wire("three", "Value", "pay", "amount"),
             "4": wire("two", "Value", "pay", "times"), "5": wire("word", "Value", "pay", "note"), "6": wire("pay", "Then", "pay2", "Do"),
             "7": wire("f", "Value", "pay2", "Target"), "8": wire("three", "Value", "pay2", "amount"), "9": wire("two", "Value", "pay2", "times"),
             "10": wire("word", "Value", "pay2", "note"), "11": wire("pay2", "Then", "say", "Do"), "12": wire("pay2", "Result", "say", "Text"),
             "13": wire("say", "Then", "close", "Do"), "14": wire("f", "Value", "close", "Target"), "15": wire("f", "Value", "close", "who"),
             "16": wire("yes", "Value", "close", "loud"), "17": wire("up", "Value", "close", "at")}
    (tmp_path / "Buyer.pglogic").write_text(json.dumps({"format": 1, "nodes": buyer}))
    win.links.logic.actions.open(tmp_path / "Buyer.pglogic")
    calls = [node_probe for node_probe in node_probes(page.editor).values() if node_probe.kind == "CallOn"]
    pay = next(call for call in calls if "amount" in call.inputs)
    close = next(call for call in calls if "who" in call.inputs)
    assert list(pay.inputs) == ["Do", "Target", "amount", "times", "note"] and "Result" in pay.outputs
    assert pay.inputs["times"] == "float"                                # целое — обычным числом по проводу
    assert list(close.inputs) == ["Do", "Target", "who", "loud", "at"] and "Result" not in close.outputs
    win.links.logic.build()
    wait(lambda: "Buyer" in page.status, 90000)
    assert not errors(win), errors(win)
    gate = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", gate, ["name"], "Gate")
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    for target, comp in ((gate, "Shop"), (pony, "Buyer")):
        win.doc.select("scene", [target])
        win.inspector.show_section("scene")
        win.inspector.add_component(comp)
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any(x.strip() == "CLOSED True True 7" for _l, x in win.lines), 20000)
    said = [x.strip() for _l, x in win.lines]
    assert "PAID apples 6" in said and "PAID apples 12" in said and "12" in said, said[-12:]      # второй вызов видит первый; результат вернулся
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_own_data_type_reads_a_pgdata_file(game, tmp_path):        # noqa: F811
    """Её 19.12: «сделать pgdata через логику»: «＋ Данные» на панели «Свои типы» → класс GameData; файл .pgdata этого
    класса; переменная такого типа — ссылка на файл, узел Split читает его поля, список префабов тоже."""
    from pg_editor.core.assets import data_files
    from pg_editor.core.logic import choices as logic_choices
    from pg_editor.core.logic import types as logic_types
    win = game
    page = win.links.logic.page
    path = page.types.add("data", "OrcData")
    page.types.write("data", [{"Name": "Health", "Type": "float"}, {"Name": "Title", "Type": "Text"}, {"Name": "Drops", "Type": "Prefab[]"}])
    code = (tmp_path / "Scripts" / "Logic" / "OrcData.cs").read_text(encoding="utf-8")
    assert "public sealed class OrcData : GameData" in code and "public PrefabLink[] Drops = [];" in code, code
    assert path.suffix == ".pgtype" and logic_types.is_data("OrcData")
    assert "OrcData" in logic_choices.options("types", win.doc, None)
    graph = {"s": node("OnStart"), "stats": node("Variable", Name="Stats", Type="OrcData"), "split": node("Split", Type="OrcData"),
             "title": node("Log"), "health": node("Log"), "drops": node("Log"), "count": node("Length"),
             "1": wire("s", "Do", "title", "Do"), "2": wire("stats", "Value", "split", "Value"), "3": wire("split", "Title", "title", "Text"),
             "4": wire("title", "Then", "health", "Do"), "5": wire("split", "Health", "health", "Text"),
             "6": wire("health", "Then", "drops", "Do"), "7": wire("split", "Drops", "count", "Array"), "8": wire("count", "Result", "drops", "Text")}
    (tmp_path / "Orc.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Orc.pglogic")
    split = next(node_probe for node_probe in node_probes(page.editor).values() if node_probe.kind == "Split")
    assert list(split.outputs) == ["Health", "Title", "Drops"]                    # выход на каждое поле данных
    win.links.logic.build()
    wait(lambda: "Orc" in page.status or errors(win), 90000)
    assert not errors(win), errors(win)
    assert [field.name for field in schema.DATA["OrcData"]] == ["Health", "Title", "Drops"]     # «Новые данные» знают класс
    drops = next(field for field in schema.DATA["OrcData"] if field.name == "Drops")
    assert [(row.name, row.kind) for row in drops.item] == [("Value", "file")], drops            # в файле данных — список префабов
    stats = next(field for field in schema.COMPONENTS["Orc"] if field.name == "Stats")
    assert stats.kind == "file" and "pgdata" in stats.options, stats                  # в «Свойствах» — выбор файла
    orc = data_files.make("OrcData")
    orc["values"].update(Health=42, Title="Grom", Drops=[{"Value": "Prefabs/Axe.pgprefab"}, {"Value": "Prefabs/Shield.pgprefab"}])
    data_files.save(tmp_path / "Grom.pgdata", orc)
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Orc")
    win.doc.patch("x", "scene", pony, ["components", "Orc", "Stats"], "Grom.pgdata")
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any(x.strip() == "Grom" for _l, x in win.lines) or errors(win), 20000)
    said = [x.strip() for _l, x in win.lines]
    assert "Grom" in said and "42" in said and "2" in said, said[-10:]
    assert not errors(win), errors(win)
    win.play.stop()
