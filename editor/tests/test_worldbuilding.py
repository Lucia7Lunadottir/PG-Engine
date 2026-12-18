"""Worldbuilding: правила раскраски земли по высоте и склону (engine/src/PG.Core/Terrains/PaintRules.cs)."""
import numpy
import pytest
from PyQt6.QtGui import QColor, QVector3D

from helpers import raised, spotted
from pg_editor.core.land import ground, terrain
from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                       # noqa: F401
from test_play import errors, game, play                          # noqa: F401
from test_resident import red_box
from test_engine import wait


def green(image):
    """Доля травы: зелёный заметно ярче красного и синего."""
    found = [QColor(image.pixel(x, y)) for x in range(0, image.width(), 4) for y in range(0, image.height(), 4)]
    return sum(1 for color in found if color.green() > color.red() + 12 and color.green() > color.blue() + 12) / len(found)


def hill(side=129):
    """Левая половина — ровная, правая — склон 45°."""
    step = 100 / (side - 1)
    row = numpy.array([0.0 if x < side // 2 else (x - side // 2) * step for x in range(side)])
    return numpy.broadcast_to(row, (side, side))


@built
def test_steep_ground_turns_to_rock(real):                       # noqa: F811
    land, sky, sun = (presets.make(real.doc, preset) for preset in ("terrain", "sky", "light"))
    land["components"]["Terrain"]["Heights"] = terrain.encoded(hill())
    real.doc.reset({"scene": {"t": land, "s": sky, "l": sun}})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(0, 20, 0), 160.0, 89.0, 0.0
    plain = green(shoot(real, camera, 6))
    assert plain > .1                                            # правил нет — вся земля травяная
    real.doc.patch("x", "scene", "t", ["components", "Terrain", "Rules"], [{"Layer": 3, "MinSlope": 30, "MaxSlope": 90, "Blend": 3, "Noise": 0, "Strength": 1}])
    ruled = green(shoot(real, camera, 6))
    assert ruled < plain * .7, (plain, ruled)                    # склон стал камнем, ровное осталось травой
    assert ruled > plain * .2
    real.doc.patch("x", "scene", "t", ["components", "Terrain", "Rules"], [])
    assert abs(green(shoot(real, camera, 6)) - plain) < .02      # краска под правилом не испорчена


def reds(image):
    found = [QColor(image.pixel(x, y)) for x in range(0, image.width(), 3) for y in range(0, image.height(), 3)]
    return sum(1 for color in found if color.red() > 150 and color.green() < 90 and color.blue() < 90)


@built
def test_scatter_grows_by_rules_and_follows_the_ground(real, tmp_path):    # noqa: F811
    red_box(tmp_path / "Box.gltf")
    real.open_project(tmp_path)
    land, sky, sun, scatter = (presets.make(real.doc, preset) for preset in ("terrain", "sky", "light", "scatter"))
    land["components"]["Terrain"]["Heights"] = terrain.encoded(hill())
    scatter["components"]["Scatter"].update(Model="Box.gltf", Area=[100, 100], Density=8, Spacing=2, MaxSlope=20)
    real.doc.reset({"scene": {"t": land, "s": sky, "l": sun}})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(0, 20, 0), 160.0, 89.0, 0.0
    assert reds(shoot(real, camera, 6)) == 0
    real.doc.edit("x", "scene", {"c": scatter})
    image = shoot(real, camera, 6)
    half = image.width() // 2
    left, right = reds(image.copy(0, 0, half, image.height())), reds(image.copy(half, 0, half, image.height()))
    assert left > 20 and right < left * .1, (left, right)       # на ровном есть, на крутом нет
    real.doc.patch("x", "scene", "c", ["components", "Scatter", "MaxSlope"], 90)
    image = shoot(real, camera, 6)
    assert reds(image.copy(half, 0, half, image.height())) > left * .5      # правило сменили — рассыпка следом


SCATTER_SCRIPT = """
public partial struct Picker : IComponent
{
    int n;

    void Update()
    {
        n++;
        if (n != 60) return;
        bool found = Trees.Nearest(Vector3.Zero, 30, out var t);
        bool hit = Physics.Raycast(new Vector3(t.Place.X, 10, t.Place.Z), -Vector3.UnitY, out var top);
        Console.WriteLine($"FOUND {found} {hit} {top.Point.Y:0.0} {Trees.Remove(t.Place, .05f)} {Trees.Nearest(t.Place, .05f, out _)}");
    }
}
"""


@built
def test_scatter_has_trunks_in_game(game, tmp_path):            # noqa: F811
    """Рассыпка в игре — как лес: стволы твёрдые, код находит и рубит."""
    win, doc = game, game.doc
    red_box(tmp_path / "Models/Box.gltf")
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] in ("Pony", "Ground", "Plane")]:
        doc.edit("x", "scene", {pony_id: None})
    presets.create(doc, "terrain")
    rocks = presets.create(doc, "scatter")
    doc.patch("x", "scene", rocks, ["components", "Scatter"], {**doc.data["scene"][rocks]["components"]["Scatter"],
                                                               "Model": "Models/Box.gltf", "Collider": True, "TrunkHeight": 3.0, "Density": 4})
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Picker.cs").write_text(SCATTER_SCRIPT)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    presets.create(doc, "empty")
    win.inspector.add_component("Picker")
    play(win)
    wait(lambda: any(text.startswith("FOUND") for _l, text in win.lines), 40000)
    told = next(text for _l, text in win.lines if text.startswith("FOUND")).replace(",", ".")
    assert told == "FOUND True True 3.0 1 False", told
    assert not errors(win), errors(win)


# --- сплайны: дороги, реки, области -------------------------------------------------------------------
def spline_scene(doc, preset, places, **values):
    """Земля и сплайн с точками в этих местах."""
    land = presets.create(doc, "terrain")
    line = presets.create(doc, preset)
    doc.patch("x", "scene", line, ["components", "TerrainSpline"], {**doc.data["scene"][line]["components"]["TerrainSpline"], **values})
    kids = [entity_id for entity_id, entity in doc.ordered("scene") if entity["parent"] == line]
    for kid, place in zip(kids, places):
        doc.patch("x", "scene", kid, ["components", "Transform", "Position"], [float(coordinate) for coordinate in place])
    return land, line, kids


def test_river_lowers_the_ground_objects_stand_on(win):
    from pg_editor.core.land import ground
    land, line, kids = spline_scene(win.doc, "river", [[-40, 0, 0], [-10, 0, 0], [10, 0, 0], [40, 0, 0]], Depth=3.0, Width=8.0)
    scene = win.doc.data["scene"]
    assert ground.height_at(scene, 0, 0) == pytest.approx(-3, abs=.05)
    assert ground.height_at(scene, 0, 20) == pytest.approx(0, abs=1e-3)
    assert scene[land]["components"]["Terrain"]["Heights"] == ""            # сама лепка не тронута
    win.doc.patch("x", "scene", line, ["active"], False)
    assert ground.height_at(win.doc.data["scene"], 0, 0) == pytest.approx(0, abs=1e-3)


def test_engine_gets_splines_inside_the_terrain(win):
    from pg_editor.engine.scene_sync import whole
    land, line, kids = spline_scene(win.doc, "road", [[-30, 2, 5], [0, 2, 5], [30, 2, 5], [40, 2, 5]], Layer=3)
    win.doc.patch("x", "scene", land, ["components", "Transform", "Position"], [10.0, 1.0, 0.0])
    sent = whole(win.doc, None)["entities"][land]["components"]["Terrain"]["Splines"]
    assert sent[0]["Mode"] == "Road" and sent[0]["Layer"] == 3
    assert sent[0]["Points"][0] == [-40, 1, 5]                              # от середины земли
    assert "Splines" not in win.doc.data["scene"][land]["components"]["Terrain"]


def test_moving_a_point_resends_the_terrain(win):
    from pg_editor.engine.scene_sync import SceneSync
    land, line, kids = spline_scene(win.doc, "road", [[-30, 0, 0], [0, 0, 0], [30, 0, 0], [40, 0, 0]])
    sync = SceneSync.__new__(SceneSync)
    sent = []
    sync.doc, sync.pending, sync.clips, sync.send = win.doc, {kids[1]}, set(), lambda **options: sent.append(options)
    type(sync).alive = property(lambda self: True)
    try:
        sync.flush()
    finally:
        del type(sync).alive
    assert land in sent[0]["entities"]
    assert sent[0]["entities"][land]["components"]["Terrain"]["Splines"][0]["Points"][1] == [0, 0, 0]


def test_editor_and_engine_shape_alike():
    """Та же река, что в LandSplineTests.RiverCutsBelowTheLineButNeverRaises."""
    import json
    from pg_editor.core.land import land_splines
    heights = land_splines.shaped(numpy.zeros((129, 129), "<f4"), 128, json.dumps([{"Mode": "River", "Width": 10, "Falloff": 4, "Depth": 3, "Points": [[0, 0, -50], [0, 0, 50]]}]))
    assert heights[64, 64] == pytest.approx(-3, abs=.01)
    assert -3 <= heights[64, 67] <= -.5
    assert heights[64, 90] == 0


@built
def test_road_paints_its_layer_in_the_engine(real):            # noqa: F811
    real.doc.reset({"scene": {}})
    land, line, kids = spline_scene(real.doc, "road", [[-60, 0, 0], [-20, 0, 0], [20, 0, 0], [60, 0, 0]], Width=10.0, Layer=2)
    presets.create(real.doc, "sky")
    presets.create(real.doc, "light")
    real.doc.patch("x", "scene", land, ["components", "Terrain", "Layer2"], "#ff2020")
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(0, 0, 0), 120.0, 89.0, 0.0
    image = shoot(real, camera, 6)
    middle = reddish(image.copy(0, image.height() // 2 - 10, image.width(), 20))
    assert middle > 20, middle                                  # полоса дороги красная
    assert reddish(image.copy(0, 0, image.width(), image.height() // 4)) == 0
    real.doc.patch("x", "scene", line, ["components", "TerrainSpline", "Layer"], 0)
    assert reddish(shoot(real, camera, 6)) == 0                 # без слоя — только форма


def reddish(image):
    """Красное при любом свете: красный заметно сильнее зелёного и синего."""
    found = [QColor(image.pixel(x, y)) for x in range(0, image.width(), 3) for y in range(0, image.height(), 3)]
    return sum(1 for color in found if color.red() > color.green() + 40 and color.red() > color.blue() + 30)


@built
def test_river_bed_is_solid_in_game(game, tmp_path):            # noqa: F811
    """Физика и Terrain.Height видят русло, а не землю до реки."""
    win, doc = game, game.doc
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] in ("Pony", "Ground", "Plane")]:
        doc.edit("x", "scene", {pony_id: None})
    spline_scene(doc, "river", [[-40, 0, 0], [-10, 0, 0], [10, 0, 0], [40, 0, 0]], Depth=3.0, Width=8.0)
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Diver.cs").write_text("""
public partial struct Diver : IComponent
{
    int n;
    void Update()
    {
        if (++n != 30) return;
        Physics.Raycast(new Vector3(0, 10, 0), -Vector3.UnitY, out var bed);
        Physics.Raycast(new Vector3(0, 10, 20), -Vector3.UnitY, out var bank);
        Console.WriteLine($"BED {bed.Point.Y:0.0} {bank.Point.Y:0.0} {Terrain.Height(Vector3.Zero):0.0}");
    }
}
""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    presets.create(doc, "empty")
    win.inspector.add_component("Diver")
    play(win)
    wait(lambda: any(text.startswith("BED") for _l, text in win.lines), 40000)
    told = next(text for _l, text in win.lines if text.startswith("BED")).replace(",", ".").replace("-0.0", "0.0")
    assert told == "BED -3.0 0.0 -3.0", told
    assert not errors(win), errors(win)


# --- карта высот из файла и в файл ----------------------------------------------------------------------
@pytest.mark.parametrize("name", ["land.png", "land.raw"])
def test_heightmap_round_trip_through_the_menu(win, tmp_path, monkeypatch, name):
    from PyQt6.QtWidgets import QDialog, QFileDialog, QMessageBox
    from pg_editor.app import heightmap_files
    land = presets.create(win.doc, "terrain")
    shape = numpy.fromfunction(lambda z, x: numpy.sin(x * .1) * 4 + z * .2 - 3, (129, 129)).astype("<f4")
    win.doc.patch("x", "scene", land, ["components", "Terrain", "Heights"], terrain.encoded(shape))
    path = str(tmp_path / name)
    told = []
    monkeypatch.setattr(QFileDialog, "getSaveFileName", lambda *arguments, **options: (path, ""))
    monkeypatch.setattr(QFileDialog, "getOpenFileName", lambda *arguments, **options: (path, ""))
    monkeypatch.setattr(QMessageBox, "information", lambda *arguments: told.append(arguments[2]))
    monkeypatch.setattr(heightmap_files.RangeDialog, "exec", lambda self: told.append(self.values()) or QDialog.DialogCode.Accepted)
    assert {"heightmap_import", "heightmap_export"} <= set(heightmap_files.ACTIONS)        # пункты меню «⋮» карточки Terrain
    win.inspector.edits.component_action([land], "heightmap_export", "Terrain")
    win.doc.patch("x", "scene", land, ["components", "Terrain", "Heights"], "")
    win.inspector.edits.component_action([land], "heightmap_import", "Terrain")
    back = terrain.heights_of(win.doc.data["scene"][land]["components"]["Terrain"]["Heights"])
    if name.endswith(".png"):
        assert told[-1] == pytest.approx((float(shape.min()), float(shape.max())), abs=1e-3)     # PNG сам помнит диапазон
        assert numpy.abs(back - shape).max() < .01
    else:
        assert told[-1] == (0.0, 50.0)                                              # RAW не помнит: спросили
        assert back.min() == pytest.approx(0, abs=1e-3) and back.max() == pytest.approx(50, abs=1e-3)
    win.doc.undo.undo()
    assert win.doc.data["scene"][land]["components"]["Terrain"]["Heights"] == ""     # импорт — одна отмена


def test_broken_heightmap_is_refused(win, tmp_path, monkeypatch):
    from PyQt6.QtWidgets import QFileDialog, QMessageBox
    land = presets.create(win.doc, "terrain")
    bad = tmp_path / "bad.raw"
    bad.write_bytes(b"\x01\x02\x03")
    warned = []
    monkeypatch.setattr(QFileDialog, "getOpenFileName", lambda *arguments, **options: (str(bad), ""))
    monkeypatch.setattr(QMessageBox, "warning", lambda *arguments: warned.append(arguments[2]))
    win.inspector.edits.component_action([land], "heightmap_import", "Terrain")
    assert warned and win.doc.data["scene"][land]["components"]["Terrain"]["Heights"] == ""


# --- материал земли из Shader Graph -----------------------------------------------------------------------
@built
def test_terrain_takes_a_shader_graph_with_its_layers(real, tmp_path):     # noqa: F811
    """Граф красит слой 3 (склон по правилу) красным, слой 1 (ровное) — зелёным."""
    import json
    from test_shaders import node, wire
    nodes = {"s": node("Surface"), "l": node("TerrainLayers"), "c": node("Combine"),
             "1": wire("l", "Layer3", "c", "R"), "2": wire("l", "Layer1", "c", "G"), "3": wire("c", "RGB", "s", "Color")}
    (tmp_path / "Land.pgshader").write_text(json.dumps({"nodes": nodes}))
    (tmp_path / "Land.pgmat").write_text(json.dumps({"Shader": "Land.pgshader", "Values": {}}))
    real.open_project(tmp_path)
    land, sky, sun = (presets.make(real.doc, preset) for preset in ("terrain", "sky", "light"))
    land["components"]["Terrain"].update(Heights=terrain.encoded(hill()), Rules=[{"Layer": 3, "MinSlope": 30, "MaxSlope": 90, "Blend": 3, "Noise": 0, "Strength": 1}])
    real.doc.reset({"scene": {"t": land, "s": sky, "l": sun}})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(0, 20, 0), 160.0, 89.0, 0.0
    assert reddish(shoot(real, camera, 6)) == 0                 # свои слои: камень серый
    real.doc.patch("x", "scene", "t", ["components", "Terrain", "Material"], "Land.pgmat")
    image = shoot(real, camera, 6)
    assert reddish(image) > 30, reddish(image)                  # склон — красный из графа
    assert green(image) > .05                                   # ровное — зелёное из графа


# --- мазок кистью не пересобирает всю землю -----------------------------------------------------------------
@built
@pytest.mark.parametrize("ruled", [False, True])
def test_brush_patch_draws_the_same_as_a_fresh_read(real, ruled):     # noqa: F811
    """Движок кладёт мазок в прежние массивы (TerrainPatch.cs): картинка как у земли, прочитанной с нуля."""
    land, sky, sun = (presets.make(real.doc, preset) for preset in ("terrain", "sky", "light"))
    land["components"]["Terrain"]["Resolution"] = "257"
    if ruled:
        land["components"]["Terrain"]["Rules"] = [{"Layer": 3, "MinSlope": 20, "MaxSlope": 90, "Blend": 2, "Noise": 0, "Strength": 1}]
    real.doc.reset({"scene": {"t": land, "s": sky, "l": sun}})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(0, 0, 0), 90.0, 60.0, 30.0
    shoot(real, camera, 4)
    values = real.doc.data["scene"]["t"]["components"]["Terrain"]
    center = QVector3D(10, 0, -20)
    for brush, layer_index in (("Raise", 0), ("Raise", 1), ("Paint", 2), ("Smooth", 3)):
        land_now = ground.terrains(real.doc.data["scene"])["t"]
        now, at = real.doc.data["scene"]["t"]["components"]["Terrain"], center + QVector3D(layer_index * 6, 0, 0)
        values = spotted(now, land_now.center, at, 12, 1) if brush == "Paint" else raised(now, land_now.center, at, 12, 3 if brush == "Raise" else .5)
        real.doc.patch("x", "scene", "t", ["components", "Terrain"], values)
        shoot(real, camera, 4)
    patched = shoot(real, camera, 6)
    data = real.doc.data["scene"]
    real.doc.reset({"scene": {}})
    shoot(real, camera, 4)
    real.doc.reset({"scene": data})
    fresh = shoot(real, camera, 6)
    assert patched == fresh


@built
def test_sixth_layer_is_drawn_by_the_engine(real):           # noqa: F811
    """Слои 5–8 лежат в Paint2 и доходят до шейдера вторым цветом вершины."""
    land, sky, sun = (presets.make(real.doc, preset) for preset in ("terrain", "sky", "light"))
    weights = numpy.zeros((129, 129, 8), "u1")
    weights[..., 0] = 255
    weights[40:90, :, 0], weights[40:90, :, 5] = 0, 255          # полоса шестым слоем
    land["components"]["Terrain"] = terrain.painted({**land["components"]["Terrain"], "LayerCount": 6, "Layer6": "#ff2020"}, weights)
    real.doc.reset({"scene": {"t": land, "s": sky, "l": sun}})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(0, 0, 0), 120.0, 89.0, 0.0
    image = shoot(real, camera, 6)
    assert reddish(image) > 30, reddish(image)
    assert reddish(image.copy(0, 0, image.width(), image.height() // 5)) == 0
    real.doc.patch("x", "scene", "t", ["components", "Terrain", "Layer6"], "#20ff20")
    assert reddish(shoot(real, camera, 6)) == 0
