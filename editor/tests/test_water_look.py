"""Вид воды (её 17.12: «вид воды в глубине, течение рек и водопадов»): дно уходит вглубь — вода синеет и мутнеет, на мелком
блики-каустика; река течёт (FlowSpeed); наклонённая вода — водопад с полосами пены. Шейдер Water.pgsl; проверка — снимки
(PG_SHOT) и что шейдер собрался (вода не пропала с кадра)."""
import os

from PyQt6.QtGui import QColor, QVector3D

from test_engine import built
from test_input import live                                      # noqa: F401
from test_play import pause
from test_tools import place
from test_water import _warm


def _water(win, x, y, z, scale, **fields):
    win.create("water")
    water = win.doc.selection["scene"][-1]
    win.doc.patch("x", "scene", water, ["components", "Transform", "Position"], [x, y, z])
    win.doc.patch("x", "scene", water, ["components", "Transform", "Scale"], scale)
    for name, value in fields.items():
        win.doc.patch("x", "scene", water, ["components", "Water", name], value)
    return water


@built
def test_deep_river_and_waterfall_look(live):                    # noqa: F811
    win = live
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    slope = place(win, "cube", 0, -1.5, 0)                       # дно: склон из мелкого в глубину
    win.doc.patch("x", "scene", slope, ["components", "Transform", "Scale"], [30, 1, 30])
    win.doc.patch("x", "scene", slope, ["components", "Transform", "Rotation"], [0, 0, 8])
    _water(win, 0, 1.2, 0, [2, 1, 2], FlowSpeed=float(os.environ.get("PG_FLOW", "0")))
    cliff = place(win, "cube", 9, 3, 0)
    win.doc.patch("x", "scene", cliff, ["components", "Transform", "Scale"], [2, 6, 6])
    fall = _water(win, 7.9, 3.4, 0, [0.4, 1, 0.5])               # водопад: вода повёрнута почти отвесно у края скалы
    win.doc.patch("x", "scene", fall, ["components", "Transform", "Rotation"], [0, 0, 80])
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(*(float(number) for number in os.environ.get("PG_CAM", "3,1.5,0,30,28,16").split(",")[:3])), *(float(number) for number in os.environ.get("PG_CAM", "3,1.5,0,30,28,16").split(",")[3:])
    _warm(win)
    win.scene_page.clock.set_always(True)
    pause(1500)
    image = win.viewport.image.copy()
    if os.environ.get("PG_SHOT"):
        image.save(os.environ["PG_SHOT"] + "-look.png")
    win.scene_page.clock.set_always(False)
    blue = sum(1 for x in range(0, image.width(), 6) for y in range(0, image.height(), 6)
               if QColor(image.pixel(x, y)).blue() > QColor(image.pixel(x, y)).red() + 25)
    assert blue > 200, blue                                      # вода видна: шейдер собрался
