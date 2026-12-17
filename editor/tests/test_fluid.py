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
    win.doc.patch("x", "scene", box, ["components", "Fluid"], {"Size": [4, 2, 2], "Spacing": 0.08, "Fill": 0.6, "Source": False,
                                                               "SourceWidth": 0.6, "Outlet": False, "Color": "#2f8fc9", "Foam": "#f4fbff", "MaxParticles": 60000})
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(0, 1, 0), 25, 25, 7
    _warm(win)
    win.scene_page.clock.set_always(True)
    shots = os.environ.get("PG_SHOT")
    for k in range(6):
        pause(700)
        if shots:
            win.viewport.image.save(f"{shots}-{k}.png")
    win.scene_page.clock.set_always(False)
