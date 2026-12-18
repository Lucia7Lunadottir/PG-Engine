"""Виртуальные камеры в редакторе."""
import pytest

from helpers import pony, shown_fields
from pg_editor.core import migrations, presets, scene_ops
from pg_editor.core.sections import SECTIONS
from test_engine import built
from test_play import errors, game, pause, play                  # noqa: F401


def shown(win):
    return shown_fields(win)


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
@pytest.mark.parametrize("preset", ["vcam", "vcam_orbit", "vcam_third", "clear_shot", "state_cameras", "camera_sequence"])
def test_every_ready_camera_plays(game, preset):                 # noqa: F811
    camera = presets.create(game.doc, preset)
    cameras = [entity_id for entity_id, entity in game.doc.data["scene"].items() if "VirtualCamera" in entity["components"]]
    assert cameras and (camera in cameras or all(game.doc.data["scene"][listed_camera]["parent"] == camera for listed_camera in cameras))
    for camera_id in cameras:
        game.doc.patch("x", "scene", camera_id, ["components", "VirtualCamera", "Follow"], pony(game))
    play(game)
    pause(800)
    assert game.play.playing and not errors(game), errors(game)


def test_rail_is_made_with_points_and_drawn(win):
    from PyQt6.QtGui import QVector3D
    from pg_editor.scene import rails
    rail = presets.create(win.doc, "vcam_rail")
    points = rails.points_of(win.doc, rail)
    assert len(points) == 4 and [entity["name"] for _i, entity in win.doc.ordered("scene") if entity["parent"] == rail] == [f"Point {step}" for step in range(1, 5)]
    line = rails.curve(points)
    assert line[0] == points[0] and line[-1] == points[-1] and all(min((point - curve_point).length() for curve_point in line) < 1e-3 for point in points)
    win.doc.patch("x", "scene", rail, ["components", "CameraPath", "Closed"], True)
    assert rails.points_of(win.doc, rail)[-1] == points[0] and rails.curve([QVector3D()]) == [QVector3D()]
    win.viewport.grab()
    win.doc.undo.undo()
    win.doc.undo.undo()                                          # рельсы с точками — одна отмена
    assert rail not in win.doc.data["scene"] and not any(entity["parent"] == rail for entity in win.doc.data["scene"].values())


WATCH = """
public partial struct Watch : IComponent
{
    int frames;

    void Update(ObjectLink self)
    {
        frames++;
        if (frames % 20 == 0) Console.WriteLine($"CAM {MainCamera.Position.X:0}");
    }
}
"""


@built
@pytest.mark.parametrize("directed", [True, False])
def test_camera_track_in_timeline_takes_over(game, tmp_path, directed):       # noqa: F811
    """Дорожка «Камера»: пока идёт клип, снимает её камера, хоть у неё и меньше важность."""
    import json
    from test_engine import wait
    doc = game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Watch.cs").write_text(WATCH)
    game.play.build()
    wait(lambda: not game.play.building, 60000)
    cameras = {}
    for name, x, priority in (("low", -20, 1), ("high", 20, 50)):
        camera = presets.create(doc, "vcam")
        doc.patch("x", "scene", camera, ["components", "Transform", "Position"], [x, 3, 8])
        for field, value in (("PositionControl", "None"), ("RotationControl", "None"), ("Priority", priority), ("BlendStyle", "Cut")):
            doc.patch("x", "scene", camera, ["components", "VirtualCamera", field], value)
        cameras[name] = camera
    holder = presets.create(doc, "empty")
    game.inspector.add_component("Watch")
    game.inspector.add_component("Director")
    (tmp_path / "Shot.pgtimeline").write_text(json.dumps({"format": 1, "length": 30, "tracks": [
        {"id": "shot", "type": "Camera", "target": cameras["low"], "clips": [{"start": 0, "length": 30}]}]}))
    doc.patch("x", "scene", holder, ["components", "Director", "Timeline"], "Shot.pgtimeline" if directed else "")
    play(game)
    wait(lambda: sum(text.startswith("CAM ") for _level, text in game.lines) >= 3, 30000)
    seen = [text for _level, text in game.lines if text.startswith("CAM ")]
    assert seen[-1] == ("CAM -20" if directed else "CAM 20"), seen
    assert not errors(game), errors(game)


def reds(image):
    """Доля красных точек кадра."""
    points = [image.pixelColor(x, y) for x in range(0, image.width(), 8) for y in range(0, image.height(), 8)]
    return sum(color.red() > 150 and color.green() < 80 and color.blue() < 80 for color in points) / max(1, len(points))


@built
@pytest.mark.parametrize("board", [True, False])
def test_storyboard_lays_its_picture_over_the_live_camera(game, tmp_path, board):    # noqa: F811
    """Раскадровка: красная картинка поверх кадра живой камеры, без неё кадр — обычный."""
    from PyQt6.QtGui import QColor, QImage
    from test_engine import wait
    picture = QImage(64, 36, QImage.Format.Format_RGB32)
    picture.fill(QColor("#ff0000"))
    picture.save(str(tmp_path / "Board.png"))
    camera = presets.create(game.doc, "vcam")
    game.doc.patch("x", "scene", camera, ["components", "VirtualCamera", "Priority"], 50)
    if board:
        game.doc.select("scene", [camera])
        game.inspector.add_component("Storyboard")
        for field, value in (("Image", "Board.png"), ("Alpha", 1.0), ("SplitView", 0.0)):
            game.doc.patch("x", "scene", camera, ["components", "Storyboard", field], value)
    play(game)
    wait(lambda: game.game_view.image is not None, 20000)
    pause(800)
    share = reds(game.game_view.image)
    assert not errors(game), errors(game)
    assert (.3 < share < .7) if board else share < .05, share        # шторка 0: красное только на левой половине
