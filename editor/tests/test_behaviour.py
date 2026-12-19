"""«Поведение» — ИИ машиной состояний (её 19.12: «я только State Machine использовала», первая проверка — «пони-NPC в мире»).
Файл .pgbehavior рисуется во вкладке «Граф», компонент Behaviour его играет. Справка — docs/AI.md."""
import json

from pg_editor.app import project_menu
from pg_editor.core import graph_kinds, schema
from test_engine import built, wait
from test_play import errors, game, pause, play          # noqa: F401
from test_tools import place

TELL = """
public partial struct Tell : IComponent
{
    public string Who;
    [HideInInspector] public string Last;

    void Update(in Behaviour behaviour)
    {
        if (behaviour.State == Last || behaviour.State.Length == 0) return;
        Last = behaviour.State;
        Console.WriteLine($"STATE {Who} {Last}");
    }

    public void Noticed(ObjectLink self) => Console.WriteLine($"NOTICED {Who}");
}

public partial struct Approach : IComponent
{
    [HideInInspector] public float Waited;

    void Update(ref Transform place, in Time time)
    {
        Waited += time.Delta;
        if (Waited > 3 && place.Position.Z < 1) place.Position += new Vector3(0, 0, 3 * time.Delta);
    }
}
"""


def states(win, who):
    """Состояния объекта по порядку, как их печатал скрипт Tell."""
    return [text.split(" ", 2)[2] for _level, text in win.lines if text.startswith(f"STATE {who} ")]


@built
def test_pony_wanders_notices_follows_and_looks(game, tmp_path):     # noqa: F811
    win, doc = game, game.doc
    win.resize(1700, 950)
    win.show()
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] == "Pony"]:
        doc.edit("x", "scene", {pony_id: None})
    (tmp_path / "Scripts/Tell.cs").write_text(TELL)
    win.play.build()
    wait(lambda: "Tell" in schema.COMPONENTS or errors(win), 120000)
    assert not errors(win), errors(win)

    kind = graph_kinds.KINDS["BehaviourGraph"]                              # встроенный вид: есть без скриптов проекта
    assert (kind.title, kind.suffix, kind.built_in) == ("Поведение", ".pgbehavior", True)
    graphs = next(entry for entry in project_menu.new_items() if any(sub.get("do") == "graph" for sub in entry["items"]))
    assert "Поведение" in [sub["title"] for sub in graphs["items"]]
    win.files.graph_requested.emit(str(tmp_path), "BehaviourGraph")
    path = tmp_path / "Поведение.pgbehavior"
    wait(path.exists, 5000)
    win.files.open(str(path))
    link = win.graph_page

    def node(kind_name, x, y, **values):
        item_id = link.add_here(f"BehaviourGraph.{kind_name}")
        link.edits.move({item_id: [float(x), float(y)]})
        for field, value in values.items():
            doc.patch("x", "graph", item_id, ["values", field], value)
        return item_id

    start = node("Start", 0, 0)
    wander = node("State", 250, 0, Name="Гуляет", Do="Wander", Radius=2.0)
    sees = node("Transition", 500, 0, When="SeesTarget")
    follow = node("State", 750, 0, Name="Идёт", Do="Follow", OnEnter="Noticed")
    near = node("Transition", 1000, 0, When="TargetNear", Distance=2.0)
    look = node("State", 1250, 0, Name="Смотрит", Do="LookAt")
    for source, output, target, port in ((start, "Next", wander, "In"), (wander, "Exits", sees, "From"), (sees, "To", follow, "In"),
                                         (follow, "Exits", near, "From"), (near, "To", look, "In")):
        assert link.edits.connect(source, output, target, port), (source, output)
    far = node("Transition", 1000, 200, When="SeesTarget", Not=True)        # второй переход из того же состояния
    assert link.edits.connect(follow, "Exits", far, "From") and link.edits.connect(far, "To", wander, "In")
    wires = [(item["from"], item["to"]) for item in doc.data["graph"].values() if item["type"] == "link"]
    assert ([follow, "Exits"], [near, "From"]) in wires and ([follow, "Exits"], [far, "From"]) in wires       # [Output(Many = true)]
    win.workspace.save()
    saved = json.loads(path.read_text())
    assert saved["kind"] == "BehaviourGraph" and sum(item["type"] == "State" for item in saved["nodes"].values()) == 3

    heroine = place(win, "sphere", 0, .5, -8)                               # далеко: 14 м при зоркости 8
    doc.select("scene", [heroine])
    win.inspector.show_section("scene")
    win.inspector.add_component("Approach")                                 # через 3 секунды идёт к пони
    wall = place(win, "cube", 4.5, 1.5, 0)
    doc.patch("x", "scene", wall, ["components", "Transform", "Scale"], [.5, 3.0, 12.0])
    ponies = {}
    for who, x, z in (("Pony", 0, 6), ("Blind", 7, 0)):                     # Blind — за стеной: её не увидит
        walker = place(win, "walker", x, .5, z)
        doc.select("scene", [walker])
        win.inspector.show_section("scene")
        win.inspector.add_component("Behaviour")
        win.inspector.add_component("Tell")
        for field, value in (("Brain", "Поведение.pgbehavior"), ("Target", heroine), ("SightRange", 8.0), ("SightAngle", 360.0)):
            doc.patch("x", "scene", walker, ["components", "Behaviour", field], value)
        doc.patch("x", "scene", walker, ["components", "Tell", "Who"], who)
        ponies[who] = walker
    doc.select("scene", [ponies["Pony"]])                                   # её состояние горит во вкладке «Граф»

    play(win)
    wait(lambda: states(win, "Pony")[:1] == ["Гуляет"] and states(win, "Blind")[:1] == ["Гуляет"], 20000)
    pause(1500)
    assert states(win, "Pony") == ["Гуляет"]                                # пока далеко — гуляет
    assert link.marks.active == [wander], link.marks.active
    wait(lambda: "Смотрит" in states(win, "Pony"), 30000)
    assert states(win, "Pony")[:3] == ["Гуляет", "Идёт", "Смотрит"], states(win, "Pony")
    assert any(text == "NOTICED Pony" for _level, text in win.lines)        # OnEnter позвал метод скрипта
    wait(lambda: link.marks.active == [look], 5000)                       # текущее состояние горит во вкладке «Граф»
    assert link.shown.title(doc.data["graph"][far], schema.GRAPHS["graph"]["BehaviourGraph.Transition"]) == "Not SeesTarget  ·  Переход"
    assert states(win, "Blind") == ["Гуляет"] and not any(text == "NOTICED Blind" for _level, text in win.lines)    # стена закрыла
    win.play.stop()
    wait(lambda: link.marks.active == [], 5000)
    assert not errors(win), errors(win)
