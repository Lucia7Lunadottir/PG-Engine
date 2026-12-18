"""Decal: картинка ложится сверху вниз на землю и неподвижные предметы под коробкой объекта."""
import os

import pytest

from pg_editor.core import presets
from test_engine import built, wait
from test_lines import SHOTS, _colored, _red
from test_play import game, play, pause, errors, pony   # noqa: F401


@built
@pytest.mark.parametrize("with_decal", [True, False])
def test_decal_lies_on_the_ground_under_it(game, with_decal):        # noqa: F811
    doc = game.doc
    where = doc.data["scene"][pony(game)]["components"]["Transform"]["Position"]
    floor = presets.create(doc, "cube")
    doc.patch("x", "scene", floor, ["components", "Transform", "Position"], [where[0] + 2, where[1] - 0.05, where[2] + 2])
    doc.patch("x", "scene", floor, ["components", "Transform", "Scale"], [8, 0.1, 8])
    doc.patch("x", "scene", floor, ["components", "MeshRenderer", "Color"], "#808080")
    if with_decal:
        decal = presets.create(doc, "empty")
        doc.patch("x", "scene", decal, ["components", "Transform", "Position"], [where[0] + 2, where[1] + 0.5, where[2] + 2])
        game.inspector.add_component("Decal")
        doc.patch("x", "scene", decal, ["components", "Decal", "Color"], "#ff0000")
        doc.patch("x", "scene", decal, ["components", "Decal", "Size"], [3, 2, 3])
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(1500)
    os.makedirs(SHOTS, exist_ok=True)
    view.image.save(f"{SHOTS}/decal-{with_decal}.png")
    print("LINES", [text for _level, text in game.lines if "DECAL" in text or "rror" in text][:12])
    red = _colored(view.image, _red)
    assert (red > 40) if with_decal else (red == 0), red
    assert not errors(game), errors(game)
