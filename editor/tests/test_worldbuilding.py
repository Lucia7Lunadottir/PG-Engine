"""Worldbuilding: правила раскраски земли по высоте и склону (engine/src/PG.Core/Terrains/PaintRules.cs)."""
import numpy as np
from PyQt6.QtGui import QColor, QVector3D

from pg_editor.core import presets, terrain as tr
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                       # noqa: F401
from test_play import errors, game, play                          # noqa: F401
from test_resident import red_box
from test_engine import wait


def green(image):
    """Доля травы: зелёный заметно ярче красного и синего."""
    found = [QColor(image.pixel(x, y)) for x in range(0, image.width(), 4) for y in range(0, image.height(), 4)]
    return sum(1 for c in found if c.green() > c.red() + 12 and c.green() > c.blue() + 12) / len(found)


def hill(side=129):
    """Левая половина — ровная, правая — склон 45°."""
    step = 100 / (side - 1)
    row = np.array([0.0 if x < side // 2 else (x - side // 2) * step for x in range(side)])
    return np.broadcast_to(row, (side, side))


@built
def test_steep_ground_turns_to_rock(real):                       # noqa: F811
    land, sky, sun = (presets.make(real.doc, p) for p in ("terrain", "sky", "light"))
    land["components"]["Terrain"]["Heights"] = tr.encoded(hill())
    real.doc.reset({"scene": {"t": land, "s": sky, "l": sun}})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(0, 20, 0), 160.0, 89.0, 0.0
    plain = green(shoot(real, camera, 6))
    assert plain > .1                                            # правил нет — вся земля травяная
    real.doc.patch("x", "scene", "t", ["components", "Terrain", "Rules"], [{"Layer": 3, "MinSlope": 30, "MaxSlope": 90, "Blend": 3, "Noise": 0, "Strength": 1}])
    ruled = green(shoot(real, camera, 6))
    assert ruled < plain * .7, (plain, ruled)                    # склон стал камнем, ровное осталось травой
    assert ruled > plain * .2
    real.doc.patch("x", "scene", "t", ["components", "Terrain", "Rules"], [])
    assert abs(green(shoot(real, camera, 6)) - plain) < .02      # краска под правилом не испорчена


def reds(image):
    found = [QColor(image.pixel(x, y)) for x in range(0, image.width(), 3) for y in range(0, image.height(), 3)]
    return sum(1 for c in found if c.red() > 150 and c.green() < 90 and c.blue() < 90)


@built
def test_scatter_grows_by_rules_and_follows_the_ground(real, tmp_path):    # noqa: F811
    red_box(tmp_path / "Box.gltf")
    real.open_project(tmp_path)
    land, sky, sun, scatter = (presets.make(real.doc, p) for p in ("terrain", "sky", "light", "scatter"))
    land["components"]["Terrain"]["Heights"] = tr.encoded(hill())
    scatter["components"]["Scatter"].update(Model="Box.gltf", Area=[100, 100], Density=8, Spacing=2, MaxSlope=20)
    real.doc.reset({"scene": {"t": land, "s": sky, "l": sun}})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(0, 20, 0), 160.0, 89.0, 0.0
    assert reds(shoot(real, camera, 6)) == 0
    real.doc.edit("x", "scene", {"c": scatter})
    image = shoot(real, camera, 6)
    half = image.width() // 2
    left, right = reds(image.copy(0, 0, half, image.height())), reds(image.copy(half, 0, half, image.height()))
    assert left > 20 and right < left * .1, (left, right)       # на ровном есть, на крутом нет
    real.doc.patch("x", "scene", "c", ["components", "Scatter", "MaxSlope"], 90)
    image = shoot(real, camera, 6)
    assert reds(image.copy(half, 0, half, image.height())) > left * .5      # правило сменили — рассыпка следом


SCATTER_SCRIPT = """
public partial struct Picker : IComponent
{
    int n;

    void Update()
    {
        n++;
        if (n != 60) return;
        bool found = Trees.Nearest(Vector3.Zero, 30, out var t);
        bool hit = Physics.Raycast(new Vector3(t.Place.X, 10, t.Place.Z), -Vector3.UnitY, out var top);
        Console.WriteLine($"FOUND {found} {hit} {top.Point.Y:0.0} {Trees.Remove(t.Place, .05f)} {Trees.Nearest(t.Place, .05f, out _)}");
    }
}
"""


@built
def test_scatter_has_trunks_in_game(game, tmp_path):            # noqa: F811
    """Рассыпка в игре — как лес: стволы твёрдые, код находит и рубит."""
    win, doc = game, game.doc
    red_box(tmp_path / "Models/Box.gltf")
    for i in [i for i, e in doc.data["scene"].items() if e["name"] in ("Pony", "Ground", "Plane")]:
        doc.edit("x", "scene", {i: None})
    presets.create(doc, "terrain")
    rocks = presets.create(doc, "scatter")
    doc.patch("x", "scene", rocks, ["components", "Scatter"], {**doc.data["scene"][rocks]["components"]["Scatter"],
                                                               "Model": "Models/Box.gltf", "Collider": True, "TrunkHeight": 3.0, "Density": 4})
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Picker.cs").write_text(SCATTER_SCRIPT)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    presets.create(doc, "empty")
    win.inspector.add_component("Picker")
    play(win)
    wait(lambda: any(t.startswith("FOUND") for _l, t in win.lines), 40000)
    told = next(t for _l, t in win.lines if t.startswith("FOUND")).replace(",", ".")
    assert told == "FOUND True True 3.0 1 False", told
    assert not errors(win), errors(win)
