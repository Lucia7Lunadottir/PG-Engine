"""Частицы: компонент ParticleSystem."""
import pytest
from PyQt6.QtCore import QPointF

from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_assets import png
from test_engine import built, is_red, real, shoot               # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401

RED = {"Rate": 3000, "Lifetime": 3, "Shape": "Sphere", "Radius": 1.5, "Speed": 0, "StartSize": .6, "EndSize": .6, "StartColor": "#ff0000", "EndColor": "#ff0000", "EndOpacity": 1}


def scene(engine, folder, **values):
    item = presets.make(engine.doc, "particles")
    item["components"]["ParticleSystem"].update(RED | values)
    engine.project = str(folder)
    engine.doc.reset({"scene": {"p": item}})


def reds(image):
    return sum(is_red(image, QPointF(x, y)) for x in range(0, image.width(), 4) for y in range(0, image.height(), 4))


@built
@pytest.mark.parametrize("blend", ["Additive", "Transparent"])
@pytest.mark.parametrize("shape", ["Cone", "Sphere", "Box"])
def test_seen_and_gone(real, tmp_path, blend, shape):            # noqa: F811
    scene(real, tmp_path, Blend=blend, Shape=shape)
    shoot(real, OrbitCamera())
    pause(700)
    assert reds(shoot(real, OrbitCamera(), 12)) > 40
    real.doc.edit("x", "scene", {"p": None})
    assert reds(shoot(real, OrbitCamera(), 3)) == 0


@built
def test_burst_ends(real, tmp_path):                             # noqa: F811
    scene(real, tmp_path, Emission="Burst", Count=2000, Loop=False, Lifetime=1.5, LifetimeSpread=0)
    shoot(real, OrbitCamera())
    seen = max(reds(shoot(real, OrbitCamera(), 1)) for _ in range(12) if pause(100) is None)
    for _ in range(25):
        pause(100)
        image = shoot(real, OrbitCamera(), 1)
    assert seen > 40 and reds(image) == 0


@built
def test_odd_values_are_harmless(real, tmp_path):                # noqa: F811
    png(tmp_path / "a.png", (255, 255, 255))
    for values in ({"Rate": 1e9, "Lifetime": 1e9}, {"Rate": 0}, {"Rate": -5, "Lifetime": -1}, {"Emission": "Burst", "Count": 0, "Duration": 0}, {"Texture": "a.png"}, {"Texture": "no.png", "Shape": "?", "Speed": "x"}):
        scene(real, tmp_path, **values)
        assert not shoot(real, OrbitCamera(), 2).isNull()


@built
def test_follow_a_moving_source_in_game(game):                   # noqa: F811
    win = game
    item = presets.create(win.doc, "particles")
    win.doc.patch("x", "scene", item, ["components", "ParticleSystem"], {**win.doc.data["scene"][item]["components"]["ParticleSystem"], **RED})
    play(win)
    pause(1500)
    assert reds(win.game_view.image) > 20 and not errors(win), errors(win)
