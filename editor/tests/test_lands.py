"""Земля в игре: копать, сажать и рубить из кода, следы. И лес с соседями в редакторе."""
import numpy
import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QVector3D

from helpers import raised, drag
from pg_editor.core.land import ground, neighbors, terrain, trees
from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, is_red, real, shoot, wait         # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401
from test_resident import red_box
from test_terrain import land, stroke                            # noqa: F401
from test_input import live                                      # noqa: F401
from test_tools import screen


def reds(image):
    return sum(is_red(image, QPointF(x, y)) for x in range(0, image.width(), 4) for y in range(0, image.height(), 4))


# --- лес в редакторе ------------------------------------------------------------------------------
@pytest.fixture
def forest(live):                                               # noqa: F811
    """Лес в «Сцене», которую рисует движок: мазок кисти считает он (SceneTools/Brushes/TreeBrushTool.cs, её 16.12)."""
    win = live
    win.resize(1200, 800)
    win.show()
    win.tabs.setCurrentWidget(win.scene_page)
    win.forest = presets.create(win.doc, "trees")
    win.doc.select("scene", [win.forest])
    win.scene_page.use("trees")
    wait(lambda: win.viewport.image is not None and (win.viewport.told_tool or {}).get("anchor") == win.forest, 60000)
    return win


def brushed(win, start, end, keys=Qt.KeyboardModifier.NoModifier):
    """Мазок по лесу; движок присылает его частями — ждём, пока строка мест перестанет меняться."""
    before = win.doc.undo.count()
    drag(win.viewport, screen(win, QVector3D(*start)), screen(win, QVector3D(*end)), keys=keys)
    wait(lambda: win.doc.undo.count() > before, 20000)
    calm = [None, 0]

    def settled():
        now = win.doc.data["scene"][win.forest]["components"]["Trees"]["Places"]
        calm[1] = calm[1] + 1 if now == calm[0] else 0
        calm[0] = now
        return calm[1] >= 10
    wait(settled, 20000)


def places(win):
    return trees.places_of(win.doc.data["scene"][win.forest]["components"]["Trees"]["Places"])


def test_brush_plants_and_cuts_as_one_undo(forest):
    win, tool, count = forest, forest.viewport.tool, forest.doc.undo.count()
    tool.values.update(Radius=4.0, Gap=1.0, Count=10)
    win.viewport.update()
    wait(lambda: (win.viewport.told_tool or {}).get("radius") == 4.0, 20000)
    brushed(win, (-3, 0, 0), (3, 0, 0))
    found = places(win)
    assert len(found) > 10 and win.doc.undo.count() == count + 1
    gaps = numpy.sqrt(((found[:, None, :2] - found[None, :, :2]) ** 2).sum(-1)) + numpy.eye(len(found)) * 99
    assert gaps.min() >= .99 and ((found[:, 3] >= .8) & (found[:, 3] <= 1.2)).all()
    tool.values.update(Radius=100.0)
    win.viewport.update()
    wait(lambda: (win.viewport.told_tool or {}).get("radius") == 100.0, 20000)
    brushed(win, (0, 0, 0), (1, 0, 0), keys=Qt.KeyboardModifier.ControlModifier)       # Ctrl — рубить
    assert len(places(win)) == 0 and win.doc.undo.count() == count + 2
    win.doc.undo.undo()
    assert len(places(win)) == len(found)
    win.doc.undo.undo()
    assert len(places(win)) == 0


@pytest.mark.parametrize("text", ["", "!", "AAAA", trees.packed(numpy.full((3, 4), numpy.nan))])
def test_broken_forest_is_empty(text):
    assert len(trees.places_of(text)) == 0


def test_tool_without_forest_is_harmless(win):
    win.scene_page.use("trees")
    drag(win.viewport, screen(win, QVector3D(-3, 0, 0)), screen(win, QVector3D(3, 0, 0)))


# --- соседи ----------------------------------------------------------------------------------------
def lands_of(win):
    return {entity_id: entity["components"]["Terrain"] for entity_id, entity in win.doc.data["scene"].items() if "Terrain" in entity["components"]}


def test_neighbor_is_placed_next_and_edges_stay_together(land):          # noqa: F811
    win, doc = land, land.doc
    doc.patch("x", "scene", win.land, ["components", "Terrain", "Layer1"], "#123456")
    old = ground.terrains(doc.data["scene"])[win.land]
    doc.patch("x", "scene", win.land, ["components", "Terrain"], raised(doc.data["scene"][win.land]["components"]["Terrain"], old.center, QVector3D(50, 0, 0), 12, 4.0))
    assert neighbors.free_place(doc.data["scene"], QVector3D(10, 0, 10)) is None and neighbors.free_place(doc.data["scene"], QVector3D(900, 0, 0)) is None
    sample, place = neighbors.free_place(doc.data["scene"], QVector3D(70, 0, 10))
    assert sample == win.land and place == (100, 0, 0)
    new = presets.add(doc, neighbors.made(doc.data["scene"], sample, place))
    both = ground.terrains(doc.data["scene"])
    first_heights, second_heights = both[win.land].heights, both[new].heights
    assert numpy.allclose(first_heights[:, -1], second_heights[:, 0], atol=1e-5) and first_heights[:, -1].max() > 3 and abs(second_heights[:, -1]).max() < 1e-6
    assert doc.data["scene"][new]["components"]["Terrain"]["Layer1"] == "#123456"
    # кисть на стыке меняет обоих, и края остаются вместе — это теперь движок: engine/tests/PG.Core.Tests (TerrainBrushTests)
    far = neighbors.made(doc.data["scene"], new, (200, 0, 0))           # третий в ряд
    assert terrain.side_of(far["components"]["Terrain"]) == 129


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
    land, sky, sun = (presets.make(real.doc, preset) for preset in ("terrain", "sky", "light"))
    cells = 129
    slope = numpy.sin(numpy.linspace(0, 8, 2 * cells - 1)) * 3
    items = {"s": sky, "l": sun}
    for index in range(2):
        item = {**land, "components": {**land["components"], "Transform": {**land["components"]["Transform"], "Position": [(index - .5) * 100, 0, 0]},
                                       "Terrain": {**land["components"]["Terrain"], "Heights": terrain.encoded(numpy.broadcast_to(slope[index * (cells - 1):index * (cells - 1) + cells], (cells, cells)))}}}
        items[f"t{index}"] = item
    real.doc.reset({"scene": items})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.pitch, camera.yaw = QVector3D(0, 0, 0), 14.0, 89.0, 0.0
    image = shoot(real, camera, 6)
    row = [image.pixelColor(x, 150).lightness() for x in range(170, 231)]
    jumps = [abs(right - left) for left, right in zip(row, row[1:])]
    assert max(jumps) <= 3, row


# --- лес и земля в движке ------------------------------------------------------------------------------
@built
def test_forest_stands_on_the_hill(real, tmp_path):             # noqa: F811
    red_box(tmp_path / "Box.gltf")
    real.open_project(tmp_path)
    land, sky, forest = (presets.make(real.doc, preset) for preset in ("terrain", "sky", "trees"))
    land["components"]["Terrain"]["Heights"] = terrain.encoded(numpy.full((129, 129), 20.0))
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
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] in ("Pony", "Ground", "Plane")]:
        doc.edit("x", "scene", {pony_id: None})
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
    wait(lambda: any(text == "END" for _l, text in win.lines), 40000)
    told = [text for _l, text in win.lines if text.split(" ")[0] in ("BEFORE", "DUG", "CUT", "PLANT", "LOADED")]
    told = [text.replace(",", ".") for text in told]
    assert told == ["BEFORE 0.0 1 False True 0.0", "DUG -4.0 4 True -3.9", "CUT 1 0", "PLANT True", "LOADED 0.0 True False"], told
    assert not errors(win), errors(win)
    assert doc.data["scene"][forest]["components"]["Trees"]["Places"] == trees.packed([[0, 0, 0, 1], [40, 40, 0, 1]])       # сцена в редакторе прежняя


@built
@pytest.mark.parametrize("soft", [0.0, .3])
def test_sphere_leaves_tracks_on_soft_ground(game, tmp_path, soft):      # noqa: F811
    """Объект катится по снегу: на мягком остаётся тёмный след, на твёрдом — нет."""
    win, doc = game, game.doc
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] in ("Pony", "Ground", "Plane")]:
        doc.edit("x", "scene", {pony_id: None})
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
    camera = next(entity_id for entity_id, entity in doc.data["scene"].items() if "Camera" in entity["components"])
    for name, value in (("Position", [0.0, 10.0, 0.0]), ("Rotation", [-90.0, 0.0, 0.0])):
        doc.patch("x", "scene", camera, ["components", "Transform", name], value)
    play(win)
    pause(3500)
    image = win.game_view.image
    middle, side = (image.pixelColor(image.width() // 2, image.height() * y // 100).lightness() for y in (50, 15))
    assert not errors(win), errors(win)
    assert (middle < side * .93) == (soft > 0), (middle, side)
