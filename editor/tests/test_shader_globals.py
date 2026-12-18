"""Shader.SetGlobalColor: общее число меняет цвет у материала, в чьём шейдере есть значение с этим именем."""
import json
import os

from pg_editor.core import schema
from test_engine import built, wait
from test_play import game, play, pause, errors, scripts, LINE, pony, build   # noqa: F401

SHOTS = "/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/template_shots"

RED = """Properties
{
    Color Paint = #ff0000;
}

Options { Style = Unlit; }

Surface
{
    Color = Paint;
}
"""


def _count(image, test):
    found = 0
    for y in range(0, image.height(), 2):
        for x in range(0, image.width(), 2):
            if test(image.pixelColor(x, y)):
                found += 1
    return found


@built
def test_a_global_colour_paints_every_material_with_that_value(game, tmp_path):        # noqa: F811
    (tmp_path / "S.pgsl").write_text(RED)
    (tmp_path / "S.pgmat").write_text(json.dumps({"Shader": "S.pgsl", "Values": {}}))
    if not game.script.exists():
        game.workspace.new_script(game.script.parent, "mover")
    game.script.write_text(scripts.script_text("Mover").replace(LINE, 'Shader.SetGlobalColor("Paint", Color.green);'))
    build(game)
    assert not errors(game), errors(game)
    wait(lambda: schema.is_project_component("Mover"), 20000)
    game.doc.select("scene", [pony(game)])
    game.inspector.add_component("Mover")
    game.doc.patch("x", "scene", pony(game), ["components", "MeshRenderer", "Material"], "S.pgmat")
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(1500)
    os.makedirs(SHOTS, exist_ok=True)
    view.image.save(f"{SHOTS}/shader_globals.png")
    green = _count(view.image, lambda c: c.green() > 180 and c.red() < 80 and c.blue() < 80)
    red = _count(view.image, lambda c: c.red() > 180 and c.green() < 80 and c.blue() < 80)
    assert green > 20 and red < 5, (green, red)
    assert not errors(game), errors(game)
