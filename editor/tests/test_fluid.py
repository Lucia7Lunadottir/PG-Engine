"""Настоящая вода в коробке (её 17.12: «делай реальную воду», образец — Niagara Fluids): компонент Fluid, частицы на
видеокарте (engine/src/PG.Rendering/Fluid). Плотина у края -X рушится — волна бежит через коробку и успокаивается."""
import os

from PyQt6.QtGui import QVector3D

from test_engine import built
from test_input import live                                      # noqa: F401
from test_play import pause
from test_tools import place
from test_water import _warm


@built
def test_dam_break_runs_across_the_box(live):                    # noqa: F811
    win = live
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    box = place(win, "empty", 0, 1, 0)
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(0, 0.5, 0), 30, 35, 4.5
    _warm(win)                                                   # сначала шейдеры сцены, потом наливаем воду
    win.doc.patch("x", "scene", box, ["components", "Fluid"], {"Size": [4, 2, 2], "Spacing": 0.1, "Fill": 0.6, "Source": False,
                                                               "SourceWidth": 0.6, "Outlet": False, "Color": "#2f8fc9", "Foam": "#f4fbff", "MaxParticles": 4000})
    win.doc.select("scene", [])
    win.scene_page.clock.set_always(True)
    shots = os.environ.get("PG_SHOT")
    for index in range(6):
        pause(int(os.environ.get("PG_FLUID_PAUSE", "400")))
        if shots:
            win.viewport.image.save(f"{shots}-{index}.png")
    win.scene_page.clock.set_always(False)


@built
def test_waterfall_pours_and_flows_out(live):                    # noqa: F811
    """Водопад: источник на уступе (куб 1,6 × 1,5 м вплотную к краю −X), вода бежит к краю и срывается брызгами вниз, у +X уходит."""
    win = live
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    box = place(win, "empty", 0, 1, 0)
    cliff = place(win, "cube", -1.2, 0.75, 0)
    win.doc.patch("x", "scene", cliff, ["components", "Transform", "Scale"], [1.6, 1.5, 2.0])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(0, 0.8, 0), 35, 25, 6
    _warm(win)
    win.doc.patch("x", "scene", box, ["components", "Fluid"], {"Size": [4, 2, 2], "Spacing": 0.1, "Fill": 0, "Source": True,
                                                               "SourceWidth": 1.2, "Outlet": True, "Color": "#2f8fc9", "Foam": "#f4fbff", "MaxParticles": 4000})
    win.doc.select("scene", [])
    win.scene_page.clock.set_always(True)
    shots = os.environ.get("PG_SHOT")
    for index in range(6):
        pause(int(os.environ.get("PG_FLUID_PAUSE", "400")))
        if shots:
            win.viewport.image.save(f"{shots}-fall-{index}.png")
    win.scene_page.clock.set_always(False)


@built
def test_water_flows_around_a_block(live):                       # noqa: F811
    """Предмет в воде: волна обвала плотины обтекает куб — капель внутри него нет (PG_FLUID_DEBUG пишет FLUIDSOLID)."""
    win = live
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    box = place(win, "empty", 0, 1, 0)
    block = place(win, "cube", 0.8, 0.5, 0)
    win.doc.patch("x", "scene", block, ["components", "Transform", "Scale"], [0.6, 1, 0.6])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(0, 0.5, 0), 30, 35, 4.5
    _warm(win)
    win.doc.patch("x", "scene", box, ["components", "Fluid"], {"Size": [4, 2, 2], "Spacing": 0.1, "Fill": 0.6, "Source": False,
                                                               "SourceWidth": 0.6, "Outlet": False, "Color": "#2f8fc9", "Foam": "#f4fbff", "MaxParticles": 4000})
    win.doc.select("scene", [])
    win.scene_page.clock.set_always(True)
    shots = os.environ.get("PG_SHOT")
    for index in range(6):
        pause(int(os.environ.get("PG_FLUID_PAUSE", "400")))
        if shots:
            win.viewport.image.save(f"{shots}-block-{index}.png")
    win.scene_page.clock.set_always(False)
