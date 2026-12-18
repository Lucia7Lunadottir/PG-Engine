"""События: GameEvent в «Свойствах» и в игре."""
import pytest

from pg_editor.core import schema
from pg_editor.widgets.event_field import calls_for
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401
from helpers import editors

CODE = """
public partial struct Trigger3 : IComponent
{
    public GameEvent OnTime;
    public int Frame;

    void Update() { if (++Frame == 5) OnTime.Invoke(); }
}

public partial struct Hearer : IComponent
{
    public int N;

    public void Hit(float power, ObjectLink self) => Console.WriteLine($"HIT {self.Name} {power} {++N}");
    public void Simple() => Console.WriteLine("SIMPLE");
    public void Chain() => Console.WriteLine("CHAIN");
    private void Secret() { }
}
"""


@pytest.fixture
def ready(game, tmp_path):                                       # noqa: F811
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Events.cs").write_text(CODE)
    game.play.build()
    wait(lambda: not game.play.building, 60000)
    assert not errors(game), errors(game)
    item = next(entity_id for entity_id, entity in game.doc.data["scene"].items() if entity["name"] == "Pony")
    game.doc.select("scene", [item])
    for name in ("Trigger3", "Hearer"):
        game.inspector.add_component(name)
    return game, item


def field(win):
    return next(field_editor for path, field_editor in editors(win) if path[-1] == "OnTime")


@built
def test_methods_are_known(ready):
    win, item = ready
    known = calls_for(win.doc.data["scene"][item])
    assert known["Hearer.Hit"] == "float" and known["Hearer.Simple"] == "" and "Hearer.Secret" not in known and known["Object.Destroy"] == ""


@built
def test_chosen_in_the_inspector_and_called_in_the_game(ready):
    win, item = ready
    field(win).add()
    assert field(win).rows[0].record["object"] == item
    row = field(win).rows[0]
    row._pick(row.method.findText("Hearer.Hit"))
    field(win).rows[0].argument.edited.emit(2.5)
    field(win).add()
    row = field(win).rows[1]
    row._pick(row.method.findText("Hearer.Simple"))
    assert win.doc.data["scene"][item]["components"]["Trigger3"]["OnTime"] == [
        {"object": item, "call": "Hearer.Hit", "value": 2.5}, {"object": item, "call": "Hearer.Simple", "value": None}]
    play(win)
    wait(lambda: any("SIMPLE" in x for _l, x in win.lines), 20000)
    assert any("HIT Pony 2.5 1" in x or "HIT Pony 2,5 1" in x for _l, x in win.lines) and not errors(win), errors(win)


@built
@pytest.mark.parametrize("calls", [[{"object": "нет", "call": "Hearer.Simple"}], [{"object": "", "call": ""}], "мусор", [5, None, {}]])
def test_broken_event_is_harmless(ready, calls):
    win, item = ready
    win.doc.patch("x", "scene", item, ["components", "Trigger3", "OnTime"], calls)
    play(win)
    pause(1500)
    assert not errors(win), errors(win)


@built
def test_lost_method_is_told(ready):
    win, item = ready
    win.doc.patch("x", "scene", item, ["components", "Trigger3", "OnTime"], [{"object": item, "call": "Hearer.Gone", "value": None}])
    assert field(win).rows[0].method.currentText() == "Hearer.Gone"      # выбранное не пропадает молча
    play(win)
    wait(lambda: errors(win), 20000)
    assert "Hearer.Gone" in errors(win)[0]


def test_row_is_removed_and_undone(win):
    schema.COMPONENTS["Fake"] = (schema.Field("E", "event", []),)
    try:
        item = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if "MeshRenderer" in entity["components"])
        win.doc.select("scene", [item])
        win.inspector.add_component("Fake")
        editor = next(field_editor for path, field_editor in editors(win) if path[-1] == "E")
        editor.add()
        editor.add()
        editor.rows[0].removed.emit()
        assert len(editor.rows) == 1
        win.doc.undo.undo()
        assert len(editor.rows) == 2
    finally:
        win.doc.select("scene", [])
        del schema.COMPONENTS["Fake"]
