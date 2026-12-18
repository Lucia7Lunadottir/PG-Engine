"""Terrain в «Свойствах» (карточка — на C#: engine/src/PG.Editor/Inspector/TerrainCard.cs): что редактор делает по её просьбе —
взять кисть сцены, красить слоем, выровнять, добавить и убрать слои. Саму карточку проверяют test_inspector_widgets.py и
InspectorTests на C#."""
import numpy
import pytest
from PyQt6.QtGui import QVector3D

from helpers import drag, run, spotted
from pg_editor.core import presets
from pg_editor.core.land import terrain
from test_engine import built
from test_input import live                                     # noqa: F401
from test_terrain import sculpted, stroke                         # noqa: F401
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
    win.doc.patch("x", "scene", win.land, ["components", "Terrain"], spotted(values(win), QVector3D(), QVector3D(0, 0, 0), 3, 2))   # мазок кисти — движок
    paint = terrain.paint_of(values(win)["Paint"])
    assert paint[64, 64, 2] > 100                                   # покрасили третьим слоем


@built
def test_set_height_and_flatten_all(sculpted):             # noqa: F811
    """Кисть «Поставить высоту» считает движок (её выбор 16.12); «Выровнять всё» — команда карточки."""
    win = sculpted
    win.viewport.tool.values["Height"] = 3.0               # ровная земля на высоте 0 — к 3
    for _ in range(4):
        stroke(win, "SetHeight", (-1, 0, 0), (1, 0, 0), 2.0)
    middle = terrain.heights_of(values(win)["Heights"])[64, 64]
    assert 1.5 < middle <= 3.01                                      # тянется к высоте 3, выше не уходит
    count = win.doc.undo.count()
    run(win, "terrain_flatten", id=win.land, height=3.0)
    assert numpy.allclose(terrain.heights_of(values(win)["Heights"]), 3.0) and win.doc.undo.count() == count + 1


# --- до восьми слоёв ---------------------------------------------------------------------------------------
def test_layers_are_added_painted_and_removed(land):
    from pg_editor.core.land import terrain_layers
    win = land
    assert len(terrain_layers.layers_of(values(win))) == 4
    for _ in range(3):
        run(win, "terrain_layer", id=win.land, what="add")
    assert values(win)["LayerCount"] == 7
    run(win, "set", id=win.land, component="Terrain", field="Layer6", value="#ff0000")
    win.doc.patch("x", "scene", win.land, ["components", "Terrain"], spotted(values(win), QVector3D(), QVector3D(0, 0, 0), 3, 5))   # шестой слой
    low, high = terrain.paint_of(values(win)["Paint"]), terrain.paint_of(values(win)["Paint2"], first=False)
    assert high[64, 64, 1] > 100 and low[64, 64, 0] < 150     # шестой — это второй в Paint2
    count = win.doc.undo.count()
    run(win, "terrain_layer", id=win.land, what="remove", number=2)       # убрать второй: шестой станет пятым
    shown_values = values(win)
    assert shown_values["LayerCount"] == 6 and shown_values["Layer5"] == "#ff0000" and win.doc.undo.count() == count + 1
    high = terrain.paint_of(shown_values["Paint2"], first=False)
    assert high[64, 64, 0] > 100                                # краска переехала вместе со слоем
    weights = terrain.Terrain(shown_values, QVector3D()).paint.astype(int)
    assert (weights.sum(-1) >= 250).all()                       # доли не потерялись
    assert len(terrain_layers.layers_of(shown_values)) == 6
