"""Свет как в Unity HDRP: цвет по температуре и яркость в люксах при экспозиции EV100 (LightView.cs, core LightPhysics.cs)."""
from PyQt6.QtGui import QColor, QVector3D

from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                       # noqa: F401


def floor(real):
    ground, sun, post = (presets.make(real.doc, p) for p in ("cube", "light", "post"))
    ground["components"]["Transform"].update(Position=[0, -0.5, 0], Scale=[20, 1, 20])
    ground["components"]["MeshRenderer"]["Color"] = "#808080"          # серый: белый под солнцем упирается в белый, оттенка не видно
    sun["components"]["Transform"]["Rotation"] = [-60, 30, 0]
    real.doc.reset({"scene": {"g": ground, "l": sun, "p": post}})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(0, 0, 0), 8.0, 60.0, 0.0
    return camera


def middle(real, camera):
    image = shoot(real, camera, 4)
    return QColor(image.pixel(image.width() // 2, image.height() // 2))


def light(real, **values):
    for name, value in values.items():
        real.doc.patch("x", "scene", "l", ["components", "Light", name], value)


@built
def test_temperature_tints_the_light(real):                     # noqa: F811
    camera = floor(real)
    light(real, Appearance="Temperature", Temperature=2000.0, Color="#ffffff")        # фильтр белый, как в Unity
    warm = middle(real, camera)
    light(real, Temperature=12000.0)
    cold = middle(real, camera)
    assert warm.red() > warm.blue() + 40, warm.name()
    assert cold.blue() > cold.red() + 15, cold.name()
    light(real, Color="#00ff00")                                 # цвет — фильтр поверх температуры
    assert middle(real, camera).red() < cold.red() - 20


@built
def test_lux_follow_the_exposure(real):                         # noqa: F811
    camera = floor(real)
    usual = middle(real, camera).lightness()
    light(real, Units="Lux", Intensity=100000.0)
    day = middle(real, camera).lightness()
    assert abs(day - usual) < 8, (day, usual)                    # 100 000 лк при EV100 15 — наше обычное солнце
    real.doc.patch("x", "scene", "p", ["components", "PostProcessing", "PhysicalExposure"], 13.0)
    assert middle(real, camera).lightness() > day + 15           # экспозиция на две ступени ниже — светлее
    light(real, Units="Engine", Intensity=1.0)
    assert abs(middle(real, camera).lightness() - usual) < 3     # наши единицы от экспозиции не зависят
