"""RenderTexture: камера смотрит на красный куб, её картинка лежит на экране-пони."""
import os

from pg_editor.core import presets

from pg_editor.core import schema
from test_engine import built, wait
from test_play import game, play, pause, errors, scripts, LINE, pony, build   # noqa: F401

SHOTS = "/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/template_shots"


def _count(image, test):
    found = 0
    for y in range(0, image.height(), 2):
        for x in range(0, image.width(), 2):
            if test(image.pixelColor(x, y)):
                found += 1
    return found


def _object(win, name, position, color):
    made = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", made, ["name"], name)
    win.doc.patch("x", "scene", made, ["components", "Transform", "Position"], position)
    win.doc.patch("x", "scene", made, ["components", "MeshRenderer", "Color"], color)
    return made


@built
def test_a_camera_picture_shows_what_the_camera_sees(game):        # noqa: F811
    if not game.script.exists():
        game.workspace.new_script(game.script.parent, "mover")
    text = scripts.script_text("Mover").replace("void Update(ref Transform transform, in Time time)", "void Update(ObjectLink self, in Time time)")
    text = text.replace("    public float Speed = 2f;", "    public float Speed = 2f;\n    static RenderTexture screen;")
    game.script.write_text(text.replace(LINE,
        'if (screen != null) return; '
        'screen = new RenderTexture(128, 128) { Camera = ObjectLink.Find("Eye"), FieldOfView = 30 }; '
        'self.MeshRenderer.SetTexture(screen);'))
    build(game)
    assert not errors(game), errors(game)
    wait(lambda: schema.is_project_component("Mover"), 20000)      # редактор узнаёт о новом компоненте чуть позже сборки
    target = _object(game, "Target", [30, 1, 30], "#ff0000")
    game.doc.patch("x", "scene", target, ["components", "Transform", "Scale"], [3, 3, 3])
    eye = _object(game, "Eye", [30, 1, 34], "#000000")         # смотрит вперёд (−Z) — на цель
    game.doc.patch("x", "scene", eye, ["components", "Transform", "Scale"], [0.01, 0.01, 0.01])
    game.doc.select("scene", [pony(game)])
    game.inspector.add_component("Mover")
    game.doc.patch("x", "scene", pony(game), ["components", "MeshRenderer", "Color"], "#ffffff")
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(2000)
    os.makedirs(SHOTS, exist_ok=True)
    view.image.save(f"{SHOTS}/render_texture.png")
    red = _count(view.image, lambda c: c.red() > 150 and c.green() < 80 and c.blue() < 80)
    assert red > 20, red
    assert not errors(game), errors(game)
