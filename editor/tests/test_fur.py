"""Мех — свой вид материала, Style = Fur, с маской (её 10.12: «мех не готов», «мех должен быть отдельным шейдером,
с возможностью маски»): Fur Shell — оболочки вдоль нормалей, волоски вырезаны; растёт и на моделях с костями, и на
готовых формах. Проверка: шар в меху занимает в кадре больше места, чем голый; с чёрной маской — столько же."""
import json
from pathlib import Path

from PyQt6.QtGui import QImage, QVector3D

from pg_editor.core import schema
from test_engine import built
from test_input import live                                      # noqa: F401
from test_tools import place
from test_water import _warm


def _area(image):
    """Сколько в кадре рыжего шара (через точку)."""
    return sum(1 for x in range(0, image.width(), 2) for y in range(0, image.height(), 2)
               if (color := image.pixelColor(x, y)).red() > color.blue() + 40 and color.red() > color.green())


@built
def test_fur_makes_the_ball_fluffier(live):                      # noqa: F811
    win = live
    root = Path(win.workspace.project)
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    ball = place(win, "sphere", 0, 1, 0)
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(0, 1, 0), 0, 0, 1.6
    black = QImage(4, 4, QImage.Format.Format_RGB32)
    black.fill(0)
    black.save(str(root / "Bald.png"))
    widths = []
    for style, mask in (("Lit", ""), ("Fur", ""), ("Fur", "Bald.png")):
        name = f"Fur{len(widths)}.pgmat"
        (root / name).write_text(json.dumps({**schema.defaults(schema.MATERIAL), "Color": "#c08850", "Style": style, "FurLength": .25, "FurMask": mask}))
        win.doc.patch("x", "scene", ball, ["components", "MeshRenderer", "Material"], name)
        _warm(win)
        widths.append(_area(win.viewport.image))
    bare, furry, masked = widths                  # у Lit меха нет даже с длиной: мех — только у стиля Fur
    assert bare > 2000 and furry > bare * 1.08, widths             # в меху шар больше голого (у неё — на 15 %)
    assert abs(masked - bare) < bare * .03, widths                 # чёрная маска — меха нет
