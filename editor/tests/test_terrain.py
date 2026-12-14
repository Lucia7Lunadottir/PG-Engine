import time

import numpy as np
import pytest
from PyQt6.QtCore import QPoint
from PyQt6.QtGui import QPixmap, QVector3D

from helpers import drag
from pg_editor.core.land import ground, terrain as tr
from pg_editor.core import presets, scene_ops as so
from test_tools import at, place, screen


@pytest.fixture
def land(win):
    win.land = presets.create(win.doc, "terrain")
    win.scene_page.use("terrain")
    return win


def heights(win):
    return tr.heights_of(win.doc.data["scene"][win.land]["components"]["Terrain"]["Heights"])


def stroke(win, brush, a=(-2, 0, 0), b=(2, 0, 0), strength=.3):
    win.viewport.tool.values.update(Brush=brush, Strength=strength)
    drag(win.viewport, screen(win, QVector3D(*a)), screen(win, QVector3D(*b)))


def hill(win, height=5.0):
    """Ровный купол в центре."""
    values = win.doc.data["scene"][win.land]["components"]["Terrain"]
    t = ground.terrains(win.doc.data["scene"])[win.land]
    new = tr.brushed(values, t, "Raise", QVector3D(0, 0, 0), 10, height, 0, 0)
    win.doc.patch("x", "scene", win.land, ["components", "Terrain"], new)


def test_sculpt_is_one_undo_and_survives_save(land, tmp_path):
    win, count = land, land.doc.undo.count()
    stroke(win, "Raise")
    assert heights(win).max() > .5 and heights(win)[0, 0] == 0 and win.doc.undo.count() == count + 1
    saved = heights(win).copy()
    win.doc.save(tmp_path / "a.pgscene")
    win.doc.load(tmp_path / "a.pgscene")
    assert (heights(win) == saved).all()


def test_undo_restores_flat(land):
    stroke(land, "Lower")
    assert heights(land).min() < -.5
    land.doc.undo.undo()
    assert not heights(land).any()


def test_smooth_and_flatten(land):
    land.viewport.camera.pitch = 60.0
    hill(land)
    rough = np.abs(np.diff(heights(land), axis=0)).max()
    for _ in range(3):
        stroke(land, "Smooth", (0, 5, 0), (1, 5, 0), 1.0)
    assert np.abs(np.diff(heights(land), axis=0)).max() < rough
    top = heights(land)[64, 64]
    land.viewport.tool.values["Radius"] = 3.0
    for _ in range(4):
        stroke(land, "Flatten", (0, float(top), 0), (.4, float(top), 0), 1.0)
    centre = heights(land)[63:66, 63:66]
    assert np.ptp(centre) < .1


def test_paint_layer(land):
    land.viewport.tool.values["Layer"] = 3
    for _ in range(3):
        stroke(land, "Paint", strength=1.0)
    p = tr.paint_of(land.doc.data["scene"][land.land]["components"]["Terrain"]["Paint"])
    assert p[64, 64].argmax() == 2 and p[0, 0].argmax() == 0 and not heights(land).any()


def test_objects_stand_on_hill(land):
    hill(land)
    cube = place(land, "cube", 0, 30, 0)
    so.drop_to_ground(land.doc, [cube])
    assert abs(at(land, cube).y() - 5.5) < .01
    tree = place(land, "tree", 0, 5.5, 0)
    land.scene_page.use("brush")
    drag(land.viewport, screen(land, QVector3D(0, 5, 0)), screen(land, QVector3D(2, 4.6, 0)))
    scene = land.doc.data["scene"]
    folder = next(i for i, e in scene.items() if e["folder"])
    spots = [at(land, i) for i, e in scene.items() if e["parent"] == folder]
    assert len(spots) > 3
    assert all(0 <= s.y() - ground.height_at(scene, s.x(), s.z()) < .8 for s in spots)
    assert max(s.y() for s in spots) > 3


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
    assert not tr.heights_of(bad).any() and (tr.paint_of(bad)[..., 0] == 255).all()


def test_no_terrain_no_crash(win):
    win.scene_page.use("terrain")
    count = win.doc.undo.count()
    drag(win.viewport, QPoint(300, 400), QPoint(340, 420))
    assert win.doc.undo.count() == count


def test_speed(land):
    """Лепить должно быть приятно: касание кисти вместе с перерисовкой."""
    hill(land)
    pixmap = QPixmap(land.viewport.size())
    best = min(_timed(land, pixmap) for _ in range(5))
    print(f"\nкасание + кадр: {best * 1000:.0f} мс")
    assert best < .12


def _timed(win, pixmap):
    start = time.perf_counter()
    hill(win, .2)
    win.viewport.render(pixmap)
    return time.perf_counter() - start


@pytest.mark.parametrize("side", tr.SIDES)
def test_resolution_keeps_shape(land, side):
    hill(land)
    land.doc.patch("x", "scene", land.land, ["components", "Terrain", "Resolution"], str(side))
    scene = land.doc.data["scene"]
    assert ground.terrains(scene)[land.land].heights.shape == (side, side)
    assert abs(ground.height_at(scene, 0, 0) - 5) < .01
    hill(land, 1.0)
    assert abs(ground.height_at(land.doc.data["scene"], 0, 0) - 6) < .01


def test_brush_outside_changes_nothing(land):
    values = land.doc.data["scene"][land.land]["components"]["Terrain"]
    t = ground.terrains(land.doc.data["scene"])[land.land]
    new = tr.brushed(values, t, "Smooth", QVector3D(500, 0, -500), 10, 1, 0, 0)
    assert not tr.heights_of(new["Heights"]).any()


def test_brush_repacks_only_touched_bands(land):
    for _ in range(2):
        hill(land)
    values = land.doc.data["scene"][land.land]["components"]["Terrain"]
    before = tr._encode(tr.heights_of(values["Heights"]))
    corner = tr.brushed({**values, "Heights": before}, ground.terrains(land.doc.data["scene"])[land.land], "Raise",
                        QVector3D(-40, 0, -40), 5, 1, 0, 0)["Heights"]
    was, now = before.split(","), corner.split(",")
    assert was[0] != now[0] and was[1:] == now[1:]
    assert tr.heights_of(corner).max() > 9 and tr.heights_of(tr._pack(tr.heights_of(corner))).max() > 9    # и старый вид читается


def test_height_brush_does_not_gather_all_paint_and_reuses_its_heights():
    """Её 14.12: лепка земли лагала на урезанной частоте. На каждый шаг кисти склеивались все 8 слоёв краски
    (1025 × 1025 × 8) и только что сделанная сетка высот распаковывалась обратно: 11 мс на шаг, стало 2,4."""
    from PyQt6.QtGui import QVector3D
    from pg_editor.core import schema
    from pg_editor.core.land import terrain as land
    values = {**schema.defaults(schema.COMPONENTS["Terrain"]), "Resolution": "513", "Size": 200.0}
    ground = land.Terrain(values, QVector3D(0, 0, 0))
    raised = land.brushed(values, ground, "Raise", QVector3D(0, 0, 0), 6, .5, 0, 0)
    assert "paint" not in ground.__dict__                              # краска целиком не собиралась
    fresh = land.heights_of(raised["Heights"], 513)
    honest = land._heights_decoded(raised["Heights"], 513)
    assert fresh is not honest and (fresh == honest).all() and fresh.max() > 0
    painted = land.brushed(values, ground, "Paint", QVector3D(0, 0, 0), 6, 1, 0, 1)
    assert painted["Paint"] != values["Paint"]                         # кисть краски по-прежнему красит
