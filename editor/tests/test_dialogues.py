"""Диалоги (шаг 3 плана графов): граф «Диалог» рисуется во вкладке «Граф», Talk на пони заговаривает, окно диалога
из «＋ → Интерфейс» показывает реплику и ответы, ответ ставит флаг сюжета и зовёт событие. Справка — docs/DIALOGUES.md."""
import json

from PyQt6.QtCore import QPointF

from helpers import pony
from pg_editor.core import graph_kinds, schema, ui_templates
from test_engine import built, wait
from test_play import errors, game, play          # noqa: F401

WATCH = """
public partial struct Watch : IComponent
{
    [HideInInspector] public float Shown;
    [HideInInspector] public bool Began;
    [HideInInspector] public bool Done;

    void Update(in Time time)
    {
        if (Dialogues.Current is not { } talk)
        {
            if (Began && !Done)
            {
                Done = true;
                Console.WriteLine($"OVER {Story.Flag("Согласна")}");
            }
            return;
        }
        Began = true;
        Shown += time.Delta;
        if (Shown < .5f) return;
        if (talk.Line is not null)
        {
            var line = Ui.Find("#dialogue-line")?.Text ?? "";
            var speaker = Ui.Find("#dialogue-speaker")?.Text ?? "";
            if (line != talk.Text) return;                      // страница ещё не показала реплику
            Console.WriteLine($"LINE {speaker}|{line}");
            Shown = 0;
            Dialogues.Continue();
            return;
        }
        var list = Ui.Find("#dialogue-answers");
        if (list is null || list.Children.Count != talk.Answers.Count) return;
        Console.WriteLine("ANSWERS " + string.Join("|", list.Children.Select(button => button.Text)));
        Shown = 0;
        Dialogues.Choose(0);
    }

    public void Обрадовалась(ObjectLink self) => Console.WriteLine("GLAD");
}
"""


def said(win, mark):
    return [text[len(mark) + 1:] for _level, text in win.lines if text.startswith(mark + " ")]


@built
def test_pony_talks_through_the_dialogue_box(game, tmp_path):     # noqa: F811
    win, doc = game, game.doc
    win.resize(1700, 950)
    win.show()
    (tmp_path / "Scripts/Watch.cs").write_text(WATCH)
    win.play.build()
    wait(lambda: "Watch" in schema.COMPONENTS or errors(win), 120000)
    assert not errors(win), errors(win)

    kind = graph_kinds.KINDS["DialogueGraph"]                               # встроенный вид: есть без скриптов проекта
    assert (kind.title, kind.suffix, kind.built_in) == ("Диалог", ".pgdialogue", True)
    win.files.graph_requested.emit(str(tmp_path), "DialogueGraph")
    path = tmp_path / "Диалог.pgdialogue"
    wait(path.exists, 5000)
    win.files.open(str(path))
    link = win.graph_page

    def node(kind_name, x, y, **values):
        item_id = link.add_here(f"DialogueGraph.{kind_name}")
        link.edits.move({item_id: [float(x), float(y)]})
        for field, value in values.items():
            doc.patch("x", "graph", item_id, ["values", field], value)
        return item_id

    start = node("Start", 0, 0)
    hello = node("Line", 250, 0, Speaker="Твайлайт", Text="Привет, подруга!")
    choice = node("Choice", 500, 0)
    go = node("Answer", 750, 0, Text="Пойдём")
    later = node("Answer", 750, 150, Text="Потом")
    agree = node("SetFlag", 1000, 0, Flag="Согласна")
    glad = node("Event", 1250, 0, Name="Обрадовалась")
    thanks = node("Line", 1500, 0, Text="Ура!")
    for source, output, target in ((start, "Next", hello), (hello, "Next", choice), (choice, "Answers", later), (choice, "Answers", go),
                                   (go, "Next", agree), (agree, "Next", glad), (glad, "Next", thanks)):
        assert link.edits.connect(source, output, target, "In"), (source, output)
    win.workspace.save()
    saved = json.loads(path.read_text())
    assert saved["kind"] == "DialogueGraph" and sum(item["type"] == "Answer" for item in saved["nodes"].values()) == 2

    win.create("ui_dialogue")                                               # «＋ → Интерфейс → Окно диалога»
    assert (tmp_path / ui_templates.DIALOGUE_PAGE).exists() and (tmp_path / ui_templates.DIALOGUE_STYLE).exists()
    boxes = [item for item in doc.data["scene"].values() if "DialogueBox" in item["components"]]
    page = boxes[0]["components"]["DialogueBox"]["Page"]
    assert len(boxes) == 1 and doc.data["scene"][page]["active"] is False

    talker = pony(win)
    doc.select("scene", [talker])
    win.inspector.show_section("scene")
    win.inspector.add_component("Talk")
    win.inspector.add_component("Watch")
    for field, value in (("Dialogue", "Диалог.pgdialogue"), ("Player", talker), ("StartsItself", True)):
        doc.patch("x", "scene", talker, ["components", "Talk", field], value)

    play(win)
    wait(lambda: said(win, "OVER"), 30000)
    talker_name = doc.data["scene"][talker]["name"]
    assert said(win, "LINE") == ["Твайлайт|Привет, подруга!", f"{talker_name}|Ура!"]    # без Speaker — имя собеседника
    assert said(win, "ANSWERS") == ["Пойдём|Потом"]                                    # сверху вниз по полю
    assert any(text == "GLAD" for _level, text in win.lines)                           # «Событие» позвало метод скрипта
    assert said(win, "OVER") == ["True"]                                               # «Поставить флаг»
    win.play.stop()
    assert not errors(win), errors(win)


@built
def test_delete_copy_paste_and_duplicate_nodes_in_the_graph_tab(game, tmp_path):     # noqa: F811
    """Её 19.12: «я не могу удалять ноды» — у вкладки «Граф» не было команд правки: Delete, Ctrl+C/V/D, Ctrl+A молчали."""
    from PyQt6.QtGui import QAction
    win, doc = game, game.doc
    win.files.graph_requested.emit(str(tmp_path), "DialogueGraph")
    path = tmp_path / "Диалог.pgdialogue"
    wait(path.exists, 5000)
    win.files.open(str(path))
    link = win.graph_page
    first = link.add_here("DialogueGraph.Line")
    second = link.add_here("DialogueGraph.Line")
    assert link.edits.connect(first, "Next", second, "In")
    nodes = lambda: [item_id for item_id, item in doc.data["graph"].items() if item["type"] != "link"]      # noqa: E731
    wires = lambda: [item for item in doc.data["graph"].values() if item["type"] == "link"]                  # noqa: E731
    keys = {action.shortcut().toString(): action for action in win.findChildren(QAction) if action.shortcut().toString()}
    assert win.section == "graph"
    doc.select("graph", [first])
    keys["Ctrl+D"].trigger()
    assert len(nodes()) == 3
    doc.select("graph", [first])
    keys["Ctrl+C"].trigger()
    keys["Ctrl+V"].trigger()
    assert len(nodes()) == 4
    doc.select("graph", [first])
    keys["Del"].trigger()
    assert first not in doc.data["graph"] and not wires()                  # провод ушёл вместе с узлом
    doc.undo.undo()
    assert first in doc.data["graph"] and len(wires()) == 1
    keys["Ctrl+A"].trigger()
    assert sorted(doc.selection["graph"]) == sorted(doc.data["graph"])
    assert not errors(win), errors(win)


def test_groups_are_nested_graphs(game, tmp_path):     # noqa: F811
    """Группа узлов — вложенный граф в любом виде графа (её 19.12: «единое API для всего»): G собирает выделенное,
    двойной щелчок открывает, путь сверху ведёт назад, провод через границу рисуется к группе."""
    from helpers import run
    win, doc = game, game.doc
    win.files.graph_requested.emit(str(tmp_path), "DialogueGraph")
    path = tmp_path / "Диалог.pgdialogue"
    wait(path.exists, 5000)
    win.files.open(str(path))
    link = win.graph_page
    start = link.add_here("DialogueGraph.Start")
    first = link.add_here("DialogueGraph.Line")
    second = link.add_here("DialogueGraph.Line")
    assert link.edits.connect(start, "Next", first, "In")
    assert link.edits.connect(first, "Next", second, "In")
    group = run(win, "graph_group", section="graph", ids=[first, second])
    assert group and doc.data["graph"][first]["group"] == group
    top = run(win, "graph_state", section="graph")
    assert {node["id"] for node in top["nodes"]} == {start, group} and top["path"] == [] and top["groups"]
    assert [(wire["from"], wire["to"]) for wire in top["links"]] == [([start, "Next"], [group, "Реплика · In"])]   # провод — к группе
    shown_group = next(node for node in top["nodes"] if node["id"] == group)
    assert [port[0] for port in shown_group["inputs"]] == ["Реплика · In"]           # свободные концы внутри — кружки группы
    assert [port[0] for port in shown_group["outputs"]] == ["Реплика 2 · Next"]
    assert run(win, "graph_enter", section="graph", group=group)
    inside = run(win, "graph_state", section="graph")
    assert {node["id"] for node in inside["nodes"]} == {first, second} and [step["id"] for step in inside["path"]] == [group]
    assert len(inside["links"]) == 1                                       # провод внутри группы; провод от «Начала» — снаружи
    third = link.add_here("DialogueGraph.End")
    assert doc.data["graph"][third]["group"] == group                      # новый узел — в открытую группу
    run(win, "graph_enter", section="graph", group="")
    end = link.add_here("DialogueGraph.End")
    assert run(win, "graph_connect", section="graph", source=group, output="Реплика 2 · Next", target=end, input="In")   # от кружка группы
    assert any(item["type"] == "link" and item["from"][0] in (first, second) and item["to"] == [end, "In"] for item in doc.data["graph"].values())
    win.workspace.save()
    saved = json.loads(path.read_text())
    assert sum(1 for node in saved["nodes"].values() if node.get("group")) == 3
    doc.select("graph", [group])
    doc.delete("edit.delete", "graph", [group])
    assert first not in doc.data["graph"] and third not in doc.data["graph"]            # с группой ушло и всё внутри
    assert not errors(win), errors(win)


def test_groups_by_mouse_in_the_window(game, tmp_path):     # noqa: F811
    """Её путь в самом окне: выделить мышью, G — группа, двойной щелчок — внутрь, «⌂» в пути — обратно."""
    from PyQt6.QtCore import QEvent, Qt
    from PyQt6.QtGui import QKeyEvent
    from PyQt6.QtWidgets import QApplication
    from graph_hands import GraphHands
    from test_play import pause
    win, doc = game, game.doc
    win.resize(1700, 950)
    win.show()
    win.files.graph_requested.emit(str(tmp_path), "DialogueGraph")
    path = tmp_path / "Диалог.pgdialogue"
    wait(path.exists, 5000)
    win.files.open(str(path))
    hands = GraphHands(win, "graph")
    link = win.graph_page
    start = link.add_here("DialogueGraph.Start")              # заголовок «Начало» один: по нему руки находят поле
    first = link.add_here("DialogueGraph.Line")
    second = link.add_here("DialogueGraph.Line")
    link.edits.move({start: [-300.0, 0.0], first: [0.0, 0.0], second: [300.0, 0.0]})
    wait(lambda: hands.texts().count("Реплика") == 2 and "Начало" in hands.texts(), 20000)
    pause(500)
    hands.click(hands.title_at(first))
    hands.click(hands.title_at(second), Qt.KeyboardModifier.ControlModifier)
    wait(lambda: sorted(doc.selection["graph"]) == sorted([first, second]), 5000)
    for kind in (QEvent.Type.KeyPress, QEvent.Type.KeyRelease):
        QApplication.sendEvent(hands.view, QKeyEvent(kind, Qt.Key.Key_G, Qt.KeyboardModifier.NoModifier, "g"))
    wait(lambda: doc.data["graph"][first].get("group"), 10000)
    group = doc.data["graph"][first]["group"]
    wait(lambda: "Группа" in hands.texts() and "Реплика" not in hands.texts(), 20000)    # на верху — только группа
    pause(500)
    hands.click(hands.title_at(group))
    hands.click(hands.title_at(group))                                       # двойной щелчок
    wait(lambda: link.inside == group and hands.texts().count("Реплика") == 2 and "⌂" in hands.texts(), 20000)
    top = hands.box_of("⌂")
    hands.click(QPointF(top[0] + top[2] / 2, top[1] + top[3] / 2))
    wait(lambda: link.inside == "" and "Группа" in hands.texts(), 20000)
    assert not errors(win), errors(win)


def test_graph_node_fields_take_the_same_attributes_as_components():
    """Её 19.12 «единое API»: поля узлов описывает тот же код, что поля компонентов — [Kind], [Min] работают и на узлах."""
    line = schema.GRAPHS["graph"]["DialogueGraph.Line"]
    state = schema.GRAPHS["graph"]["BehaviourGraph.State"]
    kinds = {field.name: field.kind for field in line.fields}
    limits = {field.name: field.min for field in state.fields}
    assert kinds["Text"] == "text_key"                      # [Kind("text_key")]: ключ из таблицы переводов
    assert limits["Speed"] == 0                             # [Min(0f)]
