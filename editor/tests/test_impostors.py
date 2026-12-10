"""Impostor по умолчанию (её 08.12): дальний лес рисуется снимками модели — того же цвета и не реже настоящего."""
import json

from PyQt6.QtGui import QColor, QVector3D

from pg_editor.app import unity
from pg_editor.core import schema
from test_engine import built
from test_input import live                                      # noqa: F401
from test_play import pause
from test_tools import place
from test_unity_trees import PINE, needs

MODEL = "Plugins/CartoonStyleFantasyEnvironment/Models/Trees/Pine_Tree_2.glb"


def _look(win, impostor):
    win.doc.patch("x", "scene", win.forest, ["components", "Scatter", "Impostor"], impostor)
    for _ in range(10):
        win.viewport.refresh()
        pause(600)
    image = win.viewport.image
    pixels = [QColor(image.pixel(x, y)) for x in range(0, image.width(), 3) for y in range(0, image.height(), 3)]
    green = [c for c in pixels if c.green() > c.red() + 15 and c.green() > c.blue()]
    mean = [sum(getattr(c, k)() for c in green) / max(1, len(green)) for k in ("red", "green", "blue")]
    return len(green), mean


@needs
@built
def test_far_forest_looks_the_same_with_impostors(live):         # noqa: F811
    win = live
    prefab = json.loads(unity.bring(win.workspace.project, PINE).read_text())
    parts = prefab["items"][prefab["root"]]["components"]["MeshRenderer"]["Materials"]
    win.resize(1200, 700)
    win.tabs.setCurrentWidget(win.scene_page)
    ground = place(win, "terrain", 0, 0, 0)
    win.doc.patch("x", "scene", ground, ["components", "Terrain", "Size"], 1000.0)
    win.forest = place(win, "cube", 0, 0, 0)
    win.doc.patch("x", "scene", win.forest, ["components"], {"Transform": win.doc.data["scene"][win.forest]["components"]["Transform"],
        "Scatter": {**schema.defaults(schema.COMPONENTS["Scatter"]), "Model": MODEL, "Materials": parts, "Area": [900, 900], "Density": .5, "Spacing": 6}})
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(0, 10, 0), 180, 8, 420       # лес вдали: деревья мельче 8 % кадра
    trees, tree_color = _look(win, False)
    quads, quad_color = _look(win, True)
    # не реже настоящих: тонкая хвоя LOD2 вдали тоньше точки и пропадает, снимок — нет (так и задумано)
    assert trees > 300 and trees * .9 < quads < trees * 1.6, (trees, quads)
    assert all(abs(a - b) < 25 for a, b in zip(tree_color, quad_color)), (tree_color, quad_color)
