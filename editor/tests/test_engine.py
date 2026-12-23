"""Движок: настоящий (если собран) и поддельный — чтобы проверить падения."""
import sys
import textwrap

import pytest
from PyQt6.QtCore import QElapsedTimer, QPointF
from PyQt6.QtGui import QColor, QVector3D
from PyQt6.QtWidgets import QApplication

from helpers import pony
from pg_editor.core import presets, schema
from pg_editor.core.document import Document
from pg_editor.engine import link, process
from pg_editor.scene.camera import OrbitCamera, Projector

KEPT = 4                            # сколько последних кадров помнить
built = pytest.mark.skipif(not process.HOST.exists(), reason="движок не собран: engine/build.sh")


def wait(condition, ms=40000):
    timer = QElapsedTimer()
    timer.start()
    while not condition():
        QApplication.processEvents()
        assert timer.elapsed() < ms, "не дождались"


def view(camera, width=400, height=300):
    eye, target = camera.position(), camera.target
    return {"eye": [eye.x(), eye.y(), eye.z()], "target": [target.x(), target.y(), target.z()], "fov": 60, "width": width, "height": height, "grid": False,
            "orthographic": camera.half_height() if getattr(camera, "orthographic", False) else 0}


@pytest.fixture
def real():
    doc = Document()
    engine = link.EngineLink(doc)
    frames, lost = [], []

    def keep(image):
        frames.append(image.copy())         # память общая: следующий кадр её перепишет
        if len(frames) > KEPT:
            frames[-KEPT - 1] = None        # кадр Full HD — 8 МБ: тысяча таких съела бы всю память компьютера
    engine.frame.connect(keep)
    engine.lost.connect(lost.append)
    engine.start()
    wait(lambda: engine.alive or lost)
    engine.frames, engine.lost_list = frames, lost
    yield engine
    engine.stop()
    assert not lost


def shoot(engine, camera, frames=4, **size):
    for _ in range(frames):              # первые кадры Stride ещё догружает шейдеры
        count = len(engine.frames)
        engine.request(**view(camera, **size))
        wait(lambda: len(engine.frames) > count)
    return engine.frames[-1]


def is_red(image, at):
    color = QColor(image.pixel(at.toPoint()))
    return color.red() > 60 and color.red() > 2 * max(color.green(), color.blue())


def scene(*items):
    doc = Document()
    result = {}
    for index, (preset, pos, rot, scale) in enumerate(items):
        item = presets.make(doc, preset)
        item["components"]["Transform"] = {"Position": pos, "Rotation": rot, "Scale": scale}
        if "MeshRenderer" in item["components"]:
            item["components"]["MeshRenderer"]["Color"] = "#ff0000"
        result[str(index)] = item
    return {"scene": result}


@built
def test_engine_and_editor_agree_where_things_are(real):
    """Точки внутри повёрнутого вытянутого бруска — красные, точки снаружи — нет."""
    pos, rot, scale = [1, 1.5, -1], [20, 35, 50], [3, .6, .6]
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", pos, rot, scale)))
    camera = OrbitCamera()
    image = shoot(real, camera)
    from pg_editor.core import transforms
    matrix = transforms.world_matrix(real.doc.data["scene"], "1")
    projector = Projector(camera, 400, 300)
    for x in (-.4, 0, .4):
        assert is_red(image, projector.point(matrix.map(QVector3D(x, 0, 0)))), x
    for point in (QVector3D(.75, 0, 0), QVector3D(-.75, 0, 0), QVector3D(0, 3, 0), QVector3D(0, -3, 0)):
        assert not is_red(image, projector.point(matrix.map(point)))


@built
def test_engine_follows_edits(real):
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 1, 0], [0] * 3, [1] * 3)))
    camera = OrbitCamera()
    centre = QPointF(200, 150)
    assert is_red(shoot(real, camera), centre)
    real.doc.patch("x", "scene", "1", ["active"], False)
    assert not is_red(shoot(real, camera, 1), centre)
    real.doc.undo.undo()
    assert is_red(shoot(real, camera, 1), centre)
    # ребёнок выключенного родителя, папки, удаление
    folder = presets.make_folder(real.doc, "F")
    real.doc.edit("x", "scene", {"f": folder, "1": {**real.doc.copy("scene", "1"), "parent": "f"}})
    assert is_red(shoot(real, camera, 1), centre)
    real.doc.patch("x", "scene", "f", ["active"], False)
    assert not is_red(shoot(real, camera, 1), centre)
    real.doc.patch("x", "scene", "f", ["active"], True)
    assert is_red(shoot(real, camera, 1), centre)
    real.doc.delete("x", "scene", ["f"])
    assert not is_red(shoot(real, camera, 1), centre)
    real.doc.undo.undo()
    assert is_red(shoot(real, camera, 1), centre)


@built
def test_engine_survives_every_preset_resize_and_bad_data(real):
    items = [(preset, [0, 0, 0], [0] * 3, [1] * 3) for preset in presets.PRESETS]
    real.doc.reset(scene(*items))
    for size in ({"w": 640, "h": 480}, {"w": 333, "h": 777}, {"w": 16, "h": 16}):
        image = shoot(real, OrbitCamera(), 2, **size)
        assert (image.width(), image.height()) == (size["w"], size["h"])
    real.send(type="change", entities={"x": {"components": {"MeshRenderer": {"Mesh": 5, "Color": None}, "Transform": []}}})
    real.send(type="nonsense")
    real.process.write(b"garbage\n")
    shoot(real, OrbitCamera(), 1)


@built
def test_sky_is_bright_and_blue(real):
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3)))
    camera = OrbitCamera()
    camera.pitch = -40.0
    color = QColor(shoot(real, camera).pixel(200, 60))
    assert color.blue() > 120 and color.blue() > color.red()


# --- поддельный движок ---------------------------------------------------------------------
def fake(tmp_path, code):
    path = tmp_path / "host.py"
    path.write_text("import sys, json\n" + textwrap.dedent(code))
    return link.EngineLink(Document(), host=path, program=sys.executable)


def test_missing_engine_is_reported(tmp_path):
    engine = link.EngineLink(Document(), host=tmp_path / "none.dll")
    lost = []
    engine.lost.connect(lost.append)
    engine.start()
    assert lost == ["engine.missing"]
    engine.request(width=1, height=1)
    engine.stop()


def test_crashing_engine_gives_up_after_restarts(tmp_path, monkeypatch):
    monkeypatch.setattr(link, "RESTART_DELAY", 10)
    engine = fake(tmp_path, "sys.exit(3)")
    lost = []
    engine.lost.connect(lost.append)
    engine.start()
    wait(lambda: "engine.crashed" in lost)
    assert lost == ["engine.restarting"] * link.MAX_RESTARTS + ["engine.crashed"]
    engine.stop()


def test_crash_between_frames_recovers(tmp_path, monkeypatch):
    monkeypatch.setattr(link, "RESTART_DELAY", 10)
    engine = fake(tmp_path, """
        print(json.dumps({"type": "ready"}), flush=True)
        for line in sys.stdin:
            m = json.loads(line)
            if m["type"] == "frame":
                if m["width"] == 13: sys.exit(1)
                open(sys.argv[1], "wb").write(bytes(m["width"] * m["height"] * 4))
                print(json.dumps({"type": "frame", "width": m["width"], "height": m["height"]}), flush=True)
    """)
    frames, ready = [], []

    def keep(image):
        frames.append(image.copy())         # память общая: следующий кадр её перепишет
        if len(frames) > KEPT:
            frames[-KEPT - 1] = None        # кадр Full HD — 8 МБ: тысяча таких съела бы всю память компьютера
    engine.frame.connect(keep)
    engine.ready.connect(ready.append)
    engine.start()
    wait(lambda: engine.alive)
    engine.request(width=13, height=8)
    engine.request(width=8, height=8)
    wait(lambda: len(ready) == 2)
    engine.request(width=10, height=8)
    wait(lambda: frames)
    assert frames[-1].width() == 10
    engine.stop()


def test_many_requests_collapse_to_last(tmp_path):
    engine = fake(tmp_path, """
        print(json.dumps({"type": "ready"}), flush=True)
        for line in sys.stdin:
            m = json.loads(line)
            if m["type"] == "frame":
                open(sys.argv[1], "wb").write(bytes(m["width"] * m["height"] * 4))
                print(json.dumps({"type": "frame", "width": m["width"], "height": m["height"]}), flush=True)
    """)
    frames = []

    def keep(image):
        frames.append(image.copy())         # память общая: следующий кадр её перепишет
        if len(frames) > KEPT:
            frames[-KEPT - 1] = None        # кадр Full HD — 8 МБ: тысяча таких съела бы всю память компьютера
    engine.frame.connect(keep)
    engine.start()
    wait(lambda: engine.alive)
    for step in range(10, 60):
        engine.request(width=step, height=4)
    wait(lambda: frames and frames[-1].width() == 59)
    assert len(frames) == 2
    engine.stop()
    assert not engine.memory.exists()


@built
def test_vulnerable_image_library_is_not_shipped():
    """ImageSharp исключён из движка нарочно: docs/plan/PLAN.md."""
    assert not list(process.HOST.parent.glob("SixLabors*"))
    assert "SixLabors" not in process.HOST.with_suffix(".deps.json").read_text()


@built
def test_grid_is_visible_light_and_spoils_nothing(real):
    """Сетка светлее земли под ней, а всё остальное с ней и без неё одинаково."""
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("light", [0, 5, 0], [-60, 20, 0], [1] * 3),
                         ("cube", [0, 1, 0], [0] * 3, [1] * 3)))
    camera = OrbitCamera()
    plain = shoot(real, camera)
    count = len(real.frames)
    for _ in range(3):
        real.request(**{**view(camera), "grid": True})
        wait(lambda: len(real.frames) > count)
        count = len(real.frames)
    gridded = real.frames[-1]
    assert is_red(gridded, QPointF(200, 150))
    lighter = darker = 0
    for y in range(300):
        for x in range(400):
            difference = QColor(gridded.pixel(x, y)).lightness() - QColor(plain.pixel(x, y)).lightness()
            lighter += difference > 8
            darker += difference < -8
    assert lighter > 1000 and darker < lighter / 20, (lighter, darker)


@built
def test_many_shadow_lamps_do_not_crash(real):
    """Карта теней не резиновая: солнце, 30 ламп и 30 прожекторов, и всё это при смене размера."""
    items = [("light", [0, 9, 0], [-50, 0, 0], [1] * 3), ("plane", [0] * 3, [0] * 3, [4, 1, 4])]
    items += [(kind, [step % 6 * 3 - 8, 2, step // 6 * 3 - 8], [-70, 0, 0], [1] * 3) for step in range(30) for kind in ("lamp", "spot")]
    real.doc.reset(scene(*items))
    for size in ({"w": 300, "h": 200}, {"w": 900, "h": 500}):
        shoot(real, OrbitCamera(), 2, **size)


def brightness(image, at):
    return QColor(image.pixel(at.toPoint())).lightness()


def lit(doc, name, **values):
    item = presets.make(doc, name)
    item["components"]["Transform"]["Position"] = [0, 1.5, 0]
    for component, fields in values.items():
        item["components"].setdefault(component, schema.defaults(schema.COMPONENTS[component])).update(fields)
    return item


@built
def test_lamp_range_matters(real):
    camera = OrbitCamera()
    far = Projector(camera, 400, 300).point(QVector3D(4, 0, 0))
    seen = []
    for distance in (2.0, 30.0):
        real.doc.reset({"scene": {"l": lit(real.doc, "lamp", Light={"Range": distance}),
                                  **scene(("plane", [0] * 3, [0] * 3, [1] * 3))["scene"]}})
        seen.append(brightness(shoot(real, camera), far))
    assert seen[0] < 5 < seen[1]


@built
def test_light_does_not_burn_nearby_surface(real):
    """Наш шейдер света правда подключился: рядом с лампой яркость растёт не бесконечно."""
    camera = OrbitCamera()
    under = Projector(camera, 400, 300).point(QVector3D(0, 0, 0))
    lamp = lit(real.doc, "lamp", Light={"Range": 40.0, "Intensity": .4, "Color": "#ffffff"})
    lamp["components"]["Transform"]["Position"] = [0, .15, 0]
    real.doc.reset({"scene": {"l": lamp, **scene(("plane", [0] * 3, [0] * 3, [1] * 3))["scene"]}})
    near = shoot(real, camera).pixelColor(under.toPoint())
    assert 10 < near.lightness() < 250


@built
def test_rect_light_shines_only_forward(real):
    """Прямоугольная лампа над полом: лицом вниз — пол под ней светлый, лицом вверх — тёмный (светит в одну сторону)."""
    camera = OrbitCamera()
    under = Projector(camera, 400, 300).point(QVector3D(0, 0, 0))
    seen = []
    for tilt in (-90, 90):
        lamp = lit(real.doc, "rect_light", Light={"Range": 10.0, "Intensity": .4, "Color": "#ffffff", "Width": 2.0, "Height": 2.0, "CastShadows": False})
        lamp["components"]["Transform"]["Position"] = [0, 1.0, 0]
        lamp["components"]["Transform"]["Rotation"] = [tilt, 0, 0]
        real.doc.reset({"scene": {"l": lamp, **scene(("plane", [0] * 3, [0] * 3, [1] * 3))["scene"]}})
        seen.append(brightness(shoot(real, camera), under))
    assert max(seen) > 30, seen
    assert min(seen) < max(seen) / 3, seen


@built
@pytest.mark.parametrize("component,values", [("VolumetricFog", {"Density": .3}), ("PostProcessing", {"Exposure": 3.0}),
                                              ("PostProcessing", {"Vignette": 1.0}), ("PostProcessing", {"AmbientOcclusion": True, "DepthOfField": True, "Bloom": 3.0, "LensFlare": True, "FilmGrain": .5, "AutoExposure": True})])
def test_world_effects_change_picture_and_turn_off(real, component, values):
    items = scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("light", [0, 5, 0], [-50, 20, 0], [1] * 3), ("plane", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, .5, 0], [0, 30, 0], [1] * 3))
    real.doc.reset(items)
    camera = OrbitCamera()
    plain = shoot(real, camera, 8)
    assert sum(brightness(plain, QPointF(x, y)) for x in range(0, 400, 40) for y in range(0, 300, 30)) > 1000     # не чёрный кадр
    real.doc.edit("x", "scene", {"fx": lit(real.doc, "empty", **{component: values})})
    changed = shoot(real, camera, 8)
    assert changed != plain
    assert sum(brightness(changed, QPointF(x, y)) for x in range(0, 400, 40) for y in range(0, 300, 30)) > 1000
    real.doc.undo.undo()
    again = shoot(real, camera, 8)
    differ = sum(abs(brightness(again, QPointF(x, y)) - brightness(plain, QPointF(x, y))) for x in range(0, 400, 20) for y in range(0, 300, 20))
    assert differ / 300 < 4



def _hills(real, side, size=100):
    """Красная волнистая земля: по ней видно дыры между кусками."""
    import numpy
    from pg_editor.core.land import terrain
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("terrain", [0] * 3, [0] * 3, [1] * 3)))
    at = numpy.linspace(-8, 8, side)
    heights = (numpy.sin(at)[None, :] + numpy.cos(at * 1.3)[:, None]) * size * .02
    values = real.doc.data["scene"]["1"]["components"]["Terrain"]
    real.doc.patch("x", "scene", "1", ["components", "Terrain"], {
        **values, "Size": size, "Resolution": str(side), "Heights": terrain._encode(heights.astype("<f4")), "Layer1": "#ff0000"})


@built
@pytest.mark.parametrize("side", (129, 513))
def test_terrain_has_no_holes(real, side):
    """Сверху вниз видна только земля; чёрная или синяя точка — щель между кусками."""
    _hills(real, side, 400)
    camera = OrbitCamera()
    camera.pitch, camera.distance = 50.0, 90.0
    image = shoot(real, camera)
    holes = [(x, y) for x in range(0, 400, 2) for y in range(100, 300, 2)
             if (color := QColor(image.pixel(x, y))).red() < 1.5 * max(color.green(), color.blue())]
    assert not holes, holes[:10]


@built
def test_terrain_goes_away_and_comes_back(real):
    _hills(real, 129)
    camera = OrbitCamera()
    centre = QPointF(200, 200)
    assert is_red(shoot(real, camera), centre)
    real.doc.delete("x", "scene", ["1"])
    assert not is_red(shoot(real, camera, 2), centre)
    real.doc.undo.undo()
    assert is_red(shoot(real, camera, 2), centre)


@built
def test_terrain_picture(real, tmp_path):
    """Картинка слоя видна на земле, повторяется и перекрашивается цветом слоя."""
    from test_assets import png
    png(tmp_path / "Textures/red.png", (255, 0, 0))
    real.open_project(tmp_path)
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("terrain", [0] * 3, [0] * 3, [1] * 3)))
    camera = OrbitCamera()
    centre = QPointF(200, 200)
    real.doc.patch("x", "scene", "1", ["components", "Terrain", "Layer1"], "#ffffff")
    assert not is_red(shoot(real, camera), centre)
    real.doc.patch("x", "scene", "1", ["components", "Terrain", "Texture1"], "Textures/red.png")
    assert is_red(shoot(real, camera), centre)
    real.doc.patch("x", "scene", "1", ["components", "Terrain", "Layer1"], "#0000ff")
    assert not is_red(shoot(real, camera), centre)
    real.doc.patch("x", "scene", "1", ["components", "Terrain", "Texture1"], "Textures/none.png")
    assert not is_red(shoot(real, camera), centre)


def _grass(image):
    """Сколько точек цвета травы."""
    return sum((color := QColor(image.pixel(x, y))).red() > 60 and color.red() > 2 * max(color.green(), color.blue()) for x in range(0, 400, 2) for y in range(100, 300, 2))


@built
def test_grass_grows_only_where_painted(real):
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("terrain", [0] * 3, [0] * 3, [1] * 3)))
    camera = OrbitCamera()
    assert _grass(shoot(real, camera)) == 0
    red = {"Layer": 1, "Density": 20, "Height": .6, "Width": .1, "Distance": 60, "Wind": .5, "BottomColor": "#ff0000", "TopColor": "#ff0000"}
    real.doc.patch("x", "scene", "1", ["components", "Grass"], red)
    assert _grass(shoot(real, camera)) > 2000
    real.doc.patch("x", "scene", "1", ["components", "Grass", "Layer"], 2)          # вторым слоем ничего не покрашено
    assert _grass(shoot(real, camera, 2)) == 0
    real.doc.patch("x", "scene", "1", ["components", "Grass", "Layer"], 0)          # везде
    assert _grass(shoot(real, camera, 2)) > 2000
    real.doc.patch("x", "scene", "1", ["active"], False)
    assert _grass(shoot(real, camera, 2)) == 0
    real.doc.undo.undo()
    assert _grass(shoot(real, camera, 2)) > 2000
    real.doc.delete("x", "scene", ["1"])
    assert _grass(shoot(real, camera, 2)) == 0


@built
def test_grass_without_terrain_is_nothing(real):
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 0, 0], [0] * 3, [1] * 3)))
    real.doc.patch("x", "scene", "1", ["components", "Grass"], {"BottomColor": "#ff0000", "TopColor": "#ff0000"})
    real.doc.patch("x", "scene", "1", ["components", "MeshRenderer", "Color"], "#00ff00")
    assert _grass(shoot(real, OrbitCamera())) == 0


@built
def test_scene_draw_modes(real):
    """Вид «Сцены»: каркас — у куба видны только рёбра; без теней — под кубом светло; Game всегда обычный."""
    from PyQt6.QtGui import QColor
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 1, 0], [0] * 3, [2, 2, 2])))
    camera = OrbitCamera()
    centre = QPointF(200, 150)

    def frame(draw, frames=3):
        for _ in range(frames):
            count = len(real.frames)
            real.request(**view(camera), draw=draw)
            wait(lambda: len(real.frames) > count)
        return real.frames[-1]
    shaded = frame("Shaded")
    assert is_red(shaded, centre)
    wire = frame("Wireframe")
    reds = sum(is_red(wire, QPointF(x, y)) for x in range(120, 280, 4) for y in range(80, 220, 4))
    assert not is_red(wire, centre) and reds > 5                 # середина грани пустая, рёбра красные
    assert is_red(frame("Shaded"), centre)                        # и обратно — без перезапуска
    both = frame("ShadedWireframe")
    blacks = sum(QColor(both.pixel(x, y)).lightness() < 40 for x in range(120, 280, 2) for y in range(80, 220, 2))
    assert is_red(both, centre) and blacks > 20, blacks          # грань красная, по рёбрам — чёрные линии
    plain = frame("Shaded")
    assert sum(QColor(plain.pixel(x, y)).lightness() < 40 for x in range(120, 280, 2) for y in range(80, 220, 2)) < blacks / 4
    floor = presets.make(real.doc, "plane")
    floor["components"]["Transform"].update(Scale=[20, 1, 20])
    floor["components"]["MeshRenderer"]["Color"] = "#ffffff"
    sun = presets.make(real.doc, "light")
    sun["components"]["Transform"]["Rotation"] = [-50, 30, 0]                 # наискось: тень ложится рядом с кубом
    real.doc.edit("x", "scene", {"floor": floor, "sun": sun})
    camera.look_from("top")
    camera.distance = 10

    def dark(image):
        return sum(QColor(image.pixel(x, y)).lightness() < 190 and not is_red(image, QPointF(x, y))
                   for x in range(0, 400, 5) for y in range(0, 300, 5))
    with_shadow, without = dark(frame("Shaded", 6)), dark(frame("NoShadows", 6))
    assert with_shadow > 20 and without < with_shadow / 4, (with_shadow, without)
    assert dark(frame("Shaded", 6)) > 20                         # тени вернулись


@built
def test_switched_off_folder_hides_its_children(real):           # noqa: F811
    """12.12: папка больше не родитель в мире отрисовки (у неё нет места) — но выключенная папка по-прежнему прячет детей."""
    data = scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 0, 0], [0] * 3, [2] * 3))
    data["scene"]["f"] = presets.make_folder(Document(), "Enviroment", None)
    data["scene"]["1"]["parent"] = "f"
    real.doc.reset(data)
    camera = OrbitCamera()
    centre = QPointF(200, 150)
    assert is_red(shoot(real, camera, width=400, height=300), centre)
    real.doc.patch("x", "scene", "f", ["active"], False)
    assert not is_red(shoot(real, camera, width=400, height=300), centre)
    real.doc.patch("x", "scene", "f", ["active"], True)
    assert is_red(shoot(real, camera, width=400, height=300), centre)


@built
def test_wide_view_of_dense_grass_loses_no_side(real):
    """Её 11.12: «далеко уйдёшь, побежишь, смотришь в сторону центра — трава исчезает». Пучков в кадре было не больше 131 тысячи,
    а раскладывались они от угла поля: широкий кадр на густую траву терял одну сторону целиком. Трава есть и у самой камеры, по всей ширине."""
    from PyQt6.QtGui import QVector3D
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("terrain", [0] * 3, [0] * 3, [1] * 3)))
    real.doc.patch("x", "scene", "1", ["components", "Terrain", "Size"], 1000.0)
    red = {"Layer": 0, "Density": 30.9, "Height": 1.4, "Width": .3, "Distance": 100, "Wind": 0, "BottomColor": "#ff0000", "TopColor": "#ff0000"}
    real.doc.patch("x", "scene", "1", ["components", "Grass"], red)
    camera = OrbitCamera()
    camera.target, camera.yaw, camera.pitch, camera.distance = QVector3D(0, 1.2, 0), 0.0, 4.0, 2.0      # смотрит вдоль поля, низко
    image = shoot(real, camera, 4, width=900, height=300)                    # кадр шире, чем у бегущей камеры

    def grass(xs, ys):
        return sum((color := QColor(image.pixel(x, y))).red() > 60 and color.red() > 2 * max(color.green(), color.blue()) for x in xs for y in ys)
    near = range(200, 300, 3)                                        # у самой камеры: пропадала именно она
    left, right = grass(range(0, 300, 3), near), grass(range(600, 900, 3), near)
    assert left > 2000 and right > 2000, (left, right)



@built
def test_far_grass_is_the_simple_level_and_still_covers(real):
    """Её 14.12: «у травы нет LOD». Дальше 30 % дальности пучок — две травинки вместо пяти (GrassMeshes.Far), и дальние
    пучки шире, чтобы поле вдали не лысело. Трава есть и вблизи, и вдали; вдали — не реже половины ближней."""
    from PyQt6.QtGui import QVector3D
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("terrain", [0] * 3, [0] * 3, [1] * 3)))
    real.doc.patch("x", "scene", "1", ["components", "Terrain", "Size"], 400.0)
    red = {"Layer": 0, "Density": 20, "Height": .8, "Width": .1, "Distance": 60, "Wind": 0, "BottomColor": "#ff0000", "TopColor": "#ff0000"}
    real.doc.patch("x", "scene", "1", ["components", "Grass"], red)
    camera = OrbitCamera()
    camera.target, camera.yaw, camera.pitch, camera.distance = QVector3D(0, 0, 0), 0.0, 35.0, 30.0     # сверху наискось: видно до дальней границы
    image = shoot(real, camera, 4, width=400, height=300)

    def share(ys):
        hits = sum((color := QColor(image.pixel(x, y))).red() > 60 and color.red() > 2 * max(color.green(), color.blue()) for x in range(0, 400, 4) for y in ys)
        return hits / (100 * len(ys))
    near, far = share(range(240, 300, 4)), share(range(60, 110, 4))       # низ кадра — у камеры, верх — дальше 18 м
    assert near > .5 and far > near / 2, (near, far)
