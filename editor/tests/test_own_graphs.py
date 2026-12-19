"""Свои виды графов (её 19.12: «единый API, чтобы разработчик или я могла сама делать собственные графы»): класс C# с
[GraphKind] в скриптах проекта → «Создать → Граф» → узлы и провода во вкладке «Граф» → файл → граф в игре (GraphLink)."""
import json

from PyQt6.QtCore import QPointF

from graph_hands import GraphHands
from helpers import groups, pony, run
from pg_editor.app import project_menu
from pg_editor.core import graph_kinds
from test_engine import built, wait
from test_play import errors, game, pause, play          # noqa: F401

NOTE = """
[GraphKind("Записка", File = "pgnote")]
public sealed class NoteGraph : NodeGraph
{
    [Node("Начало")]
    public sealed class Start : GraphNode
    {
        [Output] public Flow Next;
    }

    [Node("Реплика", Category = "Слова", Tip = "Кто что говорит")]
    public sealed class Line : GraphNode
    {
        [Input] public Flow In;
        [Output] public Flow Next;
        public ObjectLink Speaker;
        public string Text = "Привет";
    }

    [Node("Настрой")]
    public sealed class Mood : WireFields
    {
        public float Weight = 1;
    }
}

public partial struct Reader : IComponent
{
    public GraphLink<NoteGraph> Note;
    [HideInInspector] public bool Told;

    void Update()
    {
        if (Told || !Note.Exists) return;
        Told = true;
        var said = new List<string>();
        for (var node = Note.Value.First<NoteGraph.Start>()?.Follow(nameof(NoteGraph.Start.Next)); node is NoteGraph.Line line && said.Count < 10; node = line.Follow(nameof(NoteGraph.Line.Next)))
            said.Add(line.Text);
        Console.WriteLine("SAID " + string.Join(" | ", said));
        var first = Note.Value.Wires.First(wire => wire.From is NoteGraph.Start);
        Console.WriteLine("WEIGHT x10 " + (int)(first.As<NoteGraph.Mood>().Weight * 10));
    }
}
"""


@built
def test_own_graph_kind_from_script_to_game(game, tmp_path):     # noqa: F811
    win = game
    win.resize(1700, 950)
    win.show()
    (tmp_path / "Scripts/Note.cs").write_text(NOTE)
    win.play.build()
    wait(lambda: "NoteGraph" in graph_kinds.KINDS or errors(win), 120000)     # вид приходит вместе с описанием компонентов      # вид приходит вместе с описанием компонентов; первая сборка после движка — дольше
    assert not errors(win), errors(win)
    assert not any("CS0108" in text for _level, text in win.lines)                    # кружок Next не прячет метод узла
    kind = graph_kinds.KINDS["NoteGraph"]
    assert (kind.title, kind.suffix) == ("Записка", ".pgnote")
    menu = next(entry for entry in project_menu.new_items() if entry["do"] == "" and any(sub.get("do") == "graph" for sub in entry["items"]))
    assert [sub["title"] for sub in menu["items"]] == ["Диалог", "Записка", "Поведение"]     # «Создать → Граф → Записка»; «Диалог» и «Поведение» — встроенные

    win.files.graph_requested.emit(str(tmp_path), "NoteGraph")
    path = tmp_path / "Записка.pgnote"
    wait(path.exists, 5000)
    win.files.open(str(path))                                            # двойной щелчок в «Проекте»
    assert win.tabs.currentWidget() is win.graph_page.host
    hands = GraphHands(win, "graph")
    link = win.graph_page
    start = link.add_here("NoteGraph.Start")
    link.edits.move({start: [0.0, 0.0]})
    first = link.add_here("NoteGraph.Line")
    link.edits.move({first: [300.0, 0.0]})
    second = link.add_here("NoteGraph.Line")
    link.edits.move({second: [600.0, 0.0]})
    wait(lambda: hands.texts().count("Реплика") == 2 and "Начало" in hands.texts(), 20000)       # заголовки из [Node("…")]
    pause(500)
    hands.drag(hands.port_at(start, "Next", False), hands.port_at(first, "In", True))         # провода мышью
    hands.drag(hands.port_at(first, "Next", False), hands.port_at(second, "In", True))
    wires = lambda: [(item["from"], item["to"]) for item in win.doc.data["graph"].values() if item["type"] == "link"]   # noqa: E731
    wait(lambda: len(wires()) == 2, 20000)
    assert win.graph_page.edits.connect(second, "Next", first, "In")      # круг можно: диалог возвращается к реплике
    assert win.graph_page.edits.connect(first, "Next", second, "In")      # из белого выхода — один провод: прежний заменён
    assert sorted(wires()) == sorted([([start, "Next"], [first, "In"]), ([first, "Next"], [second, "In"]), ([second, "Next"], [first, "In"])])
    win.graph_page.edits.connect(second, "Next", first, "In")
    win.doc.patch("x", "graph", second, ["values", "Text"], "Пока")
    links = {item["from"][0]: item_key for item_key, item in win.doc.data["graph"].items() if item["type"] == "link"}
    assert all(win.doc.data["graph"][link]["values"] == {"Weight": 1} for link in links.values())     # поля провода — по описанию
    win.doc.patch("x", "graph", links[start], ["values", "Weight"], 2.5)
    run(win, "graph_select", section="graph", ids=[links[start]], touch=True)         # щелчок по проводу — его «Свойства»
    shown = groups(win)
    assert shown[0].title == "Настрой" and [field.name for field in shown[0].fields] == ["Weight"]

    listed = run(win, "graph_node_list", section="graph")                 # поиск: узлы только этого вида, короткие имена
    rows = {row[0]: row for _category, inside in listed for row in inside}
    assert set(rows) == {"NoteGraph.Start", "NoteGraph.Line"} and rows["NoteGraph.Line"][3] == "Line"
    assert "Кто что говорит" in rows["NoteGraph.Line"][1]

    win.doc.select("graph", [second])
    win.inspector.show_section("graph")
    shown = groups(win)
    assert shown[0].title == "Реплика" and [field.name for field in shown[0].fields] == ["Speaker", "Text"]     # «Свойства» узла — поля класса

    win.workspace.save()
    saved = json.loads(path.read_text())
    assert saved["kind"] == "NoteGraph" and {node["type"] for node in saved["nodes"].values()} == {"Start", "Line", "link"}

    win.doc.select("scene", [pony(win)])
    win.inspector.show_section("scene")
    win.inspector.add_component("Reader")
    win.doc.patch("x", "scene", pony(win), ["components", "Reader", "Note"], "Записка.pgnote")
    play(win)
    wait(lambda: any("SAID " in text for _level, text in win.lines), 15000)
    said = next(text for _level, text in win.lines if "SAID " in text)
    assert said.endswith("SAID Привет | Пока | Привет | Пока | Привет | Пока | Привет | Пока | Привет | Пока"), said
    wait(lambda: any("WEIGHT x10 25" in text for _level, text in win.lines), 15000)         # поле провода дошло до игры
    win.play.stop()
    assert not errors(win), errors(win)


MOVES = """
[GraphKind("Движения", File = "pgmoves")]
public sealed class MovesGraph : NodeGraph
{
    public float Speed = 2;

    public sealed class Layer : GraphLayer
    {
        public float Weight = 1;
    }

    [Node("Шаг")]
    public sealed class Step : GraphNode
    {
        [Input] public Flow In;
        [Output] public Flow Next;
    }
}

public partial struct MovesReader : IComponent
{
    public GraphLink<MovesGraph> Moves;
    [HideInInspector] public bool Told;

    void Update()
    {
        if (Told || !Moves.Exists) return;
        Told = true;
        var graph = Moves.Value;
        var layers = string.Join(" | ", graph.Layers.Select(layer => $"{layer.Name}:{layer.Nodes.Count}:{(int)(layer.As<MovesGraph.Layer>().Weight * 10)}"));
        Console.WriteLine($"MOVES speed x10 {(int)(graph.Speed * 10)} {layers}");
    }
}
"""


@built
def test_layers_and_graph_fields_from_script_to_game(game, tmp_path):     # noqa: F811
    """Несколько графов в одном файле (слои, как у «Аниматора») и поля самого графа: класс C# → вкладки слоёв,
    «Свойства» графа и слоя → файл → игра."""
    win = game
    (tmp_path / "Scripts/Moves.cs").write_text(MOVES)
    win.play.build()
    wait(lambda: "MovesGraph" in graph_kinds.KINDS or errors(win), 120000)
    assert not errors(win), errors(win)
    win.files.graph_requested.emit(str(tmp_path), "MovesGraph")
    path = tmp_path / "Движения.pgmoves"
    wait(path.exists, 5000)
    win.files.open(str(path))
    link = win.graph_page
    state = run(win, "graph_state", section="graph")
    assert [layer["name"] for layer in state["layers"]] == ["Base Layer"] and state["settings"]       # первый слой — сам
    base = state["layer"]
    link.add_here("MovesGraph.Step")
    second = run(win, "graph_layer", section="graph", do="add")
    assert run(win, "graph_state", section="graph")["layer"] == second and not run(win, "graph_state", section="graph")["nodes"]
    shown = groups(win)                                                    # новый слой — сразу в «Свойствах»
    assert [field.name for field in shown[0].fields] == ["Name", "Weight"]
    win.doc.patch("x", "graph", second, ["values", "Name"], "Руки")
    win.doc.patch("x", "graph", second, ["values", "Weight"], 0.5)
    link.add_here("MovesGraph.Step")
    link.add_here("MovesGraph.Step")
    assert run(win, "graph_layer", section="graph", do="open", id=base)
    assert len(run(win, "graph_state", section="graph")["nodes"]) == 1      # на слое — только его узлы
    assert run(win, "graph_layer", section="graph", do="settings")
    shown = groups(win)
    assert shown[0].title == "Движения" and [field.name for field in shown[0].fields] == ["Speed"]
    settings = next(key for key, item in win.doc.data["graph"].items() if item["type"] == "@graph")
    win.doc.patch("x", "graph", settings, ["values", "Speed"], 3.5)
    win.doc.delete("edit.delete", "graph", list(win.doc.data["graph"]))     # Ctrl+A, Delete: поля графа и последний слой остаются
    assert {item["type"] for item in win.doc.data["graph"].values()} == {"@graph", "@layer"}
    win.doc.undo.undo()
    win.workspace.save()
    saved = json.loads(path.read_text())
    assert saved["values"] == {"Speed": 3.5} and [(layer["name"], layer["values"]) for layer in saved["layers"]] == [("Base Layer", {"Weight": 1}), ("Руки", {"Weight": 0.5})]
    assert sorted(node["layer"] for node in saved["nodes"].values()) == sorted([base, second, second])

    win.resize(1700, 950)                                                  # то же мышью в самом окне
    win.show()
    hands = GraphHands(win, "graph")
    wait(lambda: "Руки" in hands.texts() and "＋" in hands.texts(), 20000)

    def click(text):
        box = hands.box_of(text)
        hands.click(QPointF(box[0] + box[2] / 2, box[1] + box[3] / 2))
    click("Руки")
    wait(lambda: link.layer == second and win.doc.selection["graph"] == [second], 10000)
    click("＋")
    wait(lambda: len(run(win, "graph_state", section="graph")["layers"]) == 3, 10000)
    win.doc.undo.undo()
    click("Движения.pgmoves")
    wait(lambda: win.doc.selection["graph"] == [settings], 10000)            # имя файла — поля графа

    win.doc.select("scene", [pony(win)])
    win.inspector.show_section("scene")
    win.inspector.add_component("MovesReader")
    win.doc.patch("x", "scene", pony(win), ["components", "MovesReader", "Moves"], "Движения.pgmoves")
    play(win)
    wait(lambda: any("MOVES " in text for _level, text in win.lines), 15000)
    said = next(text for _level, text in win.lines if "MOVES " in text)
    assert said.endswith("MOVES speed x10 35 Base Layer:1:10 | Руки:2:5"), said
    win.play.stop()
    assert not errors(win), errors(win)


def test_cycles_stay_refused_in_shader_graph(win):
    """Круг из проводов запрещён у видов с [GraphKind(Loops = false)]: в Shader Graph он не собрался бы."""
    from pg_editor.app.graph_edits import GraphEdits
    edits = GraphEdits(win.doc, "shader", lambda: "")
    first, second = edits.add("Add", 0, 0), edits.add("Add", 300, 0)
    assert edits.connect(first, "Result", second, "A")
    assert not edits.connect(second, "Result", first, "A")


def test_wire_rules_are_the_same_in_logic(win):
    """Одно правило проводов для всех графов (её 19.12: «единое API»): в «Логике» несколько белых проводов к одному Do
    (docs/LOGIC.md), а не замена прежнего; из белого выхода — один провод; круг — нельзя ([GraphKind(Loops = false)])."""
    from pg_editor.app.graph_edits import GraphEdits
    edits = GraphEdits(win.doc, "logic", lambda: "")
    start, update, log = edits.add("OnStart", 0, 0), edits.add("OnUpdate", 0, 200), edits.add("Log", 300, 0)
    other = edits.add("Log", 300, 200)

    def wires():
        return sorted((tuple(item["from"]), tuple(item["to"])) for item in edits.items.values() if item["type"] == "link")

    assert edits.connect(start, "Do", log, "Do") and edits.connect(update, "Do", log, "Do")
    assert wires() == sorted([((start, "Do"), (log, "Do")), ((update, "Do"), (log, "Do"))])        # к одному Do — оба
    assert edits.connect(start, "Do", other, "Do")
    assert ((start, "Do"), (log, "Do")) not in wires() and ((start, "Do"), (other, "Do")) in wires()   # из выхода — один
    assert edits.connect(other, "Then", log, "Do")
    assert not edits.connect(log, "Then", other, "Do")                                        # круг — нельзя


def test_reopened_file_keeps_groups_layers_and_node_references():
    """Файл читается в документ под новыми номерами: группа узла, его слой и поле, где лежит id узла, едут следом."""
    from pg_editor.core.assets.graph_files import with_file
    nodes = {"g": {"type": "Group", "values": {}}, "a": {"type": "Line", "group": "g", "layer": "L", "values": {"Text": "привет"}},
             "L": {"type": "@layer", "values": {"Default": "a", "Name": "Base Layer"}}, "w": {"type": "link", "from": ["a", "Out"], "to": ["g", "In"]}}
    records = with_file(nodes, "f.pgdialogue")
    by_type = {record["type"]: (record_key, record) for record_key, record in records.items()}
    group, line, layer, wire = (by_type[kind] for kind in ("Group", "Line", "@layer", "link"))
    assert line[1]["group"] == group[0] and line[1]["layer"] == layer[0]
    assert layer[1]["values"] == {"Default": line[0], "Name": "Base Layer"} and line[1]["values"] == {"Text": "привет"}
    assert wire[1]["from"] == [line[0], "Out"] and wire[1]["to"] == [group[0], "In"]
