"""Земля в игре: копать, сажать и рубить из кода, следы. И лес с соседями в редакторе."""
import numpy as np
import pytest
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QVector3D

from helpers import drag
from pg_editor.core.land import ground, neighbors, terrain as tr, trees
from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, is_red, real, shoot, wait         # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401
from test_resident import red_box
from test_terrain import land, stroke                            # noqa: F401
from test_tools import screen


def reds(image):
    return sum(is_red(image, QPointF(x, y)) for x in range(0, image.width(), 4) for y in range(0, image.height(), 4))


# --- лес в редакторе ------------------------------------------------------------------------------
@pytest.fixture
def forest(win):
    win.forest = presets.create(win.doc, "trees")
    win.scene_page.use("trees")
    return win


def places(win):
    return trees.places_of(win.doc.data["scene"][win.forest]["components"]["Trees"]["Places"])


def test_brush_plants_and_cuts_as_one_undo(forest):
    win, tool, count = forest, forest.viewport.tool, forest.doc.undo.count()
    tool.values.update(Radius=4.0, Gap=1.0, Count=10)
    drag(win.viewport, screen(win, QVector3D(-3, 0, 0)), screen(win, QVector3D(3, 0, 0)))
    found = places(win)
    assert len(found) > 10 and win.doc.undo.count() == count + 1
    gaps = np.sqrt(((found[:, None, :2] - found[None, :, :2]) ** 2).sum(-1)) + np.eye(len(found)) * 99
    assert gaps.min() >= .99 and ((found[:, 3] >= .8) & (found[:, 3] <= 1.2)).all()
    new = trees.cleared(win.doc.data["scene"][win.forest]["components"]["Trees"], 0, 0, 100)
    assert len(trees.places_of(new["Places"])) == 0
    win.doc.undo.undo()
    assert len(places(win)) == 0


@pytest.mark.parametrize("text", ["", "!", "AAAA", trees.packed(np.full((3, 4), np.nan))])
def test_broken_forest_is_empty(text):
    assert len(trees.places_of(text)) == 0


def test_tool_without_forest_is_harmless(win):
    win.scene_page.use("trees")
    drag(win.viewport, screen(win, QVector3D(-3, 0, 0)), screen(win, QVector3D(3, 0, 0)))


# --- соседи ----------------------------------------------------------------------------------------
def lands_of(win):
    return {i: e["components"]["Terrain"] for i, e in win.doc.data["scene"].items() if "Terrain" in e["components"]}


def test_neighbor_is_placed_next_and_edges_stay_together(land):          # noqa: F811
    win, doc = land, land.doc
    doc.patch("x", "scene", win.land, ["components", "Terrain", "Layer1"], "#123456")
    old = ground.terrains(doc.data["scene"])[win.land]
    doc.patch("x", "scene", win.land, ["components", "Terrain"], tr.brushed(doc.data["scene"][win.land]["components"]["Terrain"], old, "Raise", QVector3D(50, 0, 0), 12, 4.0, 0, 0))
    assert neighbors.free_place(doc.data["scene"], QVector3D(10, 0, 10)) is None and neighbors.free_place(doc.data["scene"], QVector3D(900, 0, 0)) is None
    sample, place = neighbors.free_place(doc.data["scene"], QVector3D(70, 0, 10))
    assert sample == win.land and place == (100, 0, 0)
    new = presets.add(doc, neighbors.made(doc.data["scene"], sample, place))
    both = ground.terrains(doc.data["scene"])
    a, b = both[win.land].heights, both[new].heights
    assert np.allclose(a[:, -1], b[:, 0], atol=1e-5) and a[:, -1].max() > 3 and abs(b[:, -1]).max() < 1e-6
    assert doc.data["scene"][new]["components"]["Terrain"]["Layer1"] == "#123456"
    # кисть на стыке меняет обоих, и края остаются вместе
    tool = win.viewport.tool
    tool.values.update(Brush="Smooth", Radius=10.0, Strength=1.0)
    tool.brush, tool.target_id, tool.level, tool.merge = "Smooth", win.land, 0, ("t", 1)
    tool.ctx.ground = lambda _pos, snap=True: QVector3D(50, 0, 3)
    for _ in range(5):
        tool.move(None)
    both = ground.terrains(doc.data["scene"])
    assert np.allclose(both[win.land].heights[:, -1], both[new].heights[:, 0], atol=1e-5)
    assert not np.allclose(both[new].heights, b)
    far = neighbors.made(doc.data["scene"], new, (200, 0, 0))           # третий в ряд
    assert tr.side_of(far["components"]["Terrain"]) == 129


def test_click_with_neighbor_brush_creates_it(land):            # noqa: F811
    win = land
    tool = win.viewport.tool
    tool.values.update(Brush="Neighbor")
    tool.ctx.ground = lambda _pos, snap=True: QVector3D(0, 0, -70)
    tool.press(None, False)
    tool.move(None)
    assert len(lands_of(win)) == 2
    win.viewport.grab()
    tool.press(None, False)             # место уже занято
    assert len(lands_of(win)) == 2


@built
def test_no_seam_in_light_between_neighbors(real):              # noqa: F811
    """Склон тянется через две земли: на стыке он освещён так же, как рядом."""
    land, sky, sun = (presets.make(real.doc, p) for p in ("terrain", "sky", "light"))
    n = 129
    slope = np.sin(np.linspace(0, 8, 2 * n - 1)) * 3
    items = {"s": sky, "l": sun}
    for k in range(2):
        item = {**land, "components": {**land["components"], "Transform": {**land["components"]["Transform"], "Position": [(k - .5) * 100, 0, 0]},
                                       "Terrain": {**land["components"]["Terrain"], "Heights": tr.encoded(np.broadcast_to(slope[k * (n - 1):k * (n - 1) + n], (n, n)))}}}
        items[f"t{k}"] = item
    real.doc.reset({"scene": items})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(0, 0, 0), 14.0, 89.0, 0.0
    image = shoot(real, camera, 6)
    row = [image.pixelColor(x, 150).lightness() for x in range(170, 231)]
    jumps = [abs(b - a) for a, b in zip(row, row[1:])]
    assert max(jumps) <= 3, row


# --- лес и земля в движке ------------------------------------------------------------------------------
@built
def test_forest_stands_on_the_hill(real, tmp_path):             # noqa: F811
    red_box(tmp_path / "Box.gltf")
    real.open_project(tmp_path)
    land, sky, forest = (presets.make(real.doc, p) for p in ("terrain", "sky", "trees"))
    land["components"]["Terrain"]["Heights"] = tr.encoded(np.full((129, 129), 20.0))
    forest["components"]["Trees"].update(Model="Box.gltf", Places=trees.packed([[0, 0, 0, 1], [3, 0, 1, .5]]))
    real.doc.reset({"scene": {"s": sky, "f": forest}})
    camera = OrbitCamera()
    camera.target = QVector3D(0, 0, 0)
    low = reds(shoot(real, camera, 6))
    assert low > 10                                             # земли нет: на высоте объекта
    real.doc.edit("x", "scene", {"t": land})
    assert reds(shoot(real, camera, 6)) == 0                    # земля выше: и лес наверху
    camera.target = QVector3D(0, 20, 0)
    assert reds(shoot(real, camera, 4)) > low * .5
    real.doc.patch("x", "scene", "f", ["components", "Trees", "Places"], "")
    assert reds(shoot(real, camera, 4)) == 0
    real.doc.undo.undo()
    real.doc.patch("x", "scene", "f", ["active"], False)
    assert reds(shoot(real, camera, 4)) == 0


SCRIPT = """
public partial struct Digger : IComponent
{
    public ObjectLink Wood;
    int n;

    void Update()
    {
        n++;
        if (n == 60) Console.WriteLine($"BEFORE {Terrain.Height(Vector3.Zero):0.0} {Terrain.Layer(Vector3.Zero)} {Physics.Raycast(new Vector3(0, 30, -20), Vector3.UnitZ, 40)} {Trees.Nearest(new Vector3(1, 0, 0), 3, out var t)} {t.Place.Y:0.0}");
        if (n == 70) { saved = Terrain.Save(); Terrain.Dig(Vector3.Zero, 10, 4); Terrain.Paint(Vector3.Zero, 10, 4); }
        if (n == 90) Console.WriteLine($"DUG {Terrain.Height(Vector3.Zero):0.0} {Terrain.Layer(Vector3.Zero)} {Physics.Raycast(new Vector3(1, 5, 0), -Vector3.UnitY, out var hit)} {hit.Point.Y:0.0}");
        if (n == 100) Console.WriteLine($"CUT {Trees.Remove(Vector3.Zero, 2)} {Trees.Remove(Vector3.Zero, 2)}");
        if (n == 110) { Trees.Plant(Wood, new Vector3(20, 0, 0)); Console.WriteLine($"PLANT {Trees.Nearest(new Vector3(20, 0, 0), 1, out _)}"); }
        if (n == 120) Terrain.Load(saved);
        if (n == 130) Console.WriteLine($"LOADED {Terrain.Height(Vector3.Zero):0.0} {Trees.Nearest(Vector3.Zero, 1, out _)} {Trees.Nearest(new Vector3(20, 0, 0), 1, out _)}");
        if (n == 140) Console.WriteLine("END");
    }

    static string saved = "";
}
"""


@built
def test_code_digs_plants_and_cuts(game, tmp_path):              # noqa: F811
    win, doc = game, game.doc
    red_box(tmp_path / "Models/Box.gltf")
    for i in [i for i, e in doc.data["scene"].items() if e["name"] in ("Pony", "Ground", "Plane")]:
        doc.edit("x", "scene", {i: None})
    presets.create(doc, "terrain")
    forest = presets.create(doc, "trees")
    doc.patch("x", "scene", forest, ["components", "Trees"], {**doc.data["scene"][forest]["components"]["Trees"], "Model": "Models/Box.gltf", "Places": trees.packed([[0, 0, 0, 1], [40, 40, 0, 1]])})
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Digger.cs").write_text(SCRIPT)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    presets.create(doc, "empty")
    win.inspector.add_component("Digger")
    item = doc.selection["scene"][0]
    doc.patch("x", "scene", item, ["components", "Digger", "Wood"], forest)
    play(win)
    wait(lambda: any(t == "END" for _l, t in win.lines), 40000)
    told = [t for _l, t in win.lines if t.split(" ")[0] in ("BEFORE", "DUG", "CUT", "PLANT", "LOADED")]
    told = [t.replace(",", ".") for t in told]
    assert told == ["BEFORE 0.0 1 False True 0.0", "DUG -4.0 4 True -3.9", "CUT 1 0", "PLANT True", "LOADED 0.0 True False"], told
    assert not errors(win), errors(win)
    assert doc.data["scene"][forest]["components"]["Trees"]["Places"] == trees.packed([[0, 0, 0, 1], [40, 40, 0, 1]])       # сцена в редакторе прежняя


@built
@pytest.mark.parametrize("soft", [0.0, .3])
def test_sphere_leaves_tracks_on_soft_ground(game, tmp_path, soft):      # noqa: F811
    """Объект катится по снегу: на мягком остаётся тёмный след, на твёрдом — нет."""
    win, doc = game, game.doc
    for i in [i for i, e in doc.data["scene"].items() if e["name"] in ("Pony", "Ground", "Plane")]:
        doc.edit("x", "scene", {i: None})
    land = presets.create(doc, "terrain")
    doc.patch("x", "scene", land, ["components", "Terrain", "Softness1"], soft)
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Rolling.cs").write_text("public partial struct Rolling : IComponent { void Update(ref Transform t, in Time time) { if (t.Position.X < 6) t.Position.X += time.Delta * 8; } }")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    ball = presets.create(doc, "empty")
    doc.patch("x", "scene", ball, ["components", "Transform", "Position"], [-6.0, 0.1, 0.0])
    for name in ("Rolling", "GroundTracks"):
        win.inspector.add_component(name)
    doc.patch("x", "scene", ball, ["components", "GroundTracks", "Legs"], 0)
    doc.patch("x", "scene", ball, ["components", "GroundTracks", "Radius"], .8)
    camera = next(i for i, e in doc.data["scene"].items() if "Camera" in e["components"])
    for name, value in (("Position", [0.0, 10.0, 0.0]), ("Rotation", [-90.0, 0.0, 0.0])):
        doc.patch("x", "scene", camera, ["components", "Transform", name], value)
    play(win)
    pause(3500)
    image = win.game_view.image
    middle, side = (image.pixelColor(image.width() // 2, image.height() * y // 100).lightness() for y in (50, 15))
    assert not errors(win), errors(win)
    assert (middle < side * .93) == (soft > 0), (middle, side)
