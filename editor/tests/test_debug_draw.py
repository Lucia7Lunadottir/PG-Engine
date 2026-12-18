"""Debug.DrawLine и Gizmos из кода игры: видны в окне игры, кнопка гизмо в его углу их прячет."""
import pytest
from test_engine import built, real, wait   # noqa: F401
from test_play import game, play, pause, errors, write, build, give_mover, scripts, LINE   # noqa: F401

SHOTS = "/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/template_shots"


def _magenta(image):
    """Сколько ярко-лиловых точек: так нарисованы подсказки в тесте, больше в сцене такого цвета нет."""
    found = 0
    for y in range(0, image.height(), 2):
        for x in range(0, image.width(), 2):
            color = image.pixelColor(x, y)
            if color.red() > 200 and color.blue() > 200 and color.green() < 90:
                found += 1
    return found


@built
def test_debug_lines_and_gizmos_show_in_game_and_hide_with_the_button(game):        # noqa: F811
    write(game, "Debug.DrawLine(transform.Position, transform.Position + new Vector3(0, 3, 0), Color.magenta); "
                "Gizmos.color = Color.magenta; Gizmos.onTop = true; Gizmos.DrawWireSphere(transform.Position, 1.5f);")
    build(game)
    assert not errors(game), errors(game)
    give_mover(game)
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(1500)
    import os
    os.makedirs(SHOTS, exist_ok=True)
    view.image.save(f"{SHOTS}/debug-on.png")
    shown = _magenta(view.image)
    assert shown > 40, shown
    view.gizmos.setChecked(False)
    pause(1000)
    view.image.save(f"{SHOTS}/debug-off.png")
    assert _magenta(view.image) < shown / 10
    view.gizmos.setChecked(True)
    assert not errors(game), errors(game)


@built
def test_on_draw_gizmos_shows_while_playing(game):        # noqa: F811
    from pg_editor.core import schema
    text = scripts.script_text("Mover").replace(LINE, "")
    text = text.replace("    void Update(ref Transform transform, in Time time)",
                        "    void OnDrawGizmos(in Transform transform)\n    {\n        Gizmos.color = Color.magenta;\n        Gizmos.onTop = true;\n"
                        "        Gizmos.DrawWireSphere(transform.Position, 1.5f);\n    }\n\n    void Update(ref Transform transform, in Time time)")
    if not game.script.exists():
        game.workspace.new_script(game.script.parent, "mover")
    game.script.write_text(text)
    build(game)
    assert not errors(game), errors(game)
    wait(lambda: schema.is_project_component("Mover"), 20000)
    give_mover(game)
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None and _magenta(view.image) > 40, 20000)
    assert not errors(game), errors(game)


@built
@pytest.mark.parametrize("method", ["OnDrawGizmos", "OnDrawGizmosSelected"])
def test_gizmos_from_code_show_in_scene_without_play(game, real, method):        # noqa: F811
    """«Сцена» без «Играть» берёт собранный код игры: OnDrawGizmos видны всегда, OnDrawGizmosSelected — у выделенного."""
    from pg_editor.scene.camera import OrbitCamera
    from test_engine import scene, shoot
    text = scripts.script_text("Mover").replace(LINE, "")
    text = text.replace("    void Update(ref Transform transform, in Time time)",
                        f"    void {method}(in Transform transform)\n    {{\n        Gizmos.color = Color.magenta;\n        Gizmos.onTop = true;\n"
                        "        Gizmos.DrawWireSphere(transform.Position, 1.5f);\n    }\n\n    void Update(ref Transform transform, in Time time)")
    if not game.script.exists():
        game.workspace.new_script(game.script.parent, "mover")
    game.script.write_text(text)
    build(game)
    assert not errors(game), errors(game)
    data = scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 0, 0], [0] * 3, [.2] * 3))
    data["scene"]["1"]["components"]["Mover"] = {}
    real.doc.reset(data)
    real.open_project(game.workspace.project)            # в скриптах есть OnDrawGizmos: «Сцена» перезапускается с кодом игры
    assert real.arguments[0] == "--code", real.arguments
    wait(lambda: real.alive, 40000)
    camera = OrbitCamera()
    before = _magenta(shoot(real, camera, frames=8))
    real.doc.select("scene", ["1"])
    after = _magenta(shoot(real, camera, frames=4))
    if method == "OnDrawGizmos":
        assert before > 40 and after > 40, (before, after)
    else:
        assert before < 5 < 40 < after, (before, after)
