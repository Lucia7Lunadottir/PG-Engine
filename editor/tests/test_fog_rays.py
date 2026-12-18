"""Туман и лучи (God Rays): туман, освещённый светом с тенями (MaterialSurfacePixelStageCompositor, FogDome)."""
import json

import numpy
from PyQt6.QtGui import QColor, QImage, QVector3D

from pg_editor.core import presets, schema
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                       # noqa: F401


def gray(image):
    """Яркость точек картинки массивом."""
    image = image.convertToFormat(image.Format.Format_Grayscale8)
    return numpy.frombuffer(image.constBits().asstring(image.sizeInBytes()), numpy.uint8).reshape(image.height(), image.bytesPerLine())[:, :image.width()].astype(float)


def colonnade(real):
    """Пол, ряд столбов и солнце сбоку: между столбами в тумане должны быть полосы света."""
    floor, sky, sun, fog = (presets.make(real.doc, preset) for preset in ("cube", "sky", "light", "fog"))
    floor["components"]["Transform"].update(Position=[0, -0.5, 0], Scale=[60, 1, 60])
    sun["components"]["Transform"].update(Rotation=[-25, 90, 0])
    fog["components"]["VolumetricFog"].update(Density=0.04)
    scene = {"f": floor, "s": sky, "l": sun, "g": fog}
    for step in range(7):
        entity_id = presets.make(real.doc, "cube")
        entity_id["components"]["Transform"].update(Position=[4, 6, -15 + step * 5], Scale=[0.6, 12, 3.5])
        scene[f"p{step}"] = entity_id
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


@built
def test_leaves_drown_in_fog_like_everything_else(real, tmp_path):      # noqa: F811
    """Её 11.12: «туман фальшивый, я вижу лес сквозь туман». Туману доставалась прозрачность картинки листа, и лист темнел."""
    leaf = QImage(8, 8, QImage.Format.Format_ARGB32)
    leaf.fill(QColor(20, 60, 20, 150))
    leaf.save(str(tmp_path / "Leaf.png"))
    (tmp_path / "Leaf.pgmat").write_text(json.dumps({**schema.defaults(schema.MATERIAL), "Texture": "Leaf.png", "Blend": "Cutout", "Cutoff": .3}))
    wall, sky, sun, fog = (presets.make(real.doc, preset) for preset in ("cube", "sky", "light", "fog"))
    wall["components"]["Transform"].update(Position=[0, 0, -60], Scale=[30, 30, 1])
    wall["components"]["MeshRenderer"].update(Material="Leaf.pgmat")
    real.project = str(tmp_path)
    camera = OrbitCamera()
    camera.look_from("front")
    shots = []
    for density in (0, .15):
        fog["components"]["VolumetricFog"].update(Density=density, Start=0, LightRays=False, CoverSky=True)
        real.doc.reset({"scene": {"w": wall, "s": sky, "l": sun, "g": fog}})
        real.refresh_files()
        picture = gray(shoot(real, camera, 6))
        shots.append(abs(picture[150, 200] - picture[10, 10]))            # лист посередине и небо в углу
    assert shots[0] > 30 and shots[1] < 6, shots
