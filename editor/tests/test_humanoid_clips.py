"""Humanoid-клипы Unity (мышцы вместо костей) играют на человеческой модели: её Sunset Shimmer и клипы Sweet Snacks Cafe."""
import shutil
from pathlib import Path

import pytest

from test_engine import built, wait                              # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401

CAFE = Path("/mnt/Main/Git Projects/Sweet-Snacks-Cafe/Sweet Snacks Cafe Game/Assets")
SUNSET = CAFE / "Models/Characters/Sunset Shimmer/V4/Base/Sunset Shimmer Base.vrm"
CLIPS = {"Idle": CAFE / "UMotionExamples/Exported Animations/Idle.anim", "Sitting": CAFE / "Animations/Humanoid/Sitting/Kid Sitting.anim",
         "Walk": CAFE / "UMotionExamples/Exported Animations/WalkRM.anim"}
needs = pytest.mark.skipif(not SUNSET.exists() or not all(path.exists() for path in CLIPS.values()), reason="нет Sweet Snacks Cafe")


@needs
@built
@pytest.mark.parametrize("clip", list(CLIPS))
def test_humanoid_clip_on_sunset(game, tmp_path, clip):         # noqa: F811
    win = game
    shutil.copy(SUNSET, tmp_path / "Models/Sunset.glb")
    (tmp_path / "Animations").mkdir(exist_ok=True)
    shutil.copy(CLIPS[clip], tmp_path / f"Animations/{clip}.anim")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Sunset.glb", win.viewport.camera.target)
    item = win.doc.selection["scene"][0]
    # ближе к камере игры, на линии её взгляда: модель поставлена туда, куда она смотрит
    camera = next(entity for entity in win.doc.data["scene"].values() if "Camera" in entity["components"])["components"]["Transform"]["Position"]
    place = win.doc.data["scene"][item]["components"]["Transform"]["Position"]
    near = [p + (c - p) * .72 for p, c in zip(place, camera)]
    near[1] = place[1]
    win.doc.patch("x", "scene", item, ["components", "Transform", "Position"], near)
    win.doc.patch("x", "scene", item, ["components", "Transform", "Rotation"], [0.0, 270.0, 0.0])
    win.inspector.add_component("Animator")
    win.doc.patch("x", "scene", item, ["components", "Animator", "Idle"], f"Animations/{clip}.anim")
    play(win)
    wait(lambda: win.game_view.image is not None, 60000)
    pause(2500)
    assert win.game_view.image is not None and not errors(win), errors(win)
    assert not any("Humanoid" in text or "no bone curves" in text for _level, text in win.lines)
