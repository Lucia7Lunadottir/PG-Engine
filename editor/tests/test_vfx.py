"""VFX Graph: от узлов до картинки."""
import json

import pytest
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QVector3D

from pg_editor.core import presets, schema
from pg_editor.core.assets import vfx_files
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, is_red, real, shoot, wait         # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401
from helpers import editors

TYPES = schema.GRAPHS["vfx"]


def graph(source=("Spawn", {"Rate": 3000.0, "Capacity": 9000}), start=None, output=None, steps=(), extra=(), wires=()):
    """Красные шарики. steps — шаги между рождением и рисованием, extra — {имя: (узел, поля)}, wires — (от, выход, к, вход)."""
    chain = {"s": source, "i": ("Initialize", {"Size": .6, "Lifetime": 3.0, **(start or {})}), **{f"u{index}": step for index, step in enumerate(steps)}, "o": ("OutputBillboard", output or {})}
    nodes = {key: {"type": kind, "x": 0.0, "y": 0.0, "values": {**schema.defaults(TYPES[kind].fields), **values}} for key, (kind, values) in {**chain, "red": ("Color", {"Color": "#ff0000"}), **dict(extra)}.items()}
    names = list(chain)
    links = [(name, "Particles", next_name, "Particles") for name, next_name in zip(names, names[1:])] + [("red", "RGB", "i", "Color"), *wires]
    for index, (name, out, b, inp) in enumerate(links):
        nodes[f"l{index}"] = {"type": "link", "from": [name, out], "to": [b, inp]}
    return nodes


BALL = {"ball": ("Sphere", {"Radius": 1.5})}.items()
SPREAD = (("ball", "Position", "i", "Position"),)


def show(engine, folder, nodes, **values):
    vfx_files.save(folder / "Fire.pgvfx", nodes)
    item = presets.make(engine.doc, "vfx")
    item["components"]["VisualEffect"].update(Graph="Fire.pgvfx", **values)
    engine.open_project(folder)
    engine.doc.reset({"scene": {"p": item}})


def look(engine, seconds=.8, camera=None):
    """Сколько красного видно."""
    camera = camera or OrbitCamera()
    for _ in range(int(seconds / .05)):
        pause(50)
        image = shoot(engine, camera, 1)
    return sum(is_red(image, QPointF(x, y)) for x in range(0, image.width(), 4) for y in range(0, image.height(), 4))


@built
@pytest.mark.parametrize("blend", ["Additive", "Transparent"])
@pytest.mark.parametrize("space", ["World", "Local"])
def test_seen_moved_and_gone(real, tmp_path, blend, space):      # noqa: F811
    show(real, tmp_path, graph(("Spawn", {"Rate": 3000.0, "Capacity": 9000, "Space": space}), output={"Blend": blend}, extra=BALL, wires=SPREAD))
    shoot(real, OrbitCamera())
    assert look(real) > 40
    real.doc.patch("x", "scene", "p", ["components", "Transform", "Position"], [300, 0, 0])
    gone = look(real, .5)
    assert gone == 0 if space == "Local" else gone >= 0         # мировые ещё доживают там, где родились
    far = OrbitCamera()
    far.target = QVector3D(300, 0, 0)
    assert look(real, .6, far) > 20
    real.doc.edit("x", "scene", {"p": None})
    assert look(real, .2, far) == 0


@built
def test_starter_is_alive(real, tmp_path):                       # noqa: F811
    """Новый эффект сразу что-то показывает."""
    nodes = vfx_files.starter()
    show(real, tmp_path, nodes)
    shoot(real, OrbitCamera())
    real.doc.patch("x", "scene", "p", ["components", "Transform", "Position"], [0, 0, 0])
    for _ in range(20):
        pause(50)
        lit = shoot(real, OrbitCamera(), 1)
    real.doc.patch("x", "scene", "p", ["active"], False)
    dark = shoot(real, OrbitCamera(), 3)
    assert sum(lit.pixelColor(x, y).red() > dark.pixelColor(x, y).red() + 20 for x in range(0, 400, 4) for y in range(0, 300, 4)) > 15


@built
def test_burst_happens_and_ends(real, tmp_path):                 # noqa: F811
    show(real, tmp_path, graph(("Burst", {"Count": 300, "Every": 0.0}), start={"Lifetime": 1.5}, extra=BALL, wires=SPREAD))
    shoot(real, OrbitCamera())
    real.doc.patch("x", "scene", "p", ["active"], False)
    look(real, .1)
    real.doc.patch("x", "scene", "p", ["active"], True)
    assert look(real, .5) > 20
    assert look(real, 1.8) == 0


@built
def test_gravity_pulls_and_plane_holds(real, tmp_path):          # noqa: F811
    camera = OrbitCamera()
    camera.target = QVector3D(0, -6, 0)
    extra, start = {"v": ("Vector3", {"Value": [0.0, -8.0, 0.0]})}.items(), {"Lifetime": 20.0}
    wires = (("v", "Value", "i", "Velocity"),)
    show(real, tmp_path, graph(steps=[("Update", {"Gravity": 10.0})], start=start, extra=extra, wires=wires))
    shoot(real, camera)
    look(real, 3, camera)
    vfx_files.save(tmp_path / "Fire.pgvfx", graph(steps=[("Update", {"Gravity": 10.0}), ("CollidePlane", {"Height": -6.0})], start=start, extra=extra, wires=wires))
    import os
    os.utime(tmp_path / "Fire.pgvfx", (1, 1))
    real.refresh_files()
    held = look(real, 3, camera)
    assert held > 5
    low = OrbitCamera()
    low.target = QVector3D(0, -30, 0)
    assert look(real, .3, low) == 0                             # ниже пола никого


@built
def test_falls_on_the_hill_not_through_it(real, tmp_path):       # noqa: F811
    import numpy
    from pg_editor.core.land import terrain
    nodes = graph(steps=[("Update", {"Gravity": 10.0}), ("CollideTerrain", {"Bounce": 0.0})], start={"Lifetime": 20.0}, extra=BALL, wires=SPREAD)
    show(real, tmp_path, nodes)
    land = presets.make(real.doc, "terrain")
    land["components"]["Terrain"]["Heights"] = terrain.encoded(numpy.full((129, 129), 3.0))
    real.doc.edit("x", "scene", {"t": land})
    real.doc.patch("x", "scene", "p", ["components", "Transform", "Position"], [0, 8, 0])
    camera = OrbitCamera()
    camera.target = QVector3D(0, 3, 0)
    shoot(real, camera)
    assert look(real, 3, camera) > 20                           # лежат на холме
    low = OrbitCamera()
    low.target = QVector3D(0, -8, 0)
    low.pitch = -20.0                                           # снизу вверх: земля не загораживает
    assert look(real, .3, low) == 0
    real.doc.patch("x", "scene", "t", ["active"], False)
    assert look(real, 3, low) > 5                               # земли не стало: полетели вниз


@built
def test_named_number_is_set_by_object_and_editing_changes_picture(real, tmp_path):      # noqa: F811
    nodes = graph(extra={**dict(BALL), "power": ("Float", {"Value": .6, "Name": "Big"})}.items(), wires=(*SPREAD, ("power", "Value", "o", "Size")))
    assert [(field.name, field.kind, field.default) for field in vfx_files.exposed(nodes)] == [("Big", "float", .6)]
    show(real, tmp_path, nodes)
    shoot(real, OrbitCamera())
    usual = look(real)
    real.doc.patch("x", "scene", "p", ["components", "VisualEffect", "Values"], {"Big": 0.0})
    assert look(real) == 0 < usual
    real.doc.patch("x", "scene", "p", ["components", "VisualEffect", "Values"], {})
    assert look(real) > usual * .5
    nodes["red"]["values"]["Color"] = "#00ff00"                  # правят на вкладке, в файле ещё старое
    real.send(type="vfx", vfx={"Fire.pgvfx": nodes})
    assert look(real) == 0


@built
def test_every_node_compiles(real, tmp_path):                    # noqa: F811
    """Каждый узел и каждый его выход подключён к рождению, к кадру и к рисованию; у самого узла заняты все входы."""
    flow = {"Spawn", "Burst", "Initialize", "OutputBillboard", "OutputMesh", "Comment", "Reroute"}     # рамка и перегиб — для глаз
    ports = {"vec3": "Force", "any": "Force", "vec2": "Force", "float": "Drag"}
    for number, (kind, node) in enumerate((key, value) for key, value in TYPES.items() if key not in flow):
        if "Particles" in node.inputs:
            nodes = graph(steps=[(kind, {})], extra={"x": ("Float", {}), "y": ("Vector3", {})}.items(),
                          wires=[("x" if input == "float" else "y", "Value", "u0", input_key) for input_key, input in node.inputs.items() if input != "particles"])
        else:
            wires = [("x" if input in ("float", "any") else "y", "Value", "n", input_key) for input_key, input in node.inputs.items()]
            for out, output in node.outputs.items():
                wires += [("n", out, "u0", ports[output]), ("n", out, "i", "Position" if output != "float" else "Spin"), ("n", out, "o", "Color" if output != "float" else "Alpha")]
            nodes = graph(steps=[("Update", {})], extra={"x": ("Float", {}), "y": ("Vector3", {}), "n": (kind, {})}.items(), wires=wires)
        name = f"N{number}.pgvfx"
        vfx_files.save(tmp_path / name, nodes)
        item = presets.make(real.doc, "vfx")
        item["components"]["VisualEffect"]["Graph"] = name
        if not number:
            real.open_project(tmp_path)
        real.doc.reset({"scene": {"p": item}})
        assert not shoot(real, OrbitCamera(), 2).isNull(), kind
        pause(30)
        shoot(real, OrbitCamera(), 3)
        assert real.alive and not real.lost_list, kind


@built
@pytest.mark.parametrize("text", ["", "junk", "{}", '{"nodes": 5}', '{"nodes": {"s": {"type": "Spawn"}}}'])
def test_broken_file_is_harmless(real, tmp_path, text):          # noqa: F811
    (tmp_path / "Fire.pgvfx").write_text(text)
    item = presets.make(real.doc, "vfx")
    item["components"]["VisualEffect"]["Graph"] = "Fire.pgvfx"
    real.open_project(tmp_path)
    real.doc.reset({"scene": {"p": item}})
    assert not shoot(real, OrbitCamera(), 4).isNull()


@built
def test_code_controls_the_effect(game, tmp_path):               # noqa: F811
    win, doc = game, game.doc
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] == "Pony"]:
        doc.edit("x", "scene", {pony_id: None})
    nodes = graph(extra={**dict(BALL), "tint": ("Color", {"Color": "#0000ff", "Name": "Tint"})}.items(), wires=(*SPREAD, ("tint", "RGB", "o", "Color")))
    vfx_files.save(tmp_path / "Fire.pgvfx", nodes)
    item = presets.create(doc, "vfx")
    doc.patch("x", "scene", item, ["components", "VisualEffect"], {"Graph": "Fire.pgvfx", "PlayOnAwake": False, "Values": {}})
    doc.patch("x", "scene", item, ["components", "Transform", "Position"], [0.0, 1.5, 0.0])
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Fire.cs").write_text("""public partial struct Fire : IComponent { public ObjectLink Effect; int n; void Update() { n++;
        if (n == 100) { Vfx.Play(Effect); Vfx.Set(Effect, "Tint", new Vector3(1, 0, 0)); } if (n == 60 || n == 260) Console.WriteLine("AT " + n); } }""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    presets.create(doc, "empty")
    win.inspector.add_component("Fire")
    doc.patch("x", "scene", doc.selection["scene"][0], ["components", "Fire", "Effect"], item)
    play(win)

    def reds():
        image = win.game_view.image
        return sum(is_red(image, QPointF(x, y)) for x in range(0, image.width(), 4) for y in range(0, image.height(), 4))
    wait(lambda: any(text == "AT 60" for _l, text in win.lines), 20000)
    assert reds() == 0
    wait(lambda: any(text == "AT 260" for _l, text in win.lines), 30000)
    assert reds() > 15 and not errors(win), errors(win)


# --- редактор -------------------------------------------------------------------------------------
def test_new_file_opens_edits_and_saves(game, tmp_path):         # noqa: F811
    win = game
    made = []
    win.effects.made.connect(made.append)
    win.effects.new(tmp_path)
    path = made[0]
    assert path.endswith(".pgvfx")
    key = path.rpartition("/")[2]
    win.files.open_vfx.emit(path)
    assert win.tabs.currentWidget() is win.vfx_page.host and len(win.vfx_page.nodes()) == len([record for record in vfx_files.starter().values() if record["type"] != "link"])
    number = win.vfx_page.edits.add("Float", 0, 600)
    win.doc.patch("x", "vfx", number, ["values", "Name"], "Power")
    assert [field.name for field in schema.EFFECTS[key]] == ["Power"]
    win.workspace.save()
    saved = json.loads((tmp_path / key).read_text())
    assert any(node.get("values", {}).get("Name") == "Power" for node in saved["nodes"].values())
    # у объекта с этим эффектом появилось поле Power
    item = presets.create(win.doc, "vfx")
    win.doc.patch("x", "scene", item, ["components", "VisualEffect", "Graph"], key)
    win.tabs.setCurrentWidget(win.scene_page)
    win.doc.select("scene", [])
    win.doc.select("scene", [item])
    editor = next(field_editor for path, field_editor in editors(win) if path == ("components", "VisualEffect", "Values", "Power"))
    editor.edited.emit(5.0)
    assert win.doc.data["scene"][item]["components"]["VisualEffect"]["Values"] == {"Power": 5.0}


def test_blocks_flow_top_to_bottom():
    """Её 14.12: блоки VFX — столбиком, как в VFX Graph: поток частиц входит сверху, выходит снизу; значения — сбоку."""
    from pg_editor.app.graph_link import GraphLink
    from pg_editor.core.document import Document
    doc = Document()
    doc.data["vfx"] = vfx_files.starter()
    link = GraphLink(doc, "vfx")
    nodes = {node["type"]: node for node in link.state()["nodes"]}
    update = nodes["Update"]
    kinds = {(name, side): kind for side in ("inputs", "outputs") for name, kind, _color in update[side]}
    # поток частиц (particles) окно ставит над узлом и под ним, остальное — сбоку: GraphLayout.Ports, тест GraphLayoutTests на C#
    assert kinds["Particles", "inputs"] == kinds["Particles", "outputs"] == "particles" and kinds["Force", "inputs"] != "particles"
    assert all(wire["down"] for wire in link.state()["links"] if wire["from"][1] == "Particles")
    chain = [nodes[node_key] for node_key in vfx_files.CHAIN]
    height = lambda node: link.edits.height(doc.data["vfx"][node["id"]])        # noqa: E731
    assert all(node_record["y"] + height(node_record) < node["y"] and node_record["x"] == node["x"] for node_record, node in zip(chain, chain[1:]))
