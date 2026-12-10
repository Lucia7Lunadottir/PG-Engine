"""Terrain в «Свойствах»: инструменты сверху, кисть и палитра слоёв (panels/inspector/terrain_card.py)."""
import numpy as np
import pytest
from PyQt6.QtGui import QVector3D

from helpers import drag
from pg_editor.core import presets
from pg_editor.core.land import terrain as tr
from pg_editor.panels.inspector import terrain_pages
from pg_editor.panels.inspector.terrain_card import TerrainCard
from test_tools import screen


@pytest.fixture
def card(win):
    win.land = presets.create(win.doc, "terrain")
    win.doc.select("scene", [])
    win.doc.select("scene", [win.land])
    terrain_pages.STATE.update(mode="raise_lower", Shape="Soft", Radius=8.0, Strength=.3, Height=0.0, Layer=1)
    found = next(c for c in win.inspector.cards if isinstance(c, TerrainCard))
    found.win = win
    return found


def values(win):
    return win.doc.data["scene"][win.land]["components"]["Terrain"]


def test_tabs_take_the_scene_tool(card):
    win = card.win
    card.tab_buttons["paint"].click()
    assert win.viewport.tool.name == "terrain" and win.viewport.tool.values["Brush"] == "Raise"
    card.tab_buttons["neighbor"].click()
    assert win.viewport.tool.values["Brush"] == "Neighbor"
    card.tab_buttons["trees"].click()
    assert win.viewport.tool.name == "trees"
    card.tab_buttons["settings"].click()
    assert card.pages[3].isVisibleTo(card) and not card.pages[1].isVisibleTo(card)
    assert not [e for e in card.editors if e[0][-1] in ("Layer1", "Texture2")]          # слои — в палитре, а не в настройках


def test_palette_picks_the_layer_and_edits_it(card):
    win = card.win
    card.tab_buttons["paint"].click()
    card.paint.mode.setCurrentIndex(list(terrain_pages.MODES).index("paint"))
    card.paint.mode.activated.emit(card.paint.mode.currentIndex())
    assert win.viewport.tool.values["Brush"] == "Paint"
    card.paint.swatches[2].click()
    assert win.viewport.tool.values["Layer"] == 3
    card.paint.layer_editors["Tiling3"].edited.emit(9.0)
    assert values(win)["Tiling3"] == 9.0
    drag(win.viewport, screen(win, QVector3D(-2, 0, 0)), screen(win, QVector3D(2, 0, 0)))
    paint = tr.paint_of(values(win)["Paint"])
    assert paint[64, 64, 2] > 100                                   # покрасили третьим слоем


def test_set_height_and_flatten_all(card):
    win = card.win
    card.tab_buttons["paint"].click()
    card.paint.mode.setCurrentIndex(list(terrain_pages.MODES).index("set_height"))
    card.paint.mode.activated.emit(card.paint.mode.currentIndex())
    card.paint.rows["Height"].edited.emit(3.0)
    card.paint.rows["Strength"].edited.emit(2.0)
    for _ in range(4):
        drag(win.viewport, screen(win, QVector3D(-1, 0, 0)), screen(win, QVector3D(1, 0, 0)))
    middle = tr.heights_of(values(win)["Heights"])[64, 64]
    assert 1.5 < middle <= 3.01                                      # тянется к высоте 3, выше не уходит
    count = win.doc.undo.count()
    card.paint.flatten.click()
    assert np.allclose(tr.heights_of(values(win)["Heights"]), 3.0) and win.doc.undo.count() == count + 1


def test_brush_shapes_differ():
    t = tr.Terrain({"Size": 100, "Heights": "", "Paint": "", "Resolution": "129"}, QVector3D())
    window = t.window(0, 0, 10)
    soft, hard, noise = (t.falloff(0, 0, 10, window, s) for s in ("Soft", "Hard", "Noise"))
    assert hard.sum() > soft.sum() > noise.sum() > 0
    assert hard.max() == pytest.approx(1) and soft.max() == pytest.approx(1)


# --- до восьми слоёв ---------------------------------------------------------------------------------------
def paint_mode(card):
    card.tab_buttons["paint"].click()
    card.paint.mode.setCurrentIndex(list(terrain_pages.MODES).index("paint"))
    card.paint.mode.activated.emit(card.paint.mode.currentIndex())


def test_layers_are_added_painted_and_removed(card):
    from pg_editor.core.land import terrain_layers
    win = card.win
    paint_mode(card)
    assert len(card.paint.swatches) == 4
    for _ in range(3):
        card.paint.add_layer.click()
    assert values(win)["LayerCount"] == 7 and len(card.paint.swatches) == 7
    card.paint.swatches[5].click()                              # шестой слой
    card.paint.layer_editors["Layer6"].edited.emit("#ff0000")
    drag(win.viewport, screen(win, QVector3D(-2, 0, 0)), screen(win, QVector3D(2, 0, 0)))
    low, high = tr.paint_of(values(win)["Paint"]), tr.paint_of(values(win)["Paint2"], first=False)
    assert high[64, 64, 1] > 100 and low[64, 64, 0] < 150     # шестой — это второй в Paint2
    count = win.doc.undo.count()
    card.paint.swatches[1].click()                              # убрать второй: шестой станет пятым
    card.paint.remove_layer.click()
    v = values(win)
    assert v["LayerCount"] == 6 and v["Layer5"] == "#ff0000" and win.doc.undo.count() == count + 1
    high = tr.paint_of(v["Paint2"], first=False)
    assert high[64, 64, 0] > 100                                # краска переехала вместе со слоем
    weights = tr.Terrain(v, QVector3D()).paint.astype(int)
    assert (weights.sum(-1) >= 250).all()                       # доли не потерялись
    assert len(terrain_layers.layers_of(v)) == 6 and len(card.paint.swatches) == 6
