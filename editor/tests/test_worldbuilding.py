"""Worldbuilding: правила раскраски земли по высоте и склону (engine/src/PG.Core/Terrains/PaintRules.cs)."""
import numpy as np
from PyQt6.QtGui import QColor, QVector3D

from pg_editor.core import presets, terrain as tr
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                       # noqa: F401


def green(image):
    """Доля травы: зелёный заметно ярче красного и синего."""
    found = [QColor(image.pixel(x, y)) for x in range(0, image.width(), 4) for y in range(0, image.height(), 4)]
    return sum(1 for c in found if c.green() > c.red() + 12 and c.green() > c.blue() + 12) / len(found)


def hill(side=129):
    """Левая половина — ровная, правая — склон 45°."""
    step = 100 / (side - 1)
    row = np.array([0.0 if x < side // 2 else (x - side // 2) * step for x in range(side)])
    return np.broadcast_to(row, (side, side))


@built
def test_steep_ground_turns_to_rock(real):                       # noqa: F811
    land, sky, sun = (presets.make(real.doc, p) for p in ("terrain", "sky", "light"))
    land["components"]["Terrain"]["Heights"] = tr.encoded(hill())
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
