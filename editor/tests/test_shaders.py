"""Материалы и Shader Graph: видно ли это на картинке."""
from collections import Counter
import json

import pytest
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QColor

from pg_editor.core import presets, schema, shader_files
from pg_editor.scene.camera import OrbitCamera
from test_assets import CENTRE, png, show
from test_resident import red_box
from test_prefabs import project                                 # noqa: F401
from test_engine import built, is_red, real, shoot               # noqa: F401


def node(kind, **values):
    return {"type": kind, "x": 0, "y": 0, "values": values}


def wire(a, out, b, inp):
    return {"type": "link", "from": [a, out], "to": [b, inp]}


def graph(folder, nodes, **own):
    (folder / "G.pgshader").write_text(json.dumps({"nodes": nodes}))
    (folder / "G.pgmat").write_text(json.dumps({"Shader": "G.pgshader", "Values": own}))


RED = {"s": node("Surface"), "c": node("Color", Color="#ff0000", Name="Paint"), "w": wire("c", "RGB", "s", "Color")}


def middle(image):
    return QColor(image.pixel(CENTRE.toPoint()))


@built
def test_graph_colours_the_object(real, tmp_path):               # noqa: F811
    graph(tmp_path, RED)
    assert is_red(show(real, tmp_path, Material="G.pgmat"), CENTRE)
    graph(tmp_path, RED, Paint="#ffffff")                        # материал поменял цвет, не трогая граф
    real.refresh_files()
    assert not is_red(show(real, tmp_path, Material="G.pgmat"), CENTRE)


@built
@pytest.mark.parametrize("bad", [{}, {"s": node("Surface"), "w": wire("x", "a", "s", "Color")}, {"s": node("Surface"), "a": node("Nope"), "w": wire("a", "x", "s", "Color")},
                                 {"s": node("Surface"), "a": node("Add"), "b": node("Add"), "1": wire("a", "Result", "b", "A"), "2": wire("b", "Result", "a", "A"), "3": wire("a", "Result", "s", "Color")}])
def test_bad_graph_does_not_crash(real, tmp_path, bad):          # noqa: F811
    graph(tmp_path, bad)
    assert middle(show(real, tmp_path, Material="G.pgmat")).isValid()


EVERY = [k for k, n in schema.GRAPHS["shader"].items() if k not in ("Surface", "Texture", "SampleVAT")]


@built
def test_every_node_compiles(real, tmp_path):                    # noqa: F811
    """Все узлы разом, без проводов на входе, складываются в цвет: если хоть один не собрался, куба не видно."""
    nodes, last = {"s": node("Surface", Style="Unlit"), "r": node("Color", Color="#ff0000"), "z": node("Float", Value=0)}, "r"
    for n, kind in enumerate(EVERY):
        out = next(iter(schema.GRAPHS["shader"][kind].outputs))
        nodes |= {f"n{n}": node(kind), f"m{n}": node("Multiply"), f"a{n}": node("Add"), f"{n}1": wire(f"n{n}", out, f"m{n}", "A"), f"{n}2": wire("z", "Value", f"m{n}", "B"),
                  f"{n}3": wire(last, "RGB" if last == "r" else "Result", f"a{n}", "A"), f"{n}4": wire(f"m{n}", "Result", f"a{n}", "B")}
        last = f"a{n}"
    graph(tmp_path, nodes | {"end": wire(last, "Result", "s", "Color")})
    assert is_red(show(real, tmp_path, Material="G.pgmat"), CENTRE)


@built
@pytest.mark.parametrize("port,blend", [("Normal", "Opaque"), ("Metallic", "Opaque"), ("Roughness", "Opaque"), ("Emission", "Opaque"),
                                        ("Alpha", "Cutout"), ("Alpha", "Transparent"), ("Alpha", "Additive")])
def test_every_output_compiles(real, tmp_path, port, blend):     # noqa: F811
    png(tmp_path / "n.png", (128, 128, 255))
    source = {"t": node("Texture", File="n.png"), "n": node("SampleNormal"), "tw": wire("t", "Texture", "n", "Texture")} if port == "Normal" else {"n": node("Float", Value=.2 if port == "Metallic" else 1)}
    nodes = RED | source | {"p": wire("n", "Normal" if port == "Normal" else "Value", "s", port), "s": node("Surface", Blend=blend, TwoSided=True)}
    graph(tmp_path, nodes)
    color = middle(show(real, tmp_path, Material="G.pgmat"))
    assert color.red() > 60, color.name()


def material(folder, **values):
    (folder / "M.pgmat").write_text(json.dumps({**schema.defaults(schema.MATERIAL), **values}))


@built
@pytest.mark.parametrize("style", ["Lit", "Toon", "Unlit"])
def test_styles(real, tmp_path, style):                          # noqa: F811
    material(tmp_path, Style=style, Color="#ff0000")
    assert is_red(show(real, tmp_path, Material="M.pgmat"), CENTRE)


def lit(engine, folder, mesh="Cube"):
    """Куб под солнцем сбоку, без неба."""
    cube, sun = presets.make(engine.doc, "cube"), presets.make(engine.doc, "light")
    cube["components"]["Transform"].update(Position=[0, 1, 0], Scale=[5, 5, 5])
    cube["components"]["MeshRenderer"].update(Mesh=mesh, Material="M.pgmat")
    sun["components"]["Transform"]["Rotation"] = [-40, 30, 0]
    engine.project = str(folder)
    engine.doc.reset({"scene": {"a": cube, "s": sun}})
    return shoot(engine, OrbitCamera())


@built
def test_normal_map_changes_light(real, tmp_path):               # noqa: F811
    png(tmp_path / "flat.png", (128, 128, 255))
    png(tmp_path / "left.png", (30, 128, 190))
    png(tmp_path / "right.png", (226, 128, 190))
    found = {}
    for name in ("", "flat.png", "left.png", "right.png"):
        material(tmp_path, NormalMap=name)
        real.refresh_files()
        found[name] = middle(lit(real, tmp_path)).lightness()
    assert abs(found[""] - found["flat.png"]) < 6 and abs(found["left.png"] - found["right.png"]) > 10, found


@built
def test_toon_has_few_shades(real, tmp_path):                    # noqa: F811
    shades = {}
    for style in ("Lit", "Toon"):
        material(tmp_path, Style=style, Color="#ff0000")
        real.refresh_files()
        image = lit(real, tmp_path, "Sphere")
        found = Counter(image.pixelColor(x, y).red() // 6 for x in range(170, 230, 2) for y in range(120, 180, 2))
        shades[style] = found.most_common(1)[0][1] / found.total()      # какую часть шара занимает самый частый оттенок
    assert shades["Toon"] > shades["Lit"] * 1.25, shades


@built
@pytest.mark.parametrize("model", [False, True])
def test_vertices_move(real, tmp_path, model):                   # noqa: F811
    """Куб уезжает вбок: и готовая форма, и модель из файла, которую рисует пачка."""
    red_box(tmp_path / "Box.gltf")
    kind = {"Model": "Box.gltf"} if model else {}
    nodes = RED | {"v": node("Combine"), "f": node("Float", Value=0), "x": wire("f", "Value", "v", "G"), "o": wire("v", "RGB", "s", "VertexOffset")}
    graph(tmp_path, nodes)
    assert is_red(show(real, tmp_path, Material="G.pgmat", **kind), CENTRE)
    nodes["f"]["values"]["Value"] = 30
    graph(tmp_path, nodes)
    real.refresh_files()
    assert not is_red(show(real, tmp_path, Material="G.pgmat", **kind), CENTRE)


@built
def test_every_node_compiles_for_vertices(real, tmp_path):       # noqa: F811
    nodes, last = {"s": node("Surface"), "z": node("Float", Value=0), **{k: v for k, v in RED.items() if k != "s"}}, "z"
    for n, kind in enumerate(EVERY):
        out = next(iter(schema.GRAPHS["shader"][kind].outputs))
        nodes |= {f"n{n}": node(kind), f"a{n}": node("Add"), f"{n}1": wire(f"n{n}", out, f"a{n}", "A"), f"{n}2": wire(last, "Value" if last == "z" else "Result", f"a{n}", "B")}
        last = f"a{n}"
    zero = {"m": node("Multiply"), "e1": wire(last, "Result", "m", "A"), "e2": wire("z", "Value", "m", "B"), "e3": wire("m", "Result", "s", "VertexOffset")}
    graph(tmp_path, nodes | zero)
    assert is_red(show(real, tmp_path, Material="G.pgmat"), CENTRE)


@built
def test_cutout_makes_holes(real, tmp_path):                     # noqa: F811
    graph(tmp_path, RED | {"s": node("Surface", Blend="Cutout", Cutoff=.5), "f": node("Float", Value=0), "a": wire("f", "Value", "s", "Alpha")})
    assert not is_red(show(real, tmp_path, Material="G.pgmat"), CENTRE)


def test_shader_file_is_opened_edited_and_saved(project, tmp_path):     # noqa: F811
    win = project
    win.shaders.new(tmp_path)
    path = next(tmp_path.glob("*.pgshader"))
    key, view = path.name, win.shader_page.view
    assert win.tabs.currentWidget() is win.shader_page and len(view.nodes()) == 2 and schema.SHADERS[key][0].name == "Color"
    item = next(i for i, n in view.nodes().items() if n.kind == "Color")
    win.doc.patch("x", "shader", item, ["values", "Color"], "#00ff00")
    noise = view.add("Noise", QPointF(0, 300))
    win.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    saved = shader_files.load(path)
    assert saved[item]["values"]["Color"] == "#00ff00" and noise in saved and "file" not in saved[noise]
    assert json.loads((tmp_path / "Scenes/Main.pgscene").read_text())["shader"] == {}
    win.assets.open_settings(next(tmp_path.glob("*.pgmat")))
    assert "Color" in [p[-1] for p, _e in win.inspector.editors if p[0] == "Values"]
    win.doc.load(str(tmp_path / "Scenes/Main.pgscene"))         # другая сцена — граф остался
    assert len(view.nodes()) == 3


def test_two_copies_of_a_shader_do_not_mix(project, tmp_path):   # noqa: F811
    win = project
    win.shaders.new(tmp_path)
    first = next(tmp_path.glob("*.pgshader"))
    (tmp_path / "Copy.pgshader").write_bytes(first.read_bytes())
    win.shaders.open(tmp_path / "Copy.pgshader")
    assert len(win.shader_page.view.nodes()) == 2
    win.shaders.open(first)
    win.doc.delete("x", "shader", list(win.shader_page.view.nodes()))
    win.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    assert shader_files.load(first) == {} and len(shader_files.load(tmp_path / "Copy.pgshader")) == 3


def test_broken_shader_is_refused(project, tmp_path, monkeypatch):       # noqa: F811
    told = []
    monkeypatch.setattr(project.workspace, "error", lambda *a: told.append(a))
    for text in ("[]", "{}", '{"nodes": {"a": 5}}', '{"nodes": {"a": {"type": "Nope", "x": 0, "y": 0}}}', "junk"):
        (tmp_path / "bad.pgshader").write_text(text)
        project.shaders.open(tmp_path / "bad.pgshader")
    assert len(told) == 5
