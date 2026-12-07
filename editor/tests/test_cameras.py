"""Виртуальные камеры в редакторе."""
import pytest

from helpers import pony
from pg_editor.core import migrations, presets, scene_ops
from pg_editor.core.sections import SECTIONS
from test_engine import built
from test_play import errors, game, pause, play                  # noqa: F401


def shown(win):
    return {field.name for form, editor, field, _path in win.inspector.rows if form.isRowVisible(editor)}


def test_only_fields_of_chosen_mode_are_shown(win):
    camera = presets.create(win.doc, "vcam")
    assert {"Offset", "Binding", "DeadZoneX"} <= shown(win) and not {"Radius", "ShoulderOffset", "Spline"} & shown(win)
    win.doc.patch("x", "scene", camera, ["components", "VirtualCamera", "PositionControl"], "OrbitalFollow")
    assert "Radius" in shown(win) and "Offset" not in shown(win) and "TopHeight" not in shown(win)
    win.doc.patch("x", "scene", camera, ["components", "VirtualCamera", "OrbitStyle"], "ThreeRing")
    assert "TopHeight" in shown(win) and "Radius" not in shown(win)


def test_old_scene_keeps_its_camera(win):
    """Камера, какой она была до Cinemachine: у неё в сцене именно такие значения."""
    old = {"Priority": 10, "Follow": "x", "LookAt": "", "Offset": [0, 3, 6], "TurnWithTarget": True, "LookHeight": .7, "Damping": .4, "FieldOfView": 60, "BlendTime": 1, "Shake": 2}
    item = {**win.doc.copy("scene", presets.create(win.doc, "vcam"))}
    item["components"]["VirtualCamera"] = old
    SECTIONS["scene"].repair(items := {"a": item})
    new = items["a"]["components"]["VirtualCamera"]
    assert new["Binding"] == "LockToTargetNoRoll" and new["PositionDamping"] == [.4, .4, .4] and new["LookOffset"] == [0, .7, 0]
    assert new["Noise"] == "Shake" and new["NoiseAmplitude"] == 2 and "Shake" not in new and "Position" not in new
    assert migrations.upgrade("VirtualCamera", new) == new


def test_mouse_belongs_to_looking_cameras(win):
    assert not scene_ops.has_hero(win.doc)
    presets.create(win.doc, "vcam")
    assert not scene_ops.has_hero(win.doc)
    presets.create(win.doc, "vcam_orbit")
    assert scene_ops.has_hero(win.doc)


@built
@pytest.mark.parametrize("preset", ["vcam", "vcam_orbit", "vcam_third"])
def test_every_ready_camera_plays(game, preset):                 # noqa: F811
    camera = presets.create(game.doc, preset)
    game.doc.patch("x", "scene", camera, ["components", "VirtualCamera", "Follow"], pony(game))
    play(game)
    pause(800)
    assert game.play.playing and not errors(game), errors(game)
