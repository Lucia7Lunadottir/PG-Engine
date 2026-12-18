"""Тряпичная кукла: пони со скелетом и Ragdoll.Active падает в игре. Подробности — engine/tests/PG.Physics.Tests/RagdollTests.cs."""
import shutil

import pytest

from test_assets import blender
from test_engine import built                                    # noqa: F401
from test_play import errors, game, pause, play, wait            # noqa: F401
from test_retarget import models                                 # noqa: F401


def red_top(image):
    """Самая верхняя строка красной ноги пони."""
    rows = [y for y in range(0, image.height(), 2) for x in range(0, image.width(), 3)
            if (color := image.pixelColor(x, y)).red() > 70 and color.green() < color.red() / 2 and color.blue() < color.red() / 2]
    return min(rows) if rows else None


@blender
@built
@pytest.mark.parametrize("active", [True, False])
def test_pony_falls_as_a_ragdoll(game, tmp_path, models, active):     # noqa: F811
    win, doc = game, game.doc
    (tmp_path / "Models").mkdir(exist_ok=True)
    shutil.copy(models / "Pony.glb", tmp_path / "Models/Pony.glb")
    for item in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] == "Pony"]:
        doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pony.glb", win.viewport.camera.target)
    item = doc.selection["scene"][0]
    win.inspector.add_component("Ragdoll")
    doc.patch("x", "scene", item, ["components", "Ragdoll", "Active"], active)
    doc.patch("x", "scene", item, ["components", "Transform", "Scale"], [6, 6, 6])         # издалека камеры игры видно
    play(win)
    wait(lambda: red_top(win.game_view.image) is not None)
    standing = red_top(win.game_view.image)
    pause(3000)
    lying = red_top(win.game_view.image)
    assert not errors(win), errors(win)
    if active:
        assert lying is None or lying - standing > 15, (standing, lying)          # нога упала: верх ноги ниже
    else:
        assert lying is not None and abs(lying - standing) < 6, (standing, lying)
