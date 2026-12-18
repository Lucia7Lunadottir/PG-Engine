"""Её 12.12: «переименование нужно» — компонент из скрипта и из «Логики» переименовывается вместе со ссылками."""
import json

from pg_editor.core import presets, schema
from test_engine import built, wait
from test_logic_code import node, wire
from test_play import errors, game, play                         # noqa: F401
from test_prefabs import project  # noqa: F401

MOVER = """
using System;
using PG;

public partial struct Mover : IComponent
{
    public float Speed;
    int n;

    void Update(ObjectLink self)
    {
        if (++n == 5) Console.WriteLine($"SPEED {Speed}");
    }
}
"""


def rename_in_project(win, path, name):
    """Как в «Проекте»: новое имя из поля окна (связка переименует файл и скажет об этом)."""
    assert win.files.names.apply(path, name) is not None


@built
def test_script_component_is_renamed_with_every_link(game, tmp_path):     # noqa: F811
    win = game
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Mover.cs").write_text(MOVER)
    (tmp_path / "Scripts/Uses.cs").write_text("// здесь тоже есть Mover — правит она сама\n")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    cube = presets.create(win.doc, "cube")
    win.inspector.add_component("Mover")
    win.doc.patch("x", "scene", cube, ["components", "Mover", "Speed"], 7)
    (tmp_path / "Scenes/Two.pgscene").write_text(json.dumps({"format": 1, "scene": {"a": {"name": "A", "parent": None, "components": {
        "Transform": {}, "Mover": {"Speed": 3}}, "off": ["Mover"]}}}))
    (tmp_path / "Walk.pganim").write_text(json.dumps({"length": 1, "tracks": [{"kind": "Field", "target": "Arm/Mover.Speed", "keys": [[0, 1]]}]}))
    (tmp_path / "Check.pglogic").write_text(json.dumps({"format": 1, "nodes": {"h": node("HasComponent", Component="Mover"), "l": node("Log"),
                                                                                 "1": wire("h", "Result", "l", "Text")}}))
    rename_in_project(win, tmp_path / "Scripts/Mover.cs", "Runner.cs")
    wait(lambda: (tmp_path / "Scripts/Runner.cs").exists())
    assert "struct Runner : IComponent" in (tmp_path / "Scripts/Runner.cs").read_text()
    assert win.doc.data["scene"][cube]["components"]["Runner"]["Speed"] == 7 and "Mover" not in win.doc.data["scene"][cube]["components"]
    two = json.loads((tmp_path / "Scenes/Two.pgscene").read_text())["scene"]["a"]
    assert two["components"]["Runner"] == {"Speed": 3} and two["off"] == ["Runner"]                # и выключенный
    assert json.loads((tmp_path / "Walk.pganim").read_text())["tracks"][0]["target"] == "Arm/Runner.Speed"
    assert '"Component": "Runner"' in (tmp_path / "Check.pglogic").read_text()
    said = [x for _l, x in win.lines]
    assert any("Uses.cs" in x for x in said), said[-5:]                                         # про свой скрипт — сказали
    wait(lambda: not win.play.building and "Runner" in schema.COMPONENTS, 60000)              # «Свойства» знают новое имя
    win.doc.undo.undo()                                                                         # отмена — ссылка в сцене назад
    assert "Mover" in win.doc.data["scene"][cube]["components"]
    win.doc.undo.redo()
    play(win)
    wait(lambda: any(x.strip() == "SPEED 7" for _l, x in win.lines), 20000)                     # работает под новым именем
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_logic_graph_rename_renames_its_component(game, tmp_path):     # noqa: F811
    win = game
    page = win.links.logic.page
    graph = {"s": node("OnStart"), "l": node("Log", Text="CLOCK"), "1": wire("s", "Do", "l", "Do")}
    (tmp_path / "Clock.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Clock.pglogic")
    win.links.logic.build()
    wait(lambda: "Clock" in page.status, 90000)
    pony = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.show_section("scene")
    win.inspector.add_component("Clock")
    win.doc.select("scene", [])
    rename_in_project(win, tmp_path / "Clock.pglogic", "Timer.pglogic")
    wait(lambda: (tmp_path / "Scripts/Logic/Timer.cs").exists())
    assert not (tmp_path / "Scripts/Logic/Clock.cs").exists()                                   # старого C# нет: компонент один
    assert "Timer" in win.doc.data["scene"][pony]["components"] and "Clock" not in win.doc.data["scene"][pony]["components"]
    wait(lambda: not win.play.building and "Timer" in schema.COMPONENTS, 60000)
    play(win)
    wait(lambda: any(x.strip() == "CLOCK" for _l, x in win.lines), 20000)
    assert not errors(win), errors(win)
    win.play.stop()


def test_only_a_matching_component_is_renamed(tmp_path):
    """Скрипт без компонента с именем файла, перенос в другую папку, другое расширение — не переименование компонента."""
    from pg_editor.core import component_rename
    (tmp_path / "Helpers.cs").write_text("public static class Helpers { }")
    (tmp_path / "Tools.cs").write_text("public partial struct Hammer : IComponent { }")
    (tmp_path / "Mover.cs").write_text("public partial struct Mover : IComponent { }")
    assert component_rename.names(tmp_path / "Helpers.cs", tmp_path / "Help.cs") is None                    # не компонент
    assert component_rename.names(tmp_path / "Tools.cs", tmp_path / "Kit.cs") is None                        # компонент зовётся иначе, чем файл
    assert component_rename.names(tmp_path / "a/Mover.cs", tmp_path / "Mover.cs") is None                    # только переложили
    assert component_rename.names(tmp_path / "Mover.txt", tmp_path / "Runner.txt") is None
    assert component_rename.renamed({"name": "Mover", "values": {"Text": "Mover"}, "file": "Mover.cs"}, "Mover", "Runner") == \
        {"name": "Mover", "values": {"Text": "Mover"}, "file": "Mover.cs"}                    # имя объекта, текст и файл — не трогаем
