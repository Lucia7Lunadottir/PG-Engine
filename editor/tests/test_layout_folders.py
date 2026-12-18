"""Папки Assets / ProjectSettings / Library, слои, теги и префабы из кода."""
import json
import os

import numpy
import pytest

from helpers import pony, run
from pg_editor.core import layers, layout, prefabs, presets
from pg_editor.engine import scripts
from test_engine import built, wait
from test_play import build, errors, game, pause, play          # noqa: F401


def old_project(win, folder):
    win.workspace.make_project(folder)
    win.input.add()
    (folder / "Models/Deep").mkdir()
    (folder / "Models/Deep/a.txt").write_text("модель")
    (folder / "Scripts/Mover.cs").write_text(scripts.script_text("Mover"))
    (folder / ".git").mkdir()
    win.workspace.save()


def tree(folder):
    return {path.relative_to(folder).as_posix(): path.read_bytes() for path in folder.rglob("*") if path.is_file() and not any(x in (".pg", "Library") for x in path.relative_to(folder).parts)}


def test_migration_keeps_every_file(win, tmp_path, monkeypatch):
    old_project(win, tmp_path)
    before = tree(tmp_path)
    monkeypatch.setattr("pg_editor.app.workspace.QMessageBox.question", lambda *arguments: __import__("PyQt6.QtWidgets", fromlist=["QMessageBox"]).QMessageBox.StandardButton.Yes)
    scene = json.dumps(win.doc.data["scene"], sort_keys=True)
    win.workspace.migrate()
    assert win.workspace.project == str(tmp_path / "Assets") and json.dumps(win.doc.data["scene"], sort_keys=True) == scene
    after = tree(tmp_path)
    for name, data in before.items():
        home = name if name in ("Game.csproj", "Game.slnx") else f"ProjectSettings/{name}" if name == "Input.pginput" else f"Assets/{name}"
        assert home in after and (after[home] == data or name == "Game.csproj"), name
    text = after["Game.csproj"].decode()
    assert 'Include="Assets/Scripts/**/*.cs"' in text and "Library/bin/" in text and ".pg/" not in text
    assert (tmp_path / ".git").is_dir() and "/Library/" in (tmp_path / ".gitignore").read_text()
    assert any(action["name"] == "Action1" for action in win.doc.data["input"].values())
    told = []
    monkeypatch.setattr("pg_editor.app.workspace.QMessageBox.information", lambda *arguments: told.append(arguments[-1]))
    win.workspace.migrate()
    assert told                                                  # второй раз не переносится
    win.workspace.show_project(str(tmp_path) + "/")              # и открывается, какую папку ни выбери
    assert win.workspace.project == str(tmp_path / "Assets")
    win.workspace.show_project(tmp_path / "Assets")
    assert win.workspace.project == str(tmp_path / "Assets")


def test_failed_migration_puts_everything_back(win, tmp_path, monkeypatch):
    old_project(win, tmp_path)
    before, real, count = tree(tmp_path), os.rename, [0]

    def rename(old_path, new_path):
        count[0] += 1
        if count[0] == 4:
            raise OSError("диск полон")
        real(old_path, new_path)
    monkeypatch.setattr("pg_editor.core.layout.os.rename", rename)
    with pytest.raises(OSError):
        layout.migrate(tmp_path)
    assert tree(tmp_path) == before and layout.can_migrate(tmp_path)


def test_unity_project_is_not_mistaken_for_ours(tmp_path):
    for name in ("Assets", "ProjectSettings", "Library"):
        (tmp_path / name).mkdir()
    assert layout.content(tmp_path) == tmp_path and not layout.can_migrate(tmp_path)
    assert layout.library(tmp_path / "Assets") == tmp_path / "Assets/.pg"


# --- слои и теги ---------------------------------------------------------------------------------
def test_layers_window_and_inspector(win, tmp_path):
    """Окно «Слои и теги» — на C# (engine/src/PG.Editor/Layers); здесь — что редактор делает по его просьбе."""
    win.workspace.make_project(tmp_path, like_unity=True)
    link = win.show_layers()
    assert link is win.layers and link.state() == {"project": True, "fixed": ["Default"], "layers": [], "tags": [], "ignore": []}
    for name in ("Enemy", "Wall"):
        assert run(win, "layers_add", kind="layers", name=name)
    for bad in ("Default", "Enemy", "враг", "a", "A B", ""):         # имя станет словом в C#; повторять нельзя
        assert not run(win, "layers_add", kind="layers", name=bad)
    assert run(win, "layers_add", kind="tags", name="Player") and not run(win, "layers_add", kind="tags", name="Player")
    assert run(win, "layers_collide", a="Enemy", b="Wall", on=False) and not run(win, "layers_collide", a="Enemy", b="Lost", on=False)
    assert json.loads((tmp_path / "ProjectSettings/Layers.pglayers").read_text()) == {"layers": ["Enemy", "Wall"], "ignore": [["Enemy", "Wall"]], "tags": ["Player"]}
    assert link.state()["ignore"] == [["Enemy", "Wall"]]
    code = (tmp_path / "Library/GameLayers.g.cs").read_text()
    assert 'PG.Layer Enemy = new("Enemy")' in code and 'PG.Tag Player = new("Player")' in code
    count = win.doc.undo.count()
    assert run(win, "layers_remove", kind="layers", name="Wall") and not run(win, "layers_remove", kind="layers", name="Wall")
    assert layers.load(tmp_path / "Assets")["ignore"] == [] and win.doc.undo.count() == count        # это файл проекта, а не правка сцены
    win.doc.select("scene", [pony(win)])
    assert run(win, "layers_and_tags") == {"layers": ["Default", "Enemy"], "tags": ["Player"]}       # из них выбирает строка «Слой / Теги» в «Свойствах»
    run(win, "set_layer", id=pony(win), layer="Enemy")
    run(win, "set_tags", id=pony(win), tags=["Player"])
    item = win.doc.data["scene"][pony(win)]
    assert item["layer"] == "Enemy" and item["tags"] == ["Player"]
    win.workspace.save()
    win.workspace.load(tmp_path / "Assets/Scenes/Main.pgscene")
    assert win.doc.data["scene"][pony(win)]["layer"] == "Enemy"
    assert run(win, "layers_remove", kind="tags", name="Player") and link.state()["tags"] == []


@pytest.mark.parametrize("raw", ["", "[]", '{"layers": 5}', '{"layers": ["bad name", 7, "Good", "Good"], "ignore": [["Good", "Lost"], 3], "tags": [null]}'])
def test_broken_layers_file(tmp_path, raw):
    (tmp_path / layers.FILE).write_text(raw)
    assert layers.load(tmp_path)["layers"] in ([], ["Good"]) and layers.load(tmp_path)["ignore"] == []
    assert not any(layers.valid_name(name) for name in ("Default", "враг", "a", "A B", ""))


# --- игра ------------------------------------------------------------------------------------------
@built
def test_spawn_layers_tags_in_new_layout(win, tmp_path, game):   # noqa: F811
    """Весь путь в новой раскладке: сборка, префаб из кода, слой, тег, удаление копии."""
    folder = tmp_path / "Новый проект"
    folder.mkdir()
    win.workspace.make_project(folder, like_unity=True)
    project = folder / "Assets"
    layers.save(project, {"layers": ["Coin"], "ignore": [], "tags": ["Gold"]})
    cube = presets.create(win.doc, "cube")
    win.doc.edit("x", "scene", {cube: {**win.doc.copy("scene", cube), "name": "Coin", "layer": "Coin", "tags": ["Gold"]}})
    prefabs.create(win.doc, cube, "Prefabs/Coin.pgprefab")       # ещё не сохранён на диск
    win.doc.edit("x", "scene", {cube: None})
    (project / "Scripts/Spawner.cs").write_text("""
public partial struct Spawner : IComponent
{
    public PrefabLink What;
    [HideInInspector] public int Step;

    void Update(in Time time)
    {
        Step++;
        if (Step == 5) What.Instantiate(new Vector3(0, 30, 0));
        if (Step == 20)
        {
            var coin = Tags.Gold.Find();
            var seen = Physics.Raycast(new Vector3(0, 60, 0), -Vector3.UnitY, out var hit, 100, Layers.Coin);
            Console.WriteLine($"COIN {coin.Name} {coin.Position.Y} {coin.Layer == Layers.Coin} {seen} {hit.Object.HasTag(Tags.Gold)}");
            coin.Destroy();
        }
        if (Step == 40) Console.WriteLine($"LEFT {Tags.Gold.FindAll().Count}");
    }
}
""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    assert (folder / "Library/bin/Game.dll").exists() and not (project / ".pg").exists()
    win.doc.select("scene", [pony(win)])
    win.inspector.add_component("Spawner")
    win.doc.patch("x", "scene", pony(win), ["components", "Spawner", "What"], "Prefabs/Coin.pgprefab")
    play(win)
    wait(lambda: any("LEFT" in x for _l, x in win.lines), 15000)
    text = [x for _l, x in win.lines]
    assert any("COIN Coin 30 True True True" in x for x in text) and any("LEFT 0" in x for x in text), text
    assert not errors(win), errors(win)


@built
def test_prefab_copy_is_used_again(win, tmp_path, game):   # noqa: F811
    """Убранная копия префаба появляется снова: видна лучу на новом месте, а на старом её нет. И мусора почти не создаёт."""
    folder = tmp_path / "Новый проект"
    folder.mkdir()
    win.workspace.make_project(folder, like_unity=True)
    project = folder / "Assets"
    layers.save(project, {"layers": ["Coin"], "ignore": [], "tags": ["Gold"]})
    cube = presets.create(win.doc, "cube")
    win.doc.edit("x", "scene", {cube: {**win.doc.copy("scene", cube), "name": "Coin", "layer": "Coin", "tags": ["Gold"]}})
    prefabs.create(win.doc, cube, "Prefabs/Coin.pgprefab")       # ещё не сохранён на диск
    win.doc.edit("x", "scene", {cube: None})
    (project / "Scripts/Spawner.cs").write_text("""
public partial struct Spawner : IComponent
{
    public PrefabLink What;
    [HideInInspector] public int Step;

    static long Memory, Busy;
    static ObjectLink Shot;

    void Update(in Time time)
    {
        Step++;
        int at = Step % 10, turn = Step / 10;
        if (turn is >= 1 and <= 5)
        {
            if (at == 0) What.Instantiate(new Vector3(turn * 10, 30, 0));
            if (at == 5)
            {
                var seen = Physics.Raycast(new Vector3(turn * 10, 60, 0), -Vector3.UnitY, out var hit, 100, Layers.Coin);
                var old = Physics.Raycast(new Vector3(turn * 10 - 10, 60, 0), -Vector3.UnitY, out _, 100, Layers.Coin);
                Console.WriteLine($"TURN {turn} {Tags.Gold.FindAll().Count} {seen} {old} {hit.Object.Position.X}");
                Tags.Gold.Find().Destroy();
            }
        }
        if (Step is >= 400 and < 1000) { if (Step % 2 == 0) Shot = What.Instantiate(new Vector3(0, 30, 0)); else Shot.Destroy(); }
        if (Step is 700 or 1100) Memory = GC.GetTotalAllocatedBytes();
        if (Step == 999) Busy = GC.GetTotalAllocatedBytes() - Memory;
        if (Step == 1399) Console.WriteLine($"GARBAGE {(GC.GetTotalAllocatedBytes() - Memory) / 299} {(Busy - (GC.GetTotalAllocatedBytes() - Memory)) / 150}");
    }
}
""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    assert (folder / "Library/bin/Game.dll").exists() and not (project / ".pg").exists()
    win.doc.select("scene", [pony(win)])
    win.inspector.add_component("Spawner")
    win.doc.patch("x", "scene", pony(win), ["components", "Spawner", "What"], "Prefabs/Coin.pgprefab")
    play(win)
    wait(lambda: any("GARBAGE" in x for _l, x in win.lines), 60000)
    text = [x for _l, x in win.lines]
    for turn in range(1, 6):
        assert any(f"TURN {turn} 1 True False {turn * 10}" in x for x in text), text
    garbage = next(int(x.split()[-1]) for x in text if "GARBAGE" in x)
    print("мусор:", next(x for x in text if "GARBAGE" in x))
    assert -1000 < garbage < 2000
    assert not errors(win), errors(win)


@built
def test_collider_follows_model(win, tmp_path, game):   # noqa: F811
    """Collider = Mesh: луч находит настоящую поверхность формы и модели из файла, а не коробку вокруг."""
    import base64
    import json
    folder = tmp_path / "Новый проект"
    folder.mkdir()
    win.workspace.make_project(folder, like_unity=True)
    project = folder / "Assets"
    # пирамида 2×2×2 м: у коробки верх везде на 2 м, у пирамиды — только в середине
    points, faces = numpy.array([[-1, 0, -1], [1, 0, -1], [1, 0, 1], [-1, 0, 1], [0, 2, 0]], "<f4"), numpy.array([0, 4, 1, 1, 4, 2, 2, 4, 3, 3, 4, 0], "<u2")
    raw = points.tobytes() + faces.tobytes()
    (project / "Models").mkdir(exist_ok=True)
    (project / "Models/Pyramid.gltf").write_text(json.dumps({
        "asset": {"version": "2.0"}, "scene": 0, "scenes": [{"nodes": [0]}], "nodes": [{"mesh": 0}],
        "meshes": [{"primitives": [{"attributes": {"POSITION": 0}, "indices": 1}]}],
        "buffers": [{"byteLength": len(raw), "uri": "data:application/octet-stream;base64," + base64.b64encode(raw).decode()}],
        "bufferViews": [{"buffer": 0, "byteLength": 60}, {"buffer": 0, "byteOffset": 60, "byteLength": 24}],
        "accessors": [{"bufferView": 0, "componentType": 5126, "count": 5, "type": "VEC3", "min": [-1, 0, -1], "max": [1, 2, 1]},
                      {"bufferView": 1, "componentType": 5123, "count": 12, "type": "SCALAR"}]}))
    for mesh, model, x in (("Cube", "Models/Pyramid.gltf", 100), ("Cone", "", 200), ("Plane", "", 300), ("Torus", "", 400)):
        item = presets.make(win.doc, "cube")
        item["components"]["Transform"]["Position"] = [x, 0, 0]
        item["components"]["MeshRenderer"].update(Mesh=mesh, Model=model)
        item["components"]["Collider"]["Shape"] = "Mesh"
        win.doc.edit("x", "scene", {f"solid{x}": item})
    (project / "Scripts/Probe.cs").write_text("""
public partial struct Probe : IComponent
{
    [HideInInspector] public int Step;

    void Update(in Time time)
    {
        if (++Step != 10) return;
        foreach (var x in new[] { 100f, 100.5f, 200f, 200.25f, 300f, 400f, 400.375f })
        {
            Physics.Raycast(new Vector3(x, 50, 0.01f), -Vector3.UnitY, out var hit, 100);
            Console.WriteLine(FormattableString.Invariant($"HIT {x} {(hit.Object.Position.X > 50 ? hit.Point.Y : -9):0.0}"));
        }
        Console.WriteLine("END");
    }
}
""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    win.doc.select("scene", [pony(win)])
    win.inspector.add_component("Probe")
    play(win)
    wait(lambda: any("END" in x for _l, x in win.lines), 20000)
    found = dict(x.split("HIT ")[1].split()[:2] for _l, x in win.lines if "HIT " in x)
    expected = {"100": 2, "100.5": 1, "200": .5, "200.25": 0, "300": 0, "400": -9, "400.375": .1}        # в дырку тора луч пролетает
    assert all(abs(float(found[key]) - value) < .11 for key, value in expected.items()), found


@built
def test_shader_cache_lives_in_library(tmp_path):
    import conftest
    from pg_editor.app.main_window import MainWindow
    from pg_editor.engine.link import EngineLink
    main_window = MainWindow(conftest._themes, EngineLink)
    main_window.show()
    main_window.workspace.make_project(tmp_path, like_unity=True)
    main_window.tabs.setCurrentWidget(main_window.game_view)
    wait(lambda: main_window.game_view.image is not None and any((tmp_path / "Library/Shaders").rglob("*.spv")), 30000)
    assert [path.name for path in (tmp_path / "Library/Shaders").iterdir()] == ["linux-x64-vulkan"]
    main_window.doc.undo.setClean()
    main_window.close()
