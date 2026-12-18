"""Запекание света: от кнопки до картинки."""
import io
import json

import pytest
from PyQt6.QtCore import QObject
from PyQt6.QtGui import QColor, QVector3D

from pg_editor.app.baking import BakeActions
from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_resident import red_box
from test_play import pause
from test_engine import built, real, shoot, wait                 # noqa: F401


class Space(QObject):
    """Проект и сцена для запекания без окна."""

    def __init__(self, project):
        super().__init__()
        self.project, self.told = str(project), []

    def explain(self, key):
        self.told.append(key)


def room(engine, folder, color, model=False):
    """Белый куб на цветном полу под солнцем. model — пол из файла."""
    floor, cube, sun, sky = (presets.make(engine.doc, preset) for preset in ("plane", "cube", "light", "sky"))
    floor["components"]["MeshRenderer"]["Color"] = color
    if model:
        red_box(folder / "Box.gltf")
        floor["components"]["MeshRenderer"]["Model"] = "Box.gltf"
        floor["components"]["Transform"].update(Position=[0, -.5, 0], Scale=[5, .5, 5])
    cube["components"]["MeshRenderer"]["Color"] = "#ffffff"
    cube["components"]["Transform"].update(Position=[0, 1.6, 0], Scale=[2, 2, 2])
    sun["components"]["Transform"]["Rotation"] = [-89, 0, 0]
    sky["components"]["Sky"]["Intensity"] = .3
    probes = presets.make(engine.doc, "light_probes")
    probes["components"]["LightProbes"].update(Rays=128, Step=1, Size=[8, 6, 8])
    engine.project = str(folder)
    engine.doc.reset({"scene": {"f": floor, "c": cube, "l": sun, "s": sky, "p": probes}}, str(folder / "Main.pgscene"))


def below(engine):
    """Цвет нижней части боковой грани куба: туда светит пол."""
    camera = OrbitCamera()
    camera.look_from("front")
    image = shoot(engine, camera, 3)
    found = [QColor(image.pixel(x, y)) for x in range(190, 211) for y in range(125, 140)]
    return sum(color.red() for color in found) / len(found), sum(color.green() for color in found) / len(found)


@built
@pytest.mark.parametrize("model", [False, True])
def test_red_floor_reddens_the_cube(real, tmp_path, model):      # noqa: F811
    room(real, tmp_path, "#ff0000", model)
    shoot(real, OrbitCamera())
    plain = below(real)
    status = []
    actions = BakeActions(real.doc, Space(tmp_path), real, status.append)
    actions.bake()
    wait(lambda: real.doc.data["scene"]["p"]["components"]["LightProbes"]["Baked"], 60000)
    assert (tmp_path / "Lighting/Main.pglight").exists() and status[-1] == ""
    baked = below(real)
    assert baked[0] / baked[1] > plain[0] / plain[1] * 1.15, (plain, baked)
    real.doc.undo.undo()                                         # отменили — снова обычный свет
    assert below(real) == pytest.approx(plain, abs=3)


@built
@pytest.mark.parametrize("raw", [b"", b"junk" * 50, b"PGL1" + bytes(60)])
def test_broken_file_means_usual_light(real, tmp_path, raw):     # noqa: F811
    room(real, tmp_path, "#808080")
    plain = below(real)
    (tmp_path / "bad.pglight").write_bytes(raw)
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "Baked"], "bad.pglight")
    assert below(real) == pytest.approx(plain, abs=3)


def test_needs_a_saved_scene(win):
    told = []
    win.workspace.explain = told.append
    win.baking.bake()
    assert told == ["bake.no_project"] and not any("LightProbes" in entity["components"] for entity in win.doc.data["scene"].values())


def settle(engine):
    """Подождать, пока живой свет догонит сцену."""
    for _ in range(30):
        pause(50)
        shoot(engine, OrbitCamera(), 1)


@built
@pytest.mark.parametrize("model", [False, True])
def test_live_light_follows_the_scene(real, tmp_path, model):    # noqa: F811
    room(real, tmp_path, "#ff0000", model)
    plain = below(real)
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "Mode"], "Realtime")
    settle(real)
    red = below(real)
    assert red[0] / red[1] > plain[0] / plain[1] * 1.15, (plain, red)
    if not model:
        real.doc.patch("x", "scene", "f", ["components", "MeshRenderer", "Color"], "#00ff00")       # перекрасили пол — свет позеленел сам
        settle(real)
        settle(real)
        green = below(real)
        assert green[0] / green[1] < plain[0] / plain[1] * .95, (plain, green)
    real.doc.patch("x", "scene", "l", ["components", "Light", "Intensity"], 0.0)                    # погасили солнце
    settle(real)
    settle(real)
    assert sum(below(real)) < sum(red) * .8
    real.doc.edit("x", "scene", {"p": None})
    assert not shoot(real, OrbitCamera(), 3).isNull()


@built
@pytest.mark.parametrize("model", [False, True])
def test_glowing_material_lights_the_room_without_baking(real, tmp_path, model):    # noqa: F811
    """Ни ламп, ни неба: светит только материал пола."""
    room(real, tmp_path, "#000000", model)
    data = {"Color": "#000000", "Emission": "#ff0000", "EmissionPower": 5.0}
    (tmp_path / "Glow.pgmat").write_text(json.dumps(data))
    real.doc.patch("x", "scene", "f", ["components", "MeshRenderer", "Material"], "Glow.pgmat")
    real.doc.patch("x", "scene", "l", ["components", "Light", "Intensity"], 0.0)
    real.doc.patch("x", "scene", "s", ["components", "Sky", "Intensity"], 0.0)
    shoot(real, OrbitCamera())
    dark = below(real)
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "Mode"], "Realtime")
    settle(real)
    lit = below(real)
    assert lit[0] > dark[0] + 40 and lit[0] > 2 * lit[1], (dark, lit)
    real.send(type="materials", materials={"Glow.pgmat": {**data, "Emission": "#00ff00"}})     # перекрасили — свет сменился сам
    settle(real)
    settle(real)
    assert below(real)[1] > 2 * below(real)[0], below(real)
    real.send(type="materials", materials={"Glow.pgmat": {**data, "EmissionPower": 0}})
    for _ in range(4):
        settle(real)
    assert below(real) == pytest.approx(dark, abs=12)


@built
def test_live_light_does_not_tremble(real, tmp_path):           # noqa: F811
    room(real, tmp_path, "#ff8030")
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "Mode"], "Realtime")
    for _ in range(14):
        settle(real)
    seen = [below(real)[0] for _ in range(20)]
    assert max(seen) - min(seen) < 2, seen


@built
@pytest.mark.parametrize("change", ["shader", "pin", "moving"])
def test_glow_is_refreshed_in_the_editor(real, tmp_path, change):       # noqa: F811
    """Правят граф или светится предмет с RigidBody. Кадры просит сам движок, как в редакторе."""
    room(real, tmp_path, "#000000")
    graph = {"s": {"type": "Surface", "x": 0, "y": 0, "values": {"Color": "#000000", "Emission": "#ff0000", "EmissionPower": 0.0}}}
    (tmp_path / "G.pgshader").write_text(json.dumps({"nodes": graph}))
    (tmp_path / "G.pgmat").write_text(json.dumps({"Shader": "G.pgshader"}))
    real.doc.patch("x", "scene", "f", ["components", "MeshRenderer", "Material"], "G.pgmat")
    for item, path in (("l", ["components", "Light", "Intensity"]), ("s", ["components", "Sky", "Intensity"])):
        real.doc.patch("x", "scene", item, path, 0.0)
    if change == "moving":
        ball = presets.make(real.doc, "sphere")
        ball["components"].update(RigidBody={})
        ball["components"]["MeshRenderer"]["Material"] = "G.pgmat"
        ball["components"]["Transform"]["Position"] = [0, .6, 2.2]
        floor = real.doc.copy("scene", "f")
        floor["components"]["MeshRenderer"]["Material"] = ""
        real.doc.edit("x", "scene", {"f": floor, "ball": ball})
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "Mode"], "Realtime")
    settle(real)
    dark, asked = below(real), []
    real.again.connect(asked.append)
    if change == "pin":
        graph["s"]["values"]["EmissionPower"] = 1.0
        graph |= {"c": {"type": "Color", "x": 0, "y": 0, "values": {"Color": "#ff0000"}}, "k": {"type": "Multiply", "x": 0, "y": 0, "values": {"B": 5.0}},
                  "1": {"type": "link", "from": ["c", "RGB"], "to": ["k", "A"]}, "2": {"type": "link", "from": ["k", "Result"], "to": ["s", "Emission"]}}
    else:
        graph["s"]["values"]["EmissionPower"] = 20.0 if change == "moving" else 5.0
    real.send(type="shaders", shaders={"G.pgshader": graph})
    shoot(real, OrbitCamera(), 1)                               # редактор нарисовал один кадр, дальше — только по просьбе
    for _ in range(400):
        pause(10)
        if asked:
            asked.clear()
            shoot(real, OrbitCamera(), 1)
    asked.clear()
    lit = below(real)
    assert lit[0] > dark[0] + 25 and lit[0] > 2 * lit[1], (dark, lit)
    assert not asked                                            # успокоилось: видеокарта свободна


@built
def test_material_changes_the_surface_of_its_shader(real, tmp_path):    # noqa: F811
    from test_shaders import graph, middle, node
    from test_assets import show
    nodes = {"s": node("Surface", Style="Unlit", Color="#00ff00")}
    graph(tmp_path, nodes)
    assert middle(show(real, tmp_path, Material="G.pgmat")).green() > 100
    (tmp_path / "G.pgmat").write_text(json.dumps({"Shader": "G.pgshader", "Surface": {"Color": "#ff0000"}}))
    real.refresh_files()
    color = middle(show(real, tmp_path, Material="G.pgmat"))
    assert color.red() > 100 > color.green()


def glowing_room(engine, folder, size):
    """Её комната: закрытая, внутри светится красный шар. size — коробка света."""
    parts = {"f": ([0, -.5, 0], [9, 1, 9]), "t": ([0, 4.5, 0], [9, 1, 9]), "a": ([-4.5, 2, 0], [1, 6, 9]), "b": ([4.5, 2, 0], [1, 6, 9]), "c": ([0, 2, -4.5], [9, 6, 1]), "d": ([0, 2, 4.5], [9, 6, 1])}
    items = {}
    for key, (pos, scale) in parts.items():
        item = items[key] = presets.make(engine.doc, "cube")
        item["components"]["Transform"].update(Position=pos, Scale=scale)
        item["components"]["MeshRenderer"]["Color"] = "#ffffff"
    (folder / "Glow.pgmat").write_text(json.dumps({"Color": "#000000", "Emission": "#ff0000", "EmissionPower": 8.0}))
    ball, sky, probes = (presets.make(engine.doc, preset) for preset in ("sphere", "sky", "light_probes"))
    ball["components"]["Transform"]["Position"] = [0, 1, 0]
    ball["components"]["MeshRenderer"]["Material"] = "Glow.pgmat"
    probes["components"]["LightProbes"].update(Mode="Realtime", Size=size, Step=1)
    probes["components"]["Transform"]["Position"] = [0, 2, 0]
    engine.project = str(folder)
    engine.doc.reset({"scene": {**items, "o": ball, "s": sky, "p": probes}}, str(folder / "Main.pgscene"))
    camera = OrbitCamera()
    camera.target, camera.distance, camera.yaw, camera.pitch = QVector3D(0, 2, 0), 3.0, 0.0, 10.0
    return camera


def film(engine, camera, frames, step=0.0):
    """Кадры подряд; step — на сколько едет камера."""
    for _ in range(frames):
        camera.target = camera.target + QVector3D(step, 0, 0)
        pause(15)
        yield shoot(engine, camera, 1)


@built
@pytest.mark.parametrize("size", [[9, 6, 9], [500, 250, 500]])
def test_plasma_works_in_a_box_of_any_size(real, tmp_path, size):       # noqa: F811
    camera = glowing_room(real, tmp_path, size)
    *_, image = film(real, camera, 60)
    wall = image.pixelColor(60, 120)
    assert wall.red() > 60 and wall.red() > 2.5 * wall.blue(), wall.getRgb()        # красная от шара, и голубое небо сквозь стены не сочится


@built
def test_closed_room_without_lamps_is_black(real, tmp_path):     # noqa: F811
    camera = glowing_room(real, tmp_path, [500, 250, 500])
    real.doc.patch("x", "scene", "o", ["active"], False)
    *_, image = film(real, camera, 90)
    bright = [(x, y) for x in range(20, 380, 12) for y in range(40, 280, 12) if image.pixelColor(x, y).lightness() > 6]
    assert len(bright) <= 2, bright                             # на шве стен бывает точка: сглаживание заглядывает за угол


@built
def test_light_does_not_jump_when_the_camera_moves(real, tmp_path):     # noqa: F811
    """Слой точек переезжает за камерой, а картинка меняется плавно: ни чёрных квадратов, ни вспышек."""
    camera = glowing_room(real, tmp_path, [500, 250, 500])
    camera.distance, camera.yaw = 1.0, 180.0
    list(film(real, camera, 120))

    def patch(image, x, y):
        found = [image.pixelColor(x + other_index, y + index).red() for other_index in range(0, 20, 4) for index in range(0, 20, 4)]
        return sum(found) / len(found)
    places = [(x, y) for x in range(20, 380, 40) for y in range(60, 200, 35)]
    before, worst, bright = None, 0, 0
    for image in film(real, camera, 65, .04):                   # два с половиной метра: слой переедет дважды, а камера ещё в комнате
        now = [patch(image, *at) for at in places]
        if before:
            same = [abs(now_value - before_value) for now_value, before_value in zip(now, before) if max(now_value, before_value) < 180]         # сам шар едет по экрану, это не скачок света
            worst = max(worst, sum(same) / max(1, len(same)))
            bright = max(bright, sum(now) / len(now))
        before = now
    # доля от яркости: порог в единицах был подобран, когда Plasma по ошибке светила вчетверо слабее (09.12.2026)
    assert worst < max(2, bright * .017), (worst, bright)


@built
def test_fog_is_dark_in_a_dark_room(real, tmp_path):            # noqa: F811
    room(real, tmp_path, "#808080")
    fog = presets.make(real.doc, "fog")
    fog["components"]["VolumetricFog"].update(Color="#ffffff", Density=.5, Start=0)
    box = presets.make(real.doc, "cube")
    box["components"]["Transform"].update(Position=[0, 3, 0], Scale=[30, .5, 30])
    walls = [presets.make(real.doc, "cube") for _ in range(4)]
    for item, (pos, scale) in zip(walls, (([15, 1, 0], [1, 8, 30]), ([-15, 1, 0], [1, 8, 30]), ([0, 1, 15], [30, 8, 1]), ([0, 1, -15], [30, 8, 1]))):
        item["components"]["Transform"].update(Position=pos, Scale=scale)
    floor = presets.make(real.doc, "cube")
    floor["components"]["Transform"].update(Position=[0, -1, 0], Scale=[30, .5, 30])
    probes = real.doc.copy("scene", "p")
    probes["components"]["LightProbes"].update(Mode="Realtime", Size=[40, 10, 40])
    real.doc.edit("x", "scene", {"fog": fog, "p": probes, "c": None})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch = QVector3D(0, 1.5, 0), 4.0, 5.0

    def bright():
        for _ in range(60):
            pause(20)
            image = shoot(real, camera, 1)
        return sum(image.pixelColor(x, y).lightness() for x in range(0, 400, 20) for y in range(0, 300, 20)) / 300
    outside = bright()
    real.doc.edit("x", "scene", {"roof": box, "under": floor, **{f"w{index}": wall for index, wall in enumerate(walls)}})
    assert bright() < outside * .5, outside


@built
def test_moving_thing_colors_what_is_near(real, tmp_path):       # noqa: F811
    """Красный ящик с RigidBody у белой стены: в тени между ними красновато. Выключили MovingObjects — нет."""
    parts = {part_name: presets.make(real.doc, preset) for part_name, preset in (("floor", "cube"), ("wall", "cube"), ("crate", "cube"), ("sun", "light"), ("sky", "sky"), ("p", "light_probes"))}
    for name, color, place, size in (("floor", "#ffffff", [0, -.5, 0], [12, 1, 12]), ("wall", "#ffffff", [0, 2, -2], [8, 5, .5]), ("crate", "#ff0000", [0, 1, 0], [1.5, 2, 1.5])):
        parts[name]["components"]["MeshRenderer"]["Color"] = color
        parts[name]["components"]["Transform"].update(Position=place, Scale=size)
    parts["crate"]["components"]["RigidBody"] = {}
    parts["sun"]["components"]["Transform"]["Rotation"] = [-35, 0, 0]
    parts["sky"]["components"]["Sky"]["Intensity"] = .3
    parts["p"]["components"]["LightProbes"].update(Mode="Realtime", Step=.5, Size=[14, 8, 14])
    real.project = str(tmp_path)
    real.doc.reset({"scene": parts})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.yaw, camera.pitch = QVector3D(0, 1.2, 0), 7.0, 30.0, 20.0

    def shade():
        for _ in range(60):
            pause(30)
            image = shoot(real, camera, 1, width=640, height=400)
        found = [image.pixelColor(x, y) for x in range(372, 380, 2) for y in range(188, 222, 4)]
        return sum(color.red() / max(1, color.green()) for color in found) / len(found)
    red = shade()
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "MovingObjects"], False)
    plain = shade()
    assert red > plain * 1.08, (red, plain)
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "MovingObjects"], True)
    assert shade() > plain * 1.08


@built
def test_a_turning_spot_does_not_leave_walls_dark_and_blotchy(real, tmp_path):       # noqa: F811
    """Её снимок 10.12: прожектор крутят — стены в чёрных пятнах. Каждая новая перемена начинала обход заново, он не доходил до конца:
    точки заменялись одной шумной оценкой, а отскоки были выключены. Теперь пока лампу двигают, новое подмешивается долей."""
    camera = glowing_room(real, tmp_path, [9, 6, 9])
    scene = real.doc.data["scene"]
    (tmp_path / "Glow.pgmat").write_text(json.dumps({"Color": "#000000"}))
    spot = presets.make(real.doc, "spot")
    spot["components"]["Transform"]["Position"] = [0, 3.5, 0]
    spot["components"]["Light"]["Intensity"] = 3.0
    real.doc.reset({"scene": {**scene, "l": spot}}, str(tmp_path / "Main.pgscene"))
    list(film(real, camera, 200))
    walls = []
    for step in range(48):
        real.doc.patch("x", "scene", "l", ["components", "Transform", "Rotation"], [90 + 40 * step / 48, 0, 0])
        image = next(film(real, camera, 1))
        if step >= 24:
            walls.append(sum(image.pixelColor(x, y).lightness() for x in (30, 50, 70, 330, 350, 370) for y in (80, 120, 160)) / 18)
    # стены сбоку освещает только отскок от пола: без отскоков они чёрные
    assert min(walls) > 12, walls


def blotches(image):
    """Пятна: насколько картинка, размытая чуть-чуть, отличается от размытой сильно (края и плавный свет дают мало), в долях яркости."""
    import numpy
    from PIL import Image, ImageFilter
    from PyQt6.QtCore import QBuffer
    buffer = QBuffer()
    buffer.open(QBuffer.OpenModeFlag.WriteOnly)
    image.save(buffer, "PNG")
    picture = Image.open(io.BytesIO(bytes(buffer.data()))).convert("L")
    near, far = (numpy.asarray(picture.filter(ImageFilter.GaussianBlur(radius)), float) for radius in (3, 15))
    return float(numpy.abs(near - far).mean() / max(numpy.asarray(picture, float).mean(), 1e-6))


@built
def test_settled_light_from_a_small_bright_spot_is_smooth(real, tmp_path):       # noqa: F811
    """Её снимки 10.12: весь свет в комнате — от яркого места, куда светит прожектор, и при 32 лучах пол и стены в пятнах.
    Когда свет устоялся, Plasma дошлифовывает его обходами с ввосьмеро большим числом лучей (было 0,22, стало 0,11)."""
    camera = glowing_room(real, tmp_path, [9, 6, 9])
    scene = real.doc.data["scene"]
    (tmp_path / "Glow.pgmat").write_text(json.dumps({"Color": "#000000"}))
    spot = presets.make(real.doc, "spot")
    spot["components"]["Transform"].update(Position=[2, .3, 0], Rotation=[90, 0, 0])
    spot["components"]["Light"].update(Intensity=4.0, Angle=20)
    scene["p"]["components"]["LightProbes"]["LiveRays"] = 32
    real.doc.reset({"scene": {**scene, "l": spot}}, str(tmp_path / "Main.pgscene"))
    camera.pitch = 25.0
    *_, image = film(real, camera, 400)
    assert blotches(image) < .15, blotches(image)


@built
def test_baking_in_plasma_mode_shows_the_bake(real, tmp_path):     # noqa: F811
    """Её слова 10.12: «запекать оно запекает, но на деле ничего не меняется» — в её сцене включена Plasma, и запечённое не показывалось."""
    room(real, tmp_path, "#ff0000")
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "Mode"], "Realtime")
    BakeActions(real.doc, Space(tmp_path), real, lambda _text: None).bake()
    wait(lambda: real.doc.data["scene"]["p"]["components"]["LightProbes"]["Baked"], 60000)
    assert real.doc.data["scene"]["p"]["components"]["LightProbes"]["Mode"] == "Baked"
    real.doc.undo.undo()
    assert real.doc.data["scene"]["p"]["components"]["LightProbes"]["Mode"] == "Realtime"        # одной правкой с запеканием


def test_plasma_and_clusters_scenes_become_realtime():
    """10.12: Plasma и Clusters — один живой свет Realtime; старые сцены переводятся сами."""
    from pg_editor.core import migrations
    for old in ("Plasma", "Clusters"):
        fixed = migrations.BY_COMPONENT["LightProbes"]({"Mode": old})
        assert fixed["Mode"] == "Realtime"
    assert migrations.BY_COMPONENT["LightProbes"]({"Mode": "Baked"})["Mode"] == "Baked"


@built
def test_code_shader_glow_lights_the_room(real, tmp_path):        # noqa: F811
    """Её 11.12 (ROADMAP): свечение шейдера кодом живой свет не видел — шар светился, стены чёрные. Теперь светит, а без
    свечения — темно (CodeGlow оценивает Emission кода, как граф — по узлам)."""
    def wall(image):
        found = [image.pixelColor(x, y) for x in range(40, 90, 5) for y in range(100, 150, 5)]
        return sum(color.red() for color in found) / len(found)
    seen = {}
    for red in (1, 0):
        (tmp_path / "Code.pgsl").write_text("Options { Style = Lit; }\nSurface\n{\n    Color = float3(0, 0, 0);\n"
                                            f"    Emission = float3({red}, 0, 0);\n}}\n")
        (tmp_path / "Code.pgmat").write_text(json.dumps({"Shader": "Code.pgsl", "Surface": {"EmissionPower": 8.0}}))
        camera = glowing_room(real, tmp_path, [500, 250, 500])
        real.refresh_files()
        real.doc.patch("x", "scene", "o", ["components", "MeshRenderer", "Material"], "Code.pgmat")
        seen[red] = sum(wall(image) for image in list(film(real, camera, 200))[-10:]) / 10
    assert seen[1] > 100 and seen[0] < 10, seen


@built
@pytest.mark.parametrize("behind", [True, False])
def test_glow_does_not_leak_through_a_wall(real, tmp_path, behind):       # noqa: F811
    """Аудит 12.12 (ROADMAP: «видимость по Чебышёву — от протекания сквозь стены»): светящийся ящик с RigidBody за стеной —
    лицевая сторона стены такая же, как без ящика; перед стеной (контроль) — краснеет, иначе замер слепой."""
    (tmp_path / "Hot.pgmat").write_text(json.dumps({"Color": "#ff0000", "Emission": "#ff0000", "EmissionPower": 6}))
    real.open_project(str(tmp_path))
    camera = OrbitCamera()
    camera.target, camera.distance, camera.yaw, camera.pitch = QVector3D(0, 2, -1.75), 6.0, 0.0, 5.0

    def redness(with_crate):
        parts = {part_name: presets.make(real.doc, preset) for part_name, preset in (("floor", "cube"), ("wall", "cube"), ("crate", "cube"), ("sun", "light"), ("sky", "sky"), ("p", "light_probes"))}
        for name, color, place, size in (("floor", "#ffffff", [0, -.5, 0], [14, 1, 14]), ("wall", "#ffffff", [0, 2, -2], [8, 5, .5]),
                                         ("crate", "#ff0000", [2.5, 1, -3 if behind else -1], [1.5, 2, 1.5])):     # в полуметре от стены
            parts[name]["components"]["MeshRenderer"]["Color"] = color
            parts[name]["components"]["Transform"].update(Position=place, Scale=size)
        parts["crate"]["components"]["MeshRenderer"]["Material"] = "Hot.pgmat"
        parts["crate"]["components"]["RigidBody"] = {}
        parts["sky"]["components"]["Sky"]["Intensity"] = .3
        parts["p"]["components"]["LightProbes"].update(Mode="Realtime", Step=.5, Size=[16, 8, 16])
        del parts["sun"]                                   # без солнца: стена не белая, отсвет виден
        if not with_crate:
            del parts["crate"]
        real.doc.reset({"scene": parts})
        for _ in range(60):
            pause(30)
            image = shoot(real, camera, 1, width=640, height=400)
        found = [image.pixelColor(x, y) for x in range(300, 420, 10) for y in range(100, 200, 10)]    # стена слева от ящика и выше
        return sum(color.red() / max(1, color.green()) for color in found) / len(found)
    near, empty = redness(True), redness(False)
    print("LEAK", behind, round(near, 3), round(empty, 3))
    if behind:
        assert near < empty * 1.03, (near, empty)            # за стеной — не просачивается
    else:
        assert near > empty * 1.05, (near, empty)            # перед стеной — краснеет: замер не слепой


@built
def test_several_baked_boxes_light_each_their_place(real, tmp_path):    # noqa: F811
    """Две запечённые коробки: дальняя не гасит свет ближней (раньше светила только последняя показанная)."""
    import shutil
    room(real, tmp_path, "#ff0000")
    plain = below(real)
    actions = BakeActions(real.doc, Space(tmp_path), real, lambda _text: None)
    for name, x in (("here", 0), ("far", 40)):
        real.doc.patch("x", "scene", "p", ["components", "LightProbes", "Baked"], "")
        real.doc.patch("x", "scene", "p", ["components", "Transform", "Position"], [x, 0, 0])
        actions.bake()
        wait(lambda: real.doc.data["scene"]["p"]["components"]["LightProbes"]["Baked"], 60000)
        shutil.copy(tmp_path / "Lighting/Main.pglight", tmp_path / f"{name}.pglight")
    real.doc.patch("x", "scene", "p", ["components", "Transform", "Position"], [0, 0, 0])
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "Baked"], "far.pglight")
    alone = below(real)
    assert alone == pytest.approx(plain, abs=4), (plain, alone)          # дальняя коробка куб не освещает
    second = json.loads(json.dumps(real.doc.data["scene"]["p"]))
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "Baked"], "here.pglight")
    shoot(real, OrbitCamera(), 2)
    real.doc.edit("x", "scene", {"q": second})                   # дальняя показана последней — и ближняя всё равно светит
    both = below(real)
    assert both[0] / both[1] > plain[0] / plain[1] * 1.15, (plain, both)
