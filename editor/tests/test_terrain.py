import numpy
import pytest
from PyQt6.QtCore import QPoint
from PyQt6.QtGui import QVector3D

from helpers import drag
from pg_editor.core.land import ground, terrain
from pg_editor.core import presets, scene_ops
from test_engine import built, wait
from test_input import live                                     # noqa: F401
from test_tools import at, place, screen


@pytest.fixture
def land(win):
    win.land = presets.create(win.doc, "terrain")
    win.scene_page.use("terrain")
    return win


def heights(win):
    return terrain.heights_of(win.doc.data["scene"][win.land]["components"]["Terrain"]["Heights"])


@pytest.fixture
def sculpted(live):                                             # noqa: F811
    """Земля в «Сцене», которую рисует движок: мазок кисти считает он (SceneTools/Brushes, её выбор 16.12)."""
    win = live
    win.resize(1200, 800)
    win.show()
    win.tabs.setCurrentWidget(win.scene_page)
    win.land = presets.create(win.doc, "terrain")
    win.doc.select("scene", [win.land])
    win.scene_page.use("terrain")
    wait(lambda: win.viewport.image is not None and (win.viewport.told_tool or {}).get("anchor") == win.land, 60000)
    return win


def stroke(win, brush, start=(-2, 0, 0), end=(2, 0, 0), strength=.3):
    """Мазок мышью от a до b; движок присылает его частями — ждём, пока последняя запишется."""
    win.viewport.tool.values.update(Brush=brush, Strength=strength)
    win.viewport.update()
    wait(lambda: (win.viewport.told_tool or {}).get("brush") == brush and win.viewport.told_tool.get("strength") == strength, 20000)
    before = win.doc.undo.count()
    drag(win.viewport, screen(win, QVector3D(*start)), screen(win, QVector3D(*end)))
    wait(lambda: win.doc.undo.count() > before, 20000)
    calm = [None, 0]

    def settled():                                          # части мазка перестали приходить
        now = win.doc.data["scene"][win.land]["components"]["Terrain"]
        text = now["Heights"] + now["Paint"] + now.get("Paint2", "")
        calm[1] = calm[1] + 1 if text == calm[0] else 0
        calm[0] = text
        return calm[1] >= 8
    wait(settled, 20000)


def hill(win, height=5.0):
    """Ровный купол в центре (высоты пишутся прямо, без кисти)."""
    values = win.doc.data["scene"][win.land]["components"]["Terrain"]
    side = terrain.side_of(values)
    line = numpy.linspace(-values["Size"] / 2, values["Size"] / 2, side)
    d2 = (line[None, :] ** 2 + line[:, None] ** 2) / 100
    old = terrain.heights_of(values["Heights"], side)
    dome = old + numpy.clip(1 - d2, 0, 1) ** 2 * height
    win.doc.patch("x", "scene", win.land, ["components", "Terrain"], {**values, "Heights": terrain.encoded(dome.astype("<f4"))})


@built
def test_sculpt_is_one_undo_and_survives_save(sculpted, tmp_path):
    win, count = sculpted, sculpted.doc.undo.count()
    stroke(win, "Raise")
    assert heights(win).max() > .5 and heights(win)[0, 0] == 0 and win.doc.undo.count() == count + 1
    saved = heights(win).copy()
    win.doc.save(tmp_path / "a.pgscene")
    win.doc.load(tmp_path / "a.pgscene")
    assert (heights(win) == saved).all()


@built
def test_undo_restores_flat(sculpted):
    land = sculpted
    stroke(land, "Lower")
    assert heights(land).min() < -.5
    land.doc.undo.undo()
    assert not heights(land).any()


@built
def test_smooth_and_flatten(sculpted):
    land = sculpted
    land.viewport.camera.pitch = 60.0
    hill(land)
    rough = numpy.abs(numpy.diff(heights(land), axis=0)).max()
    for _ in range(3):
        stroke(land, "Smooth", (0, 5, 0), (1, 5, 0), 1.0)
    assert numpy.abs(numpy.diff(heights(land), axis=0)).max() < rough
    top = heights(land)[64, 64]
    land.viewport.tool.values["Radius"] = 3.0
    for _ in range(4):
        stroke(land, "Flatten", (0, float(top), 0), (.4, float(top), 0), 1.0)
    centre = heights(land)[63:66, 63:66]
    assert numpy.ptp(centre) < .1


@built
def test_paint_layer(sculpted):
    land = sculpted
    land.viewport.tool.values["Layer"] = 3
    for _ in range(3):
        stroke(land, "Paint", strength=1.0)
    paint = terrain.paint_of(land.doc.data["scene"][land.land]["components"]["Terrain"]["Paint"])
    assert paint[64, 64].argmax() == 2 and paint[0, 0].argmax() == 0 and not heights(land).any()


def test_objects_stand_on_hill(land):
    hill(land)
    cube = place(land, "cube", 0, 30, 0)
    scene_ops.drop_to_ground(land.doc, [cube])
    assert abs(at(land, cube).y() - 5.5) < .01
    tree = place(land, "tree", 0, 5.5, 0)
    land.scene_page.use("brush")
    drag(land.viewport, screen(land, QVector3D(0, 5, 0)), screen(land, QVector3D(2, 4.6, 0)))
    scene = land.doc.data["scene"]
    folder = next(key for key, value in scene.items() if value["folder"])
    spots = [at(land, key) for key, value in scene.items() if value["parent"] == folder]
    assert len(spots) > 3
    assert all(0 <= spot.y() - ground.height_at(scene, spot.x(), spot.z()) < .8 for spot in spots)
    assert max(spot.y() for spot in spots) > 3


def test_ray_hits_hill_not_plane(land):
    hill(land)
    target = QVector3D(2, ground.height_at(land.doc.data["scene"], 2, 3), 3)      # склон, обращённый к камере
    assert target.y() > 3
    land.viewport.camera.pitch = 50.0
    hit = land.viewport.context.ground(screen(land, target))
    assert (hit - target).length() < .3


def test_moved_terrain_and_outside(land):
    hill(land)
    land.doc.patch("x", "scene", land.land, ["components", "Transform", "Position"], [200, 10, 0])
    scene = land.doc.data["scene"]
    assert abs(ground.height_at(scene, 200, 0) - 15) < .01
    assert ground.height_at(scene, 0, 0) == 0


@pytest.mark.parametrize("bad", ["", "мусор", "AAAA", "eJw="])
def test_broken_data_is_flat(bad):
    assert not terrain.heights_of(bad).any() and (terrain.paint_of(bad)[..., 0] == 255).all()


def test_no_terrain_no_crash(win):
    win.scene_page.use("terrain")
    count = win.doc.undo.count()
    drag(win.viewport, QPoint(300, 400), QPoint(340, 420))
    assert win.doc.undo.count() == count


@pytest.mark.parametrize("side", terrain.SIDES)
def test_resolution_keeps_shape(land, side):
    hill(land)
    land.doc.patch("x", "scene", land.land, ["components", "Terrain", "Resolution"], str(side))
    scene = land.doc.data["scene"]
    assert ground.terrains(scene)[land.land].heights.shape == (side, side)
    assert abs(ground.height_at(scene, 0, 0) - 5) < .01
    hill(land, 1.0)
    assert abs(ground.height_at(land.doc.data["scene"], 0, 0) - 6) < .01


def test_engine_sends_only_changed_bands():
    """Её 16.12: «завис при рисовании, утечка памяти». Движок слал целые строки высот (~6 МБ) на каждое движение мыши —
    теперь только изменившиеся полосы, не чаще 20 раз в секунду (замер: 1200 движений по земле 1025 — память движка держится
    около 700 МБ, а было 1200 МБ уже на 400 и росло). Редактор подставляет полосы в свою строку."""
    from pg_editor.scene.engine_brush import spliced
    assert spliced("2:a,b,c", {"count": 3, "bands": {"1": "B"}}) == "2:a,B,c"
    assert spliced("old-one-piece", {"count": 2, "bands": {"0": "x", "1": "y"}}) == "2:x,y"      # старая строка — все полосы


def test_editor_sends_land_to_the_engine_as_changed_bands():
    """Её 16.12 «лаги»: правка земли уходила движку целиком (земля 1025 — 5 МБ) — теперь только изменившиеся полосы.
    Первый раз и после «пришли целиком» (land_again) — вся строка."""
    from pg_editor.engine.scene_sync import LandBands
    lands = LandBands()
    item = {"components": {"Terrain": {"Heights": "2:a,b,c", "Paint": "", "Size": 50}}}
    assert lands.thin("t", item)["components"]["Terrain"]["Heights"] == "2:a,b,c"          # первый раз — целиком
    changed = {"components": {"Terrain": {"Heights": "2:a,B,c", "Paint": "", "Size": 50}}}
    assert lands.thin("t", changed)["components"]["Terrain"]["Heights"] == {"$bands": 3, "bands": {"1": "B"}}
    lands.forget("t")
    assert lands.thin("t", changed)["components"]["Terrain"]["Heights"] == "2:a,B,c"       # после land_again — снова целиком
