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

DIALOGUE = """
[GraphKind("Диалог", File = "pgdialogue")]
public sealed class DialogueGraph : NodeGraph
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
}

public partial struct Talker : IComponent
{
    public GraphLink<DialogueGraph> Talk;
    [HideInInspector] public bool Told;

    void Update()
    {
        if (Told || !Talk.Exists) return;
        Told = true;
        var said = new List<string>();
        for (var node = Talk.Value.First<DialogueGraph.Start>()?.Follow(nameof(DialogueGraph.Start.Next)); node is DialogueGraph.Line line && said.Count < 10; node = line.Follow(nameof(DialogueGraph.Line.Next)))
            said.Add(line.Text);
        Console.WriteLine("SAID " + string.Join(" | ", said));
    }
}
"""


@built
def test_own_graph_kind_from_script_to_game(game, tmp_path):     # noqa: F811
    win = game
    win.resize(1700, 950)
    win.show()
    (tmp_path / "Scripts/Dialogue.cs").write_text(DIALOGUE)
    win.play.build()
    wait(lambda: "DialogueGraph" in graph_kinds.KINDS or errors(win), 120000)     # вид приходит вместе с описанием компонентов      # вид приходит вместе с описанием компонентов; первая сборка после движка — дольше
    assert not errors(win), errors(win)
    assert not any("CS0108" in text for _level, text in win.lines)                    # кружок Next не прячет метод узла
    kind = graph_kinds.KINDS["DialogueGraph"]
    assert (kind.title, kind.suffix) == ("Диалог", ".pgdialogue")
    menu = next(entry for entry in project_menu.new_items() if entry["do"] == "" and any(sub.get("do") == "graph" for sub in entry["items"]))
    assert [sub["title"] for sub in menu["items"]] == ["Диалог", "Поведение"]     # «Создать → Граф → Диалог»; «Поведение» — встроенный

    win.files.graph_requested.emit(str(tmp_path), "DialogueGraph")
    path = tmp_path / "Диалог.pgdialogue"
    wait(path.exists, 5000)
    win.files.open(str(path))                                            # двойной щелчок в «Проекте»
    assert win.tabs.currentWidget() is win.graph_page.host
    hands = GraphHands(win, "graph")
    link = win.graph_page
    start = link.add_here("DialogueGraph.Start")
    link.edits.move({start: [0.0, 0.0]})
    first = link.add_here("DialogueGraph.Line")
    link.edits.move({first: [300.0, 0.0]})
    second = link.add_here("DialogueGraph.Line")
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

    listed = run(win, "graph_node_list", section="graph")                 # поиск: узлы только этого вида, короткие имена
    rows = {row[0]: row for _category, inside in listed for row in inside}
    assert set(rows) == {"DialogueGraph.Start", "DialogueGraph.Line"} and rows["DialogueGraph.Line"][3] == "Line"
    assert "Кто что говорит" in rows["DialogueGraph.Line"][1]

    win.doc.select("graph", [second])
    win.inspector.show_section("graph")
    shown = groups(win)
    assert shown[0].title == "Реплика" and [field.name for field in shown[0].fields] == ["Speaker", "Text"]     # «Свойства» узла — поля класса

    win.workspace.save()
    saved = json.loads(path.read_text())
    assert saved["kind"] == "DialogueGraph" and {node["type"] for node in saved["nodes"].values()} == {"Start", "Line", "link"}

    win.doc.select("scene", [pony(win)])
    win.inspector.show_section("scene")
    win.inspector.add_component("Talker")
    win.doc.patch("x", "scene", pony(win), ["components", "Talker", "Talk"], "Диалог.pgdialogue")
    play(win)
    wait(lambda: any("SAID " in text for _level, text in win.lines), 15000)
    said = next(text for _level, text in win.lines if "SAID " in text)
    assert said.endswith("SAID Привет | Пока | Привет | Пока | Привет | Пока | Привет | Пока | Привет | Пока"), said
    win.play.stop()
    assert not errors(win), errors(win)


def test_cycles_stay_refused_in_shader_graph(win):
    """Круг из проводов можно только в своих графах: в Shader Graph он по-прежнему запрещён (там он не собрался бы)."""
    from pg_editor.app.graph_edits import GraphEdits
    edits = GraphEdits(win.doc, "shader", lambda: "")
    first, second = edits.add("Add", 0, 0), edits.add("Add", 300, 0)
    assert edits.connect(first, "Result", second, "A")
    assert not edits.connect(second, "Result", first, "A")
