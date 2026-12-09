"""Лучи (God Rays) как в Unity HDRP: туман, освещённый светом с тенями (MaterialSurfacePixelStageCompositor, FogDome)."""
import numpy as np
from PyQt6.QtGui import QVector3D

from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                       # noqa: F401


def gray(image):
    """Яркость точек картинки массивом."""
    image = image.convertToFormat(image.Format.Format_Grayscale8)
    return np.frombuffer(image.constBits().asstring(image.sizeInBytes()), np.uint8).reshape(image.height(), image.bytesPerLine())[:, :image.width()].astype(float)


def colonnade(real):
    """Пол, ряд столбов и солнце сбоку: между столбами в тумане должны быть полосы света."""
    floor, sky, sun, fog = (presets.make(real.doc, p) for p in ("cube", "sky", "light", "fog"))
    floor["components"]["Transform"].update(Position=[0, -0.5, 0], Scale=[60, 1, 60])
    sun["components"]["Transform"].update(Rotation=[-25, 90, 0])
    fog["components"]["VolumetricFog"].update(Density=0.04)
    scene = {"f": floor, "s": sky, "l": sun, "g": fog}
    for n in range(7):
        p = presets.make(real.doc, "cube")
        p["components"]["Transform"].update(Position=[4, 6, -15 + n * 5], Scale=[0.6, 12, 3.5])
        scene[f"p{n}"] = p
    real.doc.reset({"scene": scene})


def rays(real, on):
    real.doc.patch("x", "scene", "g", ["components", "VolumetricFog", "LightRays"], on)


@built
def test_shafts_between_pillars(real):                           # noqa: F811
    colonnade(real)
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(-6, 5, 2), 14.0, -12.0, -110.0
    rays(real, False)
    plain = gray(shoot(real, camera, 6))
    rays(real, True)
    lit = gray(shoot(real, camera, 6))
    assert lit.mean() > plain.mean() + 5                         # туман светится от солнца
    row = lit[lit.shape[0] // 3]                                 # воздух на уровне столбов: светлые полосы и тени между ними
    assert row.max() - row.min() > 25, (row.min(), row.max())


@built
def test_sky_glows_toward_the_sun_and_switches_off(real):        # noqa: F811
    colonnade(real)
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(-10, 4, 0), 26.0, 10.0, -90.0
    rays(real, False)
    plain = gray(shoot(real, camera, 6))
    rays(real, True)
    glow = gray(shoot(real, camera, 6))
    top = slice(0, plain.shape[0] // 6)                          # только небо: купол FogDome
    assert glow[top].mean() > plain[top].mean() + 15
    real.send(type="settings", settings={"Quality": {"FogRays": "Off"}})
    off = gray(shoot(real, camera, 6))
    real.send(type="settings", settings={"Quality": {}})
    assert abs(off.mean() - plain.mean()) < 2                    # «Лучи в тумане: Off» в настройках — как без лучей
