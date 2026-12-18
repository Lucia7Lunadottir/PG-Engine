"""Texture2D из кода: пиксели из файла читаются (y снизу вверх), картинка из кода ложится на объект."""
import os

from PyQt6.QtGui import QColor, QImage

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


@built
def test_pixels_from_a_file_painted_onto_the_pony(game, tmp_path):        # noqa: F811
    picture = QImage(2, 2, QImage.Format.Format_RGBA8888)
    picture.fill(QColor("#ff0000"))
    picture.setPixelColor(0, 1, QColor("#0000ff"))          # левый нижний: в Texture2D это (0, 0)
    os.makedirs(tmp_path / "Textures", exist_ok=True)
    picture.save(str(tmp_path / "Textures/dot.png"))
    if not game.script.exists():
        game.workspace.new_script(game.script.parent, "mover")
    text = scripts.script_text("Mover").replace("void Update(ref Transform transform, in Time time)", "void Update(ObjectLink self, in Time time)")
    text = text.replace("    public float Speed = 2f;", "    public float Speed = 2f;\n    static Texture2D painted;")
    game.script.write_text(text.replace(LINE,
        'if (painted != null) return; '
        'var file = Texture2D.Load(new TextureLink("Textures/dot.png")); '
        'painted = new Texture2D(8, 8); painted.Fill(file.GetPixel(0, 0)); painted.Apply(); '
        'self.MeshRenderer.SetTexture(painted);'))
    build(game)
    assert not errors(game), errors(game)
    wait(lambda: schema.is_project_component("Mover"), 20000)      # редактор узнаёт о новом компоненте чуть позже сборки
    game.doc.select("scene", [pony(game)])
    game.inspector.add_component("Mover")
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(1500)
    os.makedirs(SHOTS, exist_ok=True)
    view.image.save(f"{SHOTS}/texture2d.png")
    blue = _count(view.image, lambda c: c.blue() > 120 and c.red() < 60 and c.green() < 60)
    assert blue > 30, blue
    assert not errors(game), errors(game)
