"""LineRenderer (точки из кода) и TrailRenderer (след сам) видны в идущей игре."""
import os

from pg_editor.core import schema
from test_engine import built, wait
from test_play import game, play, pause, errors, scripts, LINE, pony, build   # noqa: F401

SHOTS = "/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/template_shots"


def _colored(image, test):
    found = 0
    for y in range(0, image.height(), 2):
        for x in range(0, image.width(), 2):
            if test(image.pixelColor(x, y)):
                found += 1
    return found


def _red(color):
    return color.red() > 180 and color.green() < 90 and color.blue() < 90


def _cyan(color):
    return color.green() > 180 and color.blue() > 180 and color.red() < 120


def _mover(win, update):
    if not win.script.exists():
        win.workspace.new_script(win.script.parent, "mover")
    text = scripts.script_text("Mover")
    text = text.replace("void Update(ref Transform transform, in Time time)", "void Update(ObjectLink self, ref Transform transform, in Time time)")
    win.script.write_text(text.replace(LINE, update))


def _add(win, component, **values):
    win.doc.select("scene", [pony(win)])
    win.inspector.add_component(component)
    for name, value in values.items():
        win.doc.patch("x", "scene", pony(win), ["components", component, name], value)


@built
def test_line_from_code_and_trail_behind_a_moving_pony(game):        # noqa: F811
    _mover(game, "transform.Position.X = MathF.Sin(time.Total * 3) * 2; "
                 "Lines.Set(self, [transform.Position, transform.Position + new Vector3(0, 3, 0), transform.Position + new Vector3(2, 3, 0)]);")
    build(game)
    assert not errors(game), errors(game)
    wait(lambda: schema.is_project_component("Mover"), 20000)      # редактор узнаёт о новом компоненте чуть позже сборки
    _add(game, "Mover")
    _add(game, "LineRenderer", StartColor="#ff0000", EndColor="#ff0000", StartWidth=0.15, EndWidth=0.15)
    _add(game, "TrailRenderer", StartColor="#00ffff", EndColor="#00ffff", StartOpacity=1.0, EndOpacity=1.0, StartWidth=0.4, EndWidth=0.4, Blend="Alpha", Time=0.8)
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(2000)
    os.makedirs(SHOTS, exist_ok=True)
    view.image.save(f"{SHOTS}/lines.png")
    assert _colored(view.image, _red) > 40
    assert _colored(view.image, _cyan) > 40
    assert not errors(game), errors(game)
