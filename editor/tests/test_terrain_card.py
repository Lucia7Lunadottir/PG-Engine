"""Terrain в «Свойствах» (карточка — на C#: engine/src/PG.Editor/Inspector/TerrainCard.cs): что редактор делает по её просьбе —
взять кисть сцены, красить слоем, выровнять, добавить и убрать слои. Саму карточку проверяют test_inspector_widgets.py и
InspectorTests на C#."""
import numpy as np
import pytest
from PyQt6.QtGui import QVector3D

from helpers import drag, run
from pg_editor.core import presets
from pg_editor.core.land import terrain as tr
from test_tools import screen


@pytest.fixture
def land(win):
    win.land = presets.create(win.doc, "terrain")
    win.doc.select("scene", [])
    win.doc.select("scene", [win.land])
    return win


def values(win):
    return win.doc.data["scene"][win.land]["components"]["Terrain"]


def brush(win, mode="Raise", **more):
    """Так карточка просит кисть: вкладка и её настройки (TerrainCard.UsePaint)."""
    run(win, "use_tool", name="terrain", values={"Brush": mode, "Shape": "Soft", "Radius": 8.0, "Strength": .3, "Height": 0.0, "Layer": 1, **more})


def test_tabs_take_the_scene_tool(land):
    win = land
    brush(win)
    assert win.viewport.tool.name == "terrain" and win.viewport.tool.values["Brush"] == "Raise"
    brush(win, "Neighbor")
    assert win.viewport.tool.values["Brush"] == "Neighbor"
    run(win, "use_tool", name="trees", values={})
    assert win.viewport.tool.name == "trees"
    from pg_editor.app.remote_base import RemoteError
    with pytest.raises(RemoteError):
        run(win, "use_tool", name="move", values={})             # карточка берёт только кисть земли и деревья


def test_palette_picks_the_layer_and_edits_it(land):
    win = land
    brush(win, "Paint", Layer=3)
    assert win.viewport.tool.values["Brush"] == "Paint" and win.viewport.tool.values["Layer"] == 3
    run(win, "set", id=win.land, component="Terrain", field="Tiling3", value=9.0)
    assert values(win)["Tiling3"] == 9.0
    drag(win.viewport, screen(win, QVector3D(-2, 0, 0)), screen(win, QVector3D(2, 0, 0)))
    paint = tr.paint_of(values(win)["Paint"])
    assert paint[64, 64, 2] > 100                                   # покрасили третьим слоем


def test_set_height_and_flatten_all(land):
    win = land
    brush(win, "SetHeight", Height=3.0, Strength=2.0)
    for _ in range(4):
        drag(win.viewport, screen(win, QVector3D(-1, 0, 0)), screen(win, QVector3D(1, 0, 0)))
    middle = tr.heights_of(values(win)["Heights"])[64, 64]
    assert 1.5 < middle <= 3.01                                      # тянется к высоте 3, выше не уходит
    count = win.doc.undo.count()
    run(win, "terrain_flatten", id=win.land, height=3.0)
    assert np.allclose(tr.heights_of(values(win)["Heights"]), 3.0) and win.doc.undo.count() == count + 1


def test_brush_shapes_differ(win):
    t = tr.Terrain({"Size": 100, "Heights": "", "Paint": "", "Resolution": "129"}, QVector3D())
    window = t.window(0, 0, 10)
    soft, hard, noise = (t.falloff(0, 0, 10, window, s) for s in ("Soft", "Hard", "Noise"))
    assert hard.sum() > soft.sum() > noise.sum() > 0
    assert hard.max() == pytest.approx(1) and soft.max() == pytest.approx(1)
    from pathlib import Path
    shapes = dict(run(win, "brush_shapes"))                      # картинки форм для палитры карточки
    assert {"Soft", "Hard", "Noise"} <= set(shapes) and all(Path(p).is_file() for p in shapes.values())


# --- до восьми слоёв ---------------------------------------------------------------------------------------
def test_layers_are_added_painted_and_removed(land):
    from pg_editor.core.land import terrain_layers
    win = land
    assert len(terrain_layers.layers_of(values(win))) == 4
    for _ in range(3):
        run(win, "terrain_layer", id=win.land, what="add")
    assert values(win)["LayerCount"] == 7
    run(win, "set", id=win.land, component="Terrain", field="Layer6", value="#ff0000")
    brush(win, "Paint", Layer=6)                                # шестой слой
    drag(win.viewport, screen(win, QVector3D(-2, 0, 0)), screen(win, QVector3D(2, 0, 0)))
    low, high = tr.paint_of(values(win)["Paint"]), tr.paint_of(values(win)["Paint2"], first=False)
    assert high[64, 64, 1] > 100 and low[64, 64, 0] < 150     # шестой — это второй в Paint2
    count = win.doc.undo.count()
    run(win, "terrain_layer", id=win.land, what="remove", number=2)       # убрать второй: шестой станет пятым
    v = values(win)
    assert v["LayerCount"] == 6 and v["Layer5"] == "#ff0000" and win.doc.undo.count() == count + 1
    high = tr.paint_of(v["Paint2"], first=False)
    assert high[64, 64, 0] > 100                                # краска переехала вместе со слоем
    weights = tr.Terrain(v, QVector3D()).paint.astype(int)
    assert (weights.sum(-1) >= 250).all()                       # доли не потерялись
    assert len(terrain_layers.layers_of(v)) == 6
