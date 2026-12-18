"""Навигация: от объекта в сцене до погони в игре. Подробности — engine/tests/PG.Navigation.Tests."""
from PyQt6.QtGui import QColor

from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, scene, shoot, wait          # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401
from test_tools import place


@built
def test_walker_goes_around_wall_to_the_hero(game, tmp_path):    # noqa: F811
    win, doc = game, game.doc
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] == "Pony"]:
        doc.edit("x", "scene", {pony_id: None})
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Tell8.cs").write_text("""public partial struct Tell8 : IComponent { float side; int n; void Update(in Transform t, in NavAgent a) {
        side = MathF.Max(side, MathF.Abs(t.Position.X)); if (a.Arrived && a.IsOnNavMesh && t.Position.Z < 0 && n++ == 0) Console.WriteLine($"DONE {side > 1.9f}"); } }""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    target = place(win, "sphere", 0, .5, -3)
    wall = place(win, "cube", 0, 1, 0)
    doc.patch("x", "scene", wall, ["components", "Transform", "Scale"], [3.0, 2.0, .5])
    walker = place(win, "walker", 0, .5, 3)
    doc.select("scene", [walker])
    win.inspector.add_component("Tell8")
    for field, value in (("Follow", target), ("StoppingDistance", 1.5)):
        doc.patch("x", "scene", walker, ["components", "NavAgent", field], value)
    play(win)
    wait(lambda: any("DONE" in x for _l, x in win.lines), 25000)
    assert any("DONE True" in x for _l, x in win.lines) and not errors(win), errors(win)


@built
def test_walkable_places_are_blue_in_scene(real):                # noqa: F811
    def blue(on):
        data = scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("plane", [0] * 3, [0] * 3, [1] * 3), ("nav_mesh", [0] * 3, [0] * 3, [1] * 3))
        data["scene"]["1"]["components"]["MeshRenderer"]["Color"] = "#808080"
        data["scene"]["2"]["components"]["NavMesh"]["ShowInScene"] = on
        real.doc.reset(data)
        for _ in range(25):
            image = shoot(real, camera, 1)
            pause(80)
        color = QColor(image.pixel(200, 170))
        return color.blue() - color.red()

    camera = OrbitCamera()
    camera.pitch = 60.0
    off, on, again = blue(False), blue(True), blue(False)
    assert on > off + 25 and abs(again - off) < 8, (off, on, again)


def test_presets_exist(win):
    assert "NavAgent" in win.doc.data["scene"][presets.create(win.doc, "walker")]["components"]
