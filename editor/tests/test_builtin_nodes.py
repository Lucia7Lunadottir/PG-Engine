"""Встроенные узлы «Логики» на C# (её решение 14.12, вариант 1): узел — метод с [LogicNode] в PG.Game/Logic/Nodes.
Описание для редактора пишет сборка движка (data/generated/builtin_nodes.json); граф зовёт метод напрямую."""
import json
import subprocess
import sys
from pathlib import Path

from pg_editor.core import graph_kinds, schema
from pg_editor.core.logic import builtin_nodes
from pg_editor.engine.logic_compiler import LogicCompiler
from test_engine import built, wait
from test_logic_code import node, wire
from test_play import errors, game, pause, play  # noqa: F401
from test_tools import place

ENGINE = Path(__file__).resolve().parents[2] / "engine"
HOST = ENGINE / "src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll"


def test_moved_nodes_come_from_csharp_and_keep_their_names():
    """Старые графы открываются: те же имена узлов и кружков, те же значения по умолчанию, подсказка — из ///."""
    for name in ("Add", "Subtract", "Multiply", "Divide", "Sin", "Compare", "And", "Or", "Not"):
        spec = schema.LOGIC_SPECS[name]
        assert spec.get("builtin") and spec["category"] == "Math" and spec["tip"], name
    assert schema.LOGIC_SPECS["Add"]["in"] == {"A": "any", "B": "any"}
    assert schema.LOGIC_SPECS["And"]["fields"]["A"]["default"] is True                    # bool a = true в C#
    assert schema.LOGIC_SPECS["Multiply"]["fields"]["B"]["default"] == 1
    assert schema.LOGIC_SPECS["Compare"]["fields"]["Op"]["options"][:2] == [">", "<"]     # [Choice(...)]
    code = LogicCompiler({"s": node("OnStart"), "n": node("Not"), "l": node("Log"), "1": wire("s", "Do", "l", "Do"),
                          "2": wire("n", "Result", "l", "Text")}, "X").code()
    assert "global::PG.Logic.MathNodes.Not(false)" in code


def test_graph_nodes_match_the_engine(tmp_path):
    """Узлы Shader Graph и VFX Graph в редакторе = виды графов ShaderNodeGraph и VfxNodeGraph (PG.Game/Graphs/Shader, /Vfx).
    Поменяла узел и не пересобрала — тест скажет."""
    kinds = tmp_path / "graph_kinds.json"
    done = subprocess.run(["dotnet", str(HOST), "--graph-kinds", str(kinds)], capture_output=True, text=True, timeout=120)
    assert done.returncode == 0, done.stderr
    fresh = json.loads(kinds.read_text())
    assert fresh == json.loads((builtin_nodes.CATALOG.parent / "graph_kinds.json").read_text()), "узлы поменялись: пересобери движок"
    assert set(fresh["ShaderNodeGraph"]["nodes"]) == set(graph_kinds.known("shader"))
    assert set(fresh["VfxNodeGraph"]["nodes"]) == set(graph_kinds.known("vfx"))
    assert set(fresh["LogicNodeGraph"]["nodes"]) <= set(schema.LOGIC_SPECS)


def test_is_active_node():
    graph = {"u": {"type": "OnUpdate", "x": 0, "y": 0, "values": {}}, "a": {"type": "IsActive", "x": 0, "y": 0, "values": {}},
             "b": {"type": "Branch", "x": 0, "y": 0, "values": {}},
             "1": {"type": "link", "from": ["u", "Do"], "to": ["b", "Do"]}, "2": {"type": "link", "from": ["a", "Result"], "to": ["b", "If"]}}
    logic_compiler = LogicCompiler(graph, "Watch")
    assert "if (global::PG.Logic.ObjectsNodes.IsActive(self))" in logic_compiler.code() and not logic_compiler.problems


@built
def test_catalog_matches_the_engine(tmp_path):
    """Каталог в репозитории = то, что описывает движок. Поменяла узел и не пересобрала — тест скажет."""
    fresh = tmp_path / "nodes.json"
    done = subprocess.run(["dotnet", str(HOST), "--nodes", str(fresh)], capture_output=True, text=True, timeout=120)
    assert done.returncode == 0, done.stderr
    assert json.loads(fresh.read_text()) == json.loads(builtin_nodes.CATALOG.read_text()), \
        "узлы в PG.Game/Logic/Nodes поменялись: пересобери движок (engine/build.sh)"


@built
def test_csharp_math_nodes_run_in_game(game, tmp_path):         # noqa: F811
    """Add складывает и числа, и векторы, и строки (C# выбирает перегрузку); Multiply, Compare, Not — как раньше."""
    win = game
    graph = {"s": node("OnStart"),
             "num": node("Add", A=2, B=3), "l1": node("Log"),
             "v1": node("Vector3", X=1, Y=2, Z=3), "v2": node("Vector3", X=1, Y=1, Z=1), "vec": node("Add"), "l2": node("Log"),
             "txt": node("Add"), "t1": node("Text", Value="по"), "t2": node("Text", Value="ни"), "l3": node("Log"),
             "mul": node("Multiply", A=4, B=2.5), "cmp": node("Compare", Op=">=", B=10), "not": node("Not"), "l4": node("Log"),
             "1": wire("s", "Do", "l1", "Do"), "2": wire("num", "Result", "l1", "Text"),
             "3": wire("l1", "Then", "l2", "Do"), "4": wire("v1", "Value", "vec", "A"), "5": wire("v2", "Value", "vec", "B"),
             "6": wire("vec", "Result", "l2", "Text"),
             "7": wire("l2", "Then", "l3", "Do"), "8": wire("t1", "Value", "txt", "A"), "9": wire("t2", "Value", "txt", "B"),
             "10": wire("txt", "Result", "l3", "Text"),
             "11": wire("l3", "Then", "l4", "Do"), "12": wire("mul", "Result", "cmp", "A"), "13": wire("cmp", "Result", "not", "A"),
             "14": wire("not", "Result", "l4", "Text")}
    (tmp_path / "Sums.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Sums.pglogic")
    page = win.links.logic.page
    win.links.logic.build()
    wait(lambda: "Sums" in page.status, 90000)
    assert not errors(win), errors(win)
    cube = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [cube])
    win.inspector.show_section("scene")
    win.inspector.add_component("Sums")
    play(win)
    wait(lambda: any(x.strip() == "пони" for _l, x in win.lines), 20000)
    pause(500)
    heard = [x.strip() for _l, x in win.lines]
    vector = [x for x in heard if x.startswith("<2") and x.endswith("4>") and "3" in x]       # разделитель — по языку системы
    assert "5" in heard and vector and "пони" in heard, heard
    assert "False" in heard, heard                                   # 4 × 2,5 = 10 ≥ 10 → True → Not → False
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_every_csharp_node_builds_into_a_game(game, tmp_path):        # noqa: F811
    """Каждый узел из каталога — в одном графе со значениями по умолчанию: игра должна собраться. Так ни один перенесённый
    узел не останется без проверки компилятором (Files, Timeline, UI… — не во всех тестах есть свой граф)."""
    from test_play import build
    win = game
    graph = {"s": node("OnStart")}
    last = ("s", "Do")
    for index, (name, spec) in enumerate(sorted(schema.LOGIC_SPECS.items())):
        if not spec.get("builtin"):
            continue
        key = f"n{index}"
        graph[key] = node(name)
        if "Do" in spec["in"]:                                         # действие — в цепочку от OnStart
            graph[f"w{index}"] = wire(last[0], last[1], key, "Do")
            last = (key, "Then")
        else:                                                          # значение — в Log, а Log — в цепочку
            out = next(iter(spec["out"]))
            graph[f"l{index}"] = node("Log")
            graph[f"v{index}"] = wire(key, out, f"l{index}", "Text")
            graph[f"w{index}"] = wire(last[0], last[1], f"l{index}", "Do")
            last = (f"l{index}", "Then")
    (tmp_path / "Everything.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Everything.pglogic")
    page = win.links.logic.page
    win.links.logic.build()
    wait(lambda: "Everything" in page.status or errors(win), 120000)
    assert not errors(win), errors(win)
    assert (tmp_path / "Scripts/Logic/Everything.cs").exists()


def test_constructs_come_from_csharp():
    """Конструкции (Branch, ForEach, события…) — классы-узлы LogicNodeGraph в PG.Game/Graphs/Logic, общий API графов
    (её 19.12); код узла — атрибутами [LogicCode], [LogicExpression]… Что описание свежее — test_graph_nodes_match_the_engine."""
    assert schema.LOGIC_SPECS["Branch"]["out"] == {"True": "flow", "False": "flow"}
    assert schema.LOGIC_SPECS["Delay"]["fields"]["Duration"]["max"] == 3600
    assert schema.LOGIC_SPECS["SetVariable"]["code"] == "%Name = $Value;"
    assert schema.LOGIC_SPECS["SetVariable"]["fields"]["Name"]["source"] == "variables"                 # [ChoiceFrom]
    assert schema.LOGIC_SPECS["OnTriggerEnter"]["outs"] == {"Other": "contact.Other", "Point": "contact.Point"}
    assert schema.LOGIC_SPECS["Method"]["fields"]["Params"]["item"]["Type"]["kind"] == "choice"           # список строк со своими полями
    assert not (Path(schema.ROOT) / "data/logic_nodes.json").exists()
    assert not (Path(schema.ROOT) / "data/generated/logic_constructs.json").exists()


def test_engine_rebuild_rereads_every_graph_kind():
    """Движок пересобран — редактор перечитывает описания на месте (app/engine_watch.py). Узлы шейдера и VFX
    берутся из описания видов графов: старых shader_nodes.json и vfx_nodes.json больше нет (19.12 чтение осталось — упало бы)."""
    shader_nodes = schema.GRAPHS["shader"]
    before = {graph: set(graph_kinds.known(graph)) for graph in ("shader", "vfx", "logic")}
    schema.reload_builtin()
    assert schema.GRAPHS["shader"] is shader_nodes                                     # тот же словарь: на него держат ссылки
    assert {graph: set(graph_kinds.known(graph)) for graph in ("shader", "vfx", "logic")} == before
    assert "Surface" in schema.GRAPHS["shader"] and "Spawn" in schema.GRAPHS["vfx"]
