"""Материалы и Shader Graph: видно ли это на картинке."""
from collections import Counter
import json

import pytest
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QColor

from pg_editor.core import presets, schema
from pg_editor.core.assets import shader_files
from pg_editor.scene.camera import OrbitCamera
from test_assets import CENTRE, png, show
from test_resident import red_box
from test_prefabs import project                                 # noqa: F401
from test_engine import built, is_red, real, shoot               # noqa: F401
from helpers import editors, run, shown_fields


def node(kind, **values):
    return {"type": kind, "x": 0, "y": 0, "values": values}


def wire(source, out, target, inp):
    return {"type": "link", "from": [source, out], "to": [target, inp]}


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
def test_reroutes_and_comment_change_nothing(real, tmp_path):     # noqa: F811
    """Её 11.12: рамка и перегибы провода в Shader Graph — только для глаз: цвет через два перегиба тот же; C в окне
    графа делает рамку вокруг выделенного, перегиб берёт тип пришедшего провода."""
    bent = {"s": node("Surface"), "c": node("Color", Color="#ff0000"), "r1": node("Reroute"), "r2": node("Reroute"),
            "note": node("Comment", Text="цвет"), "1": wire("c", "RGB", "r1", "In"), "2": wire("r1", "Out", "r2", "In"), "3": wire("r2", "Out", "s", "Color")}
    graph(tmp_path, bent)
    assert is_red(show(real, tmp_path, Material="G.pgmat"), CENTRE)
    from pg_editor.core.logic import ports as logic_ports
    assert logic_ports.ports("shader", bent["r2"], bent) == ({"In": "vec3"}, {"Out": "vec3"}) or \
        logic_ports.ports("shader", bent["r2"], bent)[1]["Out"] == schema.GRAPHS["shader"]["Color"].outputs["RGB"]


@built
@pytest.mark.parametrize("bad", [{}, {"s": node("Surface"), "w": wire("x", "a", "s", "Color")}, {"s": node("Surface"), "a": node("Nope"), "w": wire("a", "x", "s", "Color")},
                                 {"s": node("Surface"), "a": node("Add"), "b": node("Add"), "1": wire("a", "Result", "b", "A"), "2": wire("b", "Result", "a", "A"), "3": wire("a", "Result", "s", "Color")}])
def test_bad_graph_does_not_crash(real, tmp_path, bad):          # noqa: F811
    graph(tmp_path, bad)
    assert middle(show(real, tmp_path, Material="G.pgmat")).isValid()


EVERY = [key for key, value in schema.GRAPHS["shader"].items() if key not in ("Surface", "Texture", "SampleVAT", "Comment", "Reroute")]


@built
def test_every_node_compiles(real, tmp_path):                    # noqa: F811
    """Все узлы разом, без проводов на входе, складываются в цвет: если хоть один не собрался, куба не видно."""
    nodes, last = {"s": node("Surface", Style="Unlit"), "r": node("Color", Color="#ff0000"), "z": node("Float", Value=0)}, "r"
    for index, kind in enumerate(EVERY):
        out = next(iter(schema.GRAPHS["shader"][kind].outputs))
        nodes |= {f"n{index}": node(kind), f"m{index}": node("Multiply"), f"a{index}": node("Add"), f"{index}1": wire(f"n{index}", out, f"m{index}", "A"), f"{index}2": wire("z", "Value", f"m{index}", "B"),
                  f"{index}3": wire(last, "RGB" if last == "r" else "Result", f"a{index}", "A"), f"{index}4": wire(f"m{index}", "Result", f"a{index}", "B")}
        last = f"a{index}"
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
@pytest.mark.parametrize("style", ["Lit", "Toon", "Skin", "Cloth", "Unlit"])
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
@pytest.mark.parametrize("model", [False, True])
def test_tessellation_bends_a_flat_face(real, tmp_path, model):  # noqa: F811
    """Бугор посреди грани: у самой грани точки только по углам, без дробления она осталась бы плоской."""
    red_box(tmp_path / "Box.gltf")
    heights = {}
    for size in (0, 4):
        nodes = RED | {"s": node("Surface", Style="Unlit", Tessellation=size), "p": node("WorldPosition"), "x": node("Split"), "k": node("Multiply", B=3.14159), "q": node("Cosine"), "u": node("Saturate"),
                       "v": node("Combine"), "1": wire("p", "Position", "x", "X"), "2": wire("x", "R", "k", "A"), "3": wire("k", "Result", "q", "X"), "4": wire("q", "Result", "u", "X"),
                       "5": wire("u", "Result", "v", "G"), "6": wire("v", "RGB", "s", "VertexOffset")}
        graph(tmp_path, nodes)
        image = scene(real, tmp_path, (0, 2, "G.pgmat"), **({"Model": "Box.gltf"} if model else {}))
        tops = [next((y for y in range(300) if is_red(image, QPointF(x, y))), None) for x in range(150, 250)]
        heights[size] = len(set(tops) - {None})         # сколько разных высот у верхнего края
    assert heights[0] <= 3 and heights[4] > 8, heights


@built
def test_every_node_compiles_for_vertices(real, tmp_path):       # noqa: F811
    nodes, last = {"s": node("Surface"), "z": node("Float", Value=0), **{key: value for key, value in RED.items() if key != "s"}}, "z"
    for index, kind in enumerate(EVERY):
        out = next(iter(schema.GRAPHS["shader"][kind].outputs))
        nodes |= {f"n{index}": node(kind), f"a{index}": node("Add"), f"{index}1": wire(f"n{index}", out, f"a{index}", "A"), f"{index}2": wire(last, "Value" if last == "z" else "Result", f"a{index}", "B")}
        last = f"a{index}"
    zero = {"m": node("Multiply"), "e1": wire(last, "Result", "m", "A"), "e2": wire("z", "Value", "m", "B"), "e3": wire("m", "Result", "s", "VertexOffset")}
    graph(tmp_path, nodes | zero)
    assert is_red(show(real, tmp_path, Material="G.pgmat"), CENTRE)


@built
def test_parallax_shifts_the_picture(real, tmp_path):            # noqa: F811
    """Дно (чёрная карта высот) видно со сдвигом, верх (белая) — без сдвига."""
    pictures = {}
    for name, height in (("top", 255), ("bottom", 0)):
        png(tmp_path / "h.png", (height, height, height))
        nodes = {"s": node("Surface", Style="Unlit"), "t": node("Texture", File="h.png"), "p": node("Parallax", Depth=.3, Steps=32), "c": node("Checker", Scale=6),
                 "1": wire("t", "Texture", "p", "Texture"), "2": wire("p", "UV", "c", "UV"), "3": wire("c", "Value", "s", "Color")}
        graph(tmp_path, nodes)
        real.refresh_files()
        image = show(real, tmp_path, Material="G.pgmat")
        pictures[name] = [image.pixelColor(x, y).lightness() > 128 for x in range(170, 230) for y in range(120, 180)]
    changed = sum(first_pixel != second_pixel for first_pixel, second_pixel in zip(*pictures.values()))
    assert 20 < sum(pictures["top"]) and changed > 60, changed


@built
@pytest.mark.parametrize("model", [False, True])
def test_outline(real, tmp_path, model):                         # noqa: F811
    """Вокруг белого куба появляется красная кромка, а сам он остаётся белым."""
    red_box(tmp_path / "Box.gltf")
    kind, found = {"Model": "Box.gltf"} if model else {}, []
    for width in (0, 20):
        material(tmp_path, Style="Unlit", Outline=width, OutlineColor="#ff0000")
        real.refresh_files()
        image = show(real, tmp_path, Material="M.pgmat", **kind)
        assert not is_red(image, CENTRE)
        found.append(sum(is_red(image, QPointF(x, y)) for x in range(0, 400, 2) for y in range(0, 300, 2)))
    assert found[0] == 0 and found[1] > 20, found


def scene(engine, folder, *cubes, **mesh):
    """Кубы друг за другом: (расстояние до камеры, размер, материал)."""
    items = {"sky": presets.make(engine.doc, "sky")}
    camera = OrbitCamera()
    camera.look_from("front")
    for index, (z, size, look) in enumerate(cubes):
        cube = presets.make(engine.doc, "cube")
        cube["components"]["Transform"].update(Position=[camera.target.x(), camera.target.y(), z], Scale=[size, size, .2])
        cube["components"]["MeshRenderer"].update(Material=look, **mesh)
        items[f"c{index}"] = cube
    engine.project = str(folder)
    engine.doc.reset({"scene": items})
    engine.refresh_files()
    return shoot(engine, camera, 3)          # глубина для стекла — из прошлого кадра


@built
@pytest.mark.parametrize("mode", ["Inside", "Outside", "None"])
def test_stencil(real, tmp_path, mode):                          # noqa: F811
    """Красный за «окном»: Inside виден только там, где окно оставило след; Outside — только мимо."""
    (tmp_path / "Hole.pgmat").write_text(json.dumps({**schema.defaults(schema.MATERIAL), "Style": "Unlit", "Stencil": "Write", "Color": "#0000ff"}))
    (tmp_path / "Red.pgmat").write_text(json.dumps({**schema.defaults(schema.MATERIAL), "Style": "Unlit", "Stencil": mode, "Color": "#ff0000"}))
    near, far = (2, -2)
    image = scene(real, tmp_path, (far, 1, "Hole.pgmat"), (near, 3, "Red.pgmat"))
    inside, edge = is_red(image, CENTRE), is_red(image, QPointF(CENTRE.x() + 24, CENTRE.y()))
    assert (inside, edge) == {"Inside": (True, False), "Outside": (False, True), "None": (True, True)}[mode]


@built
def test_glass_shows_what_is_behind(real, tmp_path):             # noqa: F811
    material(tmp_path, Style="Unlit", Color="#ff0000")
    (tmp_path / "M.pgmat").rename(tmp_path / "Back.pgmat")
    nodes = {"s": node("Surface", Style="Unlit", Blend="Transparent"), "c": node("SceneColor"), "w": wire("c", "RGB", "s", "Color")}
    graph(tmp_path, nodes)
    assert is_red(scene(real, tmp_path, (-2, 3, "Back.pgmat"), (2, 2, "G.pgmat")), CENTRE)
    # глубина: от стекла до задней стены четыре метра, делим на восемь
    deep = {"s": nodes["s"], "d": node("SceneDepth"), "m": node("Multiply"), "k": node("Float", Value=.125), "1": wire("d", "Meters", "m", "A"), "2": wire("k", "Value", "m", "B"), "3": wire("m", "Result", "s", "Color")}
    graph(tmp_path, deep)
    far = middle(scene(real, tmp_path, (-2, 3, "Back.pgmat"), (2, 2, "G.pgmat"))).lightness()
    near = middle(scene(real, tmp_path, (1, 3, "Back.pgmat"), (2, 2, "G.pgmat"))).lightness()
    assert 10 < near < far - 30 < 225, (near, far)


@built
def test_cutout_makes_holes(real, tmp_path):                     # noqa: F811
    graph(tmp_path, RED | {"s": node("Surface", Blend="Cutout", Cutoff=.5), "f": node("Float", Value=0), "a": wire("f", "Value", "s", "Alpha")})
    assert not is_red(show(real, tmp_path, Material="G.pgmat"), CENTRE)


def new_shader(win, folder):
    """Новый шейдер, открытый на вкладке."""
    win.shaders.new(folder)
    path = next(folder.glob("*.pgshader"))
    win.shaders.open(path)
    return path


def test_shader_comes_alone(project, tmp_path):                  # noqa: F811
    project.shaders.new(tmp_path)
    assert len(list(tmp_path.glob("*.pgshader"))) == 1 and not list(tmp_path.glob("*.pgmat"))


def test_renamed_shader_is_saved_under_its_new_name(project, tmp_path):  # noqa: F811
    win, old = project, new_shader(project, tmp_path)
    win.doc.patch("x", "shader", next(iter(win.shader_page.nodes())), ["x"], 77.0)
    old.rename(tmp_path / "Вода.pgshader")
    win.renames.moved(old, tmp_path / "Вода.pgshader")
    assert win.shader_page.file == "Вода.pgshader" and len(win.shader_page.nodes()) == 2 and set(schema.SHADERS) == {"Вода.pgshader"}
    win.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    assert [path.name for path in tmp_path.glob("*.pgshader")] == ["Вода.pgshader"] and any(record.get("x") == 77 for record in shader_files.load(tmp_path / "Вода.pgshader").values())


def test_shader_file_is_opened_edited_and_saved(project, tmp_path):     # noqa: F811
    win = project
    path = new_shader(win, tmp_path)
    (tmp_path / "M.pgmat").write_text(json.dumps({"Shader": path.name}))
    key, view = path.name, win.shader_page
    assert win.tabs.currentWidget() is win.shader_page.host and len(view.nodes()) == 2 and schema.SHADERS[key][0].name == "Color"
    item = next(node_key for node_key, node_record in view.nodes().items() if node_record["type"] == "Color")
    win.doc.patch("x", "shader", item, ["values", "Color"], "#00ff00")
    noise = view.edits.add("Noise", 0, 300)
    win.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    saved = shader_files.load(path)
    assert saved[item]["values"]["Color"] == "#00ff00" and noise in saved and "file" not in saved[noise]
    assert json.loads((tmp_path / "Scenes/Main.pgscene").read_text())["shader"] == {}
    win.assets.open_settings(next(tmp_path.glob("*.pgmat")))
    assert "Color" in [path[-1] for path, _e in editors(win) if path[0] == "Values"]
    win.doc.load(str(tmp_path / "Scenes/Main.pgscene"))         # другая сцена — граф остался
    assert len(view.nodes()) == 3


def test_two_copies_of_a_shader_do_not_mix(project, tmp_path):   # noqa: F811
    win = project
    first = new_shader(win, tmp_path)
    (tmp_path / "Copy.pgshader").write_bytes(first.read_bytes())
    win.shaders.open(tmp_path / "Copy.pgshader")
    assert len(win.shader_page.nodes()) == 2
    win.shaders.open(first)
    win.doc.delete("x", "shader", list(win.shader_page.nodes()))
    win.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    assert shader_files.load(first) == {} and len(shader_files.load(tmp_path / "Copy.pgshader")) == 3


def test_broken_shader_is_refused(project, tmp_path, monkeypatch):       # noqa: F811
    told = []
    monkeypatch.setattr(project.workspace, "error", lambda *arguments: told.append(arguments))
    for text in ("[]", "{}", '{"nodes": {"a": 5}}', "junk"):
        (tmp_path / "bad.pgshader").write_text(text)
        project.shaders.open(tmp_path / "bad.pgshader")
    assert len(told) == 4


def test_removed_shader_node_stays_as_a_stand_in(project, tmp_path):      # noqa: F811
    """Узел, класса которого больше нет, — пустышка, как во всех графах (её 19.12: «единое API»): файл открывается,
    узел и его провод при сохранении не пропадают, в поиске узлов пустышки нет."""
    path = tmp_path / "Gone.pgshader"
    path.write_text(json.dumps({"nodes": {"a": {"type": "Nope", "x": 0, "y": 0, "values": {}},
                                          "b": {"type": "Abs", "x": 300, "y": 0, "values": {}},
                                          "w": {"type": "link", "from": ["a", "Out"], "to": ["b", "X"]}}}))
    project.shaders.open(path)
    assert {node["type"] for node in project.shader_page.nodes().values()} == {"Nope", "Abs"}
    names = [name for _category, inside in run(project, "graph_node_list", section="shader") for name, _caption, _words in inside]
    assert "Nope" not in names and "Abs" in names
    project.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    assert sorted(item["type"] for item in shader_files.load(path).values()) == ["Abs", "Nope", "link"]


def test_search_by_word_and_by_meaning(project, tmp_path):       # noqa: F811
    """Что получает поиск узлов окна графа: узел находится по имени, по подписи и по словам на других языках.
    Само окошко (печатаем, Enter ставит лучший) — test_graph_window.py."""
    groups = run(project, "graph_node_list", section="shader")
    found = {name: f"{name} {caption} {words}".casefold() for _category, inside in groups for name, caption, words in inside}
    for text, name in (("шум", "Noise"), ("nois", "Noise"), ("add", "Add"), ("стекло", "Refraction")):
        assert text in found[name]
    assert run(project, "graph_add", section="shader", kind="Noise", x=50, y=60) in project.shader_page.nodes()
    assert [node_record["type"] for node_record in project.shader_page.nodes().values()] == ["Noise"]


def test_wire_dropped_in_the_void_offers_fitting_nodes(project, tmp_path):       # noqa: F811
    link = project.shader_page
    texture = link.edits.add("Texture", 0, 0)
    groups = run(project, "graph_node_list", section="shader", kind="texture", is_input=False)
    names = {name for _category, inside in groups for name, _caption, _words in inside}
    assert names == {"SampleTexture", "SampleNormal", "SampleVAT", "Parallax", "Reroute"}     # перегиб берёт любой провод
    run(project, "graph_add", section="shader", kind="SampleTexture", x=300, y=0, node=texture, port="Texture", is_input=False)
    wire = next(record for record in project.doc.data["shader"].values() if record["type"] == "link")
    assert wire["from"] == [texture, "Texture"] and wire["to"][1] == "Texture"


def test_click_on_chosen_node_brings_its_properties_back(project, tmp_path):     # noqa: F811
    win = project
    win.show()
    material(tmp_path, Shader=new_shader(win, tmp_path).name)
    noise = win.shader_page.edits.add("Noise", -100, 150)
    win.assets.open_settings(next(tmp_path.glob("*.pgmat")))
    assert win.inspector.section == "materials"
    run(win, "graph_select", section="shader", ids=[noise], touch=True)         # щелчок по уже выделенному узлу в окне графа
    assert win.inspector.section == "shader" and {"Scale", "Detail"} <= {path[-1] for path, _e in editors(win)}


@built
def test_numbers_at_the_inputs(real, tmp_path):                  # noqa: F811
    """Сложение без единого провода на входе: числа вписаны прямо у ноды."""
    nodes = {"s": node("Surface", Style="Unlit"), "a": node("Add", A=0, B=0), "c": node("Combine", R=0, G=0, B=0), "w": wire("a", "Result", "c", "R"), "v": wire("c", "RGB", "s", "Color")}
    graph(tmp_path, nodes)
    assert not is_red(show(real, tmp_path, Material="G.pgmat"), CENTRE)
    nodes["a"]["values"]["B"] = 1
    graph(tmp_path, nodes)
    real.refresh_files()
    assert is_red(show(real, tmp_path, Material="G.pgmat"), CENTRE)


def test_material_shows_everything_its_shader_has(project, tmp_path):    # noqa: F811
    win = project
    shader = new_shader(win, tmp_path)
    material(tmp_path, Shader=shader.name)
    win.assets.open_settings(tmp_path / "M.pgmat")

    def fields():
        return {path[-1]: field_editor for path, field_editor in editors(win) if path[0] == "Surface"}
    assert list(fields()) == [field.name for field in schema.GRAPHS["shader"]["Surface"].fields]           # всё, что видно у самой ноды Surface
    assert not fields()["Color"].isEnabled() and fields()["Emission"].isEnabled()                 # к Color подведён провод
    fields()["Roughness"].edited.emit(.2)
    assert win.doc.data["materials"]["M.pgmat"]["Surface"] == {"Roughness": .2}
    fields()["Blend"].edited.emit("Cutout")                     # зависимое поле появилось
    assert "Cutoff" in shown_fields(win)
    surface = next(node_key for node_key, node_record in win.shader_page.nodes().items() if node_record["type"] == "Surface")
    win.doc.patch("x", "shader", surface, ["values", "Metallic"], .75)     # в графе поменяли: материал, который это не трогал, видит новое
    win.assets.open_settings(tmp_path / "M.pgmat")
    win.inspector.refresh()
    assert fields()["Metallic"].box.value() == .75 and fields()["Roughness"].box.value() == .2


# --- превью нод ------------------------------------------------------------------------------------
def preview(nodes, item, **more):
    from pg_editor.core.assets.graph_preview import GraphPreview
    return GraphPreview(nodes, **more).image(item)


@pytest.mark.parametrize("kind", list(schema.GRAPHS["shader"]))
def test_every_node_has_a_preview(kind):
    from pg_editor.core.assets import graph_preview
    spec = schema.GRAPHS["shader"][kind]
    image = preview({"a": node(kind, **schema.defaults(spec.fields)), "b": node(kind)}, "a")
    assert (image is None) == (kind in graph_preview.PLAIN) and preview({"b": node(kind)}, "b") is None or image.width() == graph_preview.SIZE
    assert kind in graph_preview.NODES or kind in ("Surface", "SampleVAT")


def test_preview_shows_the_result(tmp_path):
    png(tmp_path / "b.png", (0, 0, 255))
    nodes = {"c": node("Color", Color="#ff0000", Name="Paint"), "m": node("Multiply", B=0), "u": node("UV"), "x": node("Checker", Scale=2), "t": node("Texture", File="b.png"), "p": node("SampleTexture"),
             "s": node("Surface"), "1": wire("c", "RGB", "m", "A"), "2": wire("t", "Texture", "p", "Texture"), "3": wire("c", "RGB", "s", "Color")}

    def at(item, x=32, y=32, **more):
        return preview(nodes, item, project=tmp_path, **more).pixelColor(x, y)
    assert at("c").name() == "#ff0000" and at("m").name() == "#000000" and at("p").blue() > 200 > at("p").red()
    assert at("u", 62, 1).red() > 200 > at("u", 1, 1).red() and at("x", 10, 10) != at("x", 50, 10)
    assert at("s").red() > 60 and at("s").red() > 1.5 * at("s").green() and at("s", 0, 0).alpha() == 0
    assert at("c", own={"Paint": "#00ff00"}).name() == "#00ff00"
    for bad in ({"a": node("Add"), "b": node("Add"), "1": wire("a", "Result", "b", "A"), "2": wire("b", "Result", "a", "A")}, {"a": node("Divide", A=1, B=0)}, {"a": node("Nope"), "b": node("Add"), "1": wire("a", "x", "b", "A")},
                {"a": node("Add"), "1": wire("нет", "x", "a", "A")}, {"a": node("SampleTexture"), "t": node("Texture", File="нет.png"), "1": wire("t", "Texture", "a", "Texture")}):
        preview(bad, "b" if "b" in bad else "a", project=tmp_path)


def test_previews_on_the_canvas(project, tmp_path):              # noqa: F811
    """Превью узла — файл картинки для окна графа; поменяли цвет — картинка другая; сняли галочку «Превью» — картинок нет."""
    from PyQt6.QtGui import QImage
    from test_engine import wait
    win = project
    new_shader(win, tmp_path)
    link = win.shader_page
    color = next(node_key for node_key, node_record in link.nodes().items() if node_record["type"] == "Color")
    pictures = link.previews.pictures
    wait(lambda: color in link.previews.pictures)
    win.doc.patch("x", "shader", color, ["values", "Color"], "#00ff00")
    wait(lambda: QImage(link.previews.pictures.get(color, "")).pixelColor(5, 5).name() == "#00ff00")
    assert link.previews.pictures is not pictures and next(node_record for node_record in link.state()["nodes"] if node_record["id"] == color)["picture"]
    run(win, "graph_previews", section="shader", on=False)
    assert not link.previews.pictures and link.state()["previews"] is False
    run(win, "graph_previews", section="shader", on=True)
    assert color in link.previews.pictures


def test_material_picture_shows_its_shader(tmp_path):
    from pg_editor.widgets.thumbnails import _ball
    graph(tmp_path, RED)
    (tmp_path / "Deep").mkdir()
    (tmp_path / "G.pgmat").rename(tmp_path / "Deep/G.pgmat")
    color = _ball(tmp_path / "Deep/G.pgmat").pixelColor(48, 48)
    assert color.red() > 60 and color.red() > 1.5 * color.green()
    png(tmp_path / "t.png", (0, 255, 0))
    material(tmp_path, Texture="t.png")
    color = _ball(tmp_path / "M.pgmat").pixelColor(48, 48)
    assert color.green() > 60 and color.green() > 1.5 * color.red()


def test_wired_emission_still_has_power(project, tmp_path):      # noqa: F811
    win = project
    shader = new_shader(win, tmp_path)
    ids = {node_record["type"]: node_key for node_key, node_record in win.shader_page.nodes().items()}
    assert run(win, "graph_connect", section="shader", source=ids["Color"], output="RGB", target=ids["Surface"], input="Emission")
    assert win.doc.data["shader"][ids["Surface"]]["values"]["EmissionPower"] == 1         # подвели — сразу светится
    material(tmp_path, Shader=shader.name)
    win.assets.open_settings(tmp_path / "M.pgmat")
    power = next(field_editor for path, field_editor in editors(win) if path == ("Surface", "EmissionPower"))
    assert power.isEnabled() and power.box.value() == 1
    win.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    assert json.loads(shader.read_text())["format"] == shader_files.FORMAT


@built
def test_power_of_wired_emission(real, tmp_path):                # noqa: F811
    def glow(old=False, **surface):
        nodes = {"s": node("Surface", Color="#000000", EmissionPower=surface.pop("graph", 0)), "c": node("Color", Color="#00ff00"), "b": node("Color", Color="#000000"), "w": wire("c", "RGB", "s", "Emission"), "v": wire("b", "RGB", "s", "Color")}
        (tmp_path / "G.pgshader").write_text(json.dumps({"nodes": nodes} | ({} if old else {"format": shader_files.FORMAT})))
        (tmp_path / "G.pgmat").write_text(json.dumps({"Shader": "G.pgshader", "Surface": surface}))
        real.refresh_files()
        return middle(show(real, tmp_path, Material="G.pgmat")).green()
    dark, dim, bright = glow(graph=0), glow(graph=.2), glow(graph=1)
    assert dark < dim < bright and abs(glow(graph=0, EmissionPower=1.0) - bright) < 6 and abs(glow(graph=1, EmissionPower=0.0) - dark) < 6
    assert abs(glow(old=True, graph=0) - bright) < 6             # прежние файлы не погасли
