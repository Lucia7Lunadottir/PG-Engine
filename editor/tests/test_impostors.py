"""Impostor по умолчанию (её 08.12): дальний лес рисуется снимками модели — того же цвета и не реже настоящего."""
import json

import pytest
from PyQt6.QtGui import QColor, QVector3D

from pg_editor.app import unity
from pg_editor.core import scene_ops, schema
from helpers import bare_scene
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
    green = [pixel for pixel in pixels if pixel.green() > pixel.red() + 15 and pixel.green() > pixel.blue()]
    mean = [sum(getattr(color, channel)() for color in green) / max(1, len(green)) for channel in ("red", "green", "blue")]
    return len(green), mean


@needs
@built
def test_far_forest_looks_the_same_with_impostors(live):         # noqa: F811
    win = live
    bare_scene(win)                                               # пометки поверх кадра (их рисует движок) — не считать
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
    assert all(abs(tree_value - quad_value) < 25 for tree_value, quad_value in zip(tree_color, quad_color)), (tree_color, quad_color)


@needs
@built
@pytest.mark.parametrize("in_folder", [False, True])
def test_single_tree_far_away_is_drawn_by_its_snapshot(live, in_folder):         # noqa: F811
    """12.12: галочка Impostor у MeshRenderer — одиночные деревья вдали рисует снимок, как в лесу. Дальний уровень модели теряет
    тонкую хвою (от сосны — палочки), снимок держит форму: он не реже модели и того же цвета, что полная модель вблизи.
    В папке — так же (её сцена вся в папках: раньше объекты в папке не «оседали» в память видеокарты вовсе)."""
    win = live
    prefab = json.loads(unity.bring(win.workspace.project, PINE).read_text())
    parts = prefab["items"][prefab["root"]]["components"]["MeshRenderer"]["Materials"]
    win.resize(1200, 700)
    win.tabs.setCurrentWidget(win.scene_page)
    ground = place(win, "terrain", 0, 0, 0)
    win.doc.patch("x", "scene", ground, ["components", "Terrain", "Size"], 1000.0)
    pines = []
    for step in range(24):
        pine = place(win, "cube", -115 + step * 10, 0, 0)
        win.doc.patch("x", "scene", pine, ["components", "MeshRenderer"], {**schema.defaults(schema.COMPONENTS["MeshRenderer"]), "Model": MODEL, "Materials": parts})
        pines.append(pine)
    if in_folder:
        scene_ops.create_folder(win.doc, "Enviroment", pines)
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(0, 6, 0), 180, 2, 200     # дерево ~4 % кадра: ниже порога снимка

    def look(on, distance=200):
        cam.distance = distance
        for pine in pines:
            win.doc.patch("x", "scene", pine, ["components", "MeshRenderer", "Impostor"], on)
        for _ in range(12):
            win.viewport.refresh()
            pause(600)
        image = win.viewport.image
        pixels = [QColor(image.pixel(x, y)) for x in range(0, image.width(), 2) for y in range(0, image.height(), 2)]
        green = [pixel for pixel in pixels if pixel.green() > pixel.red() + 15 and pixel.green() > pixel.blue()]
        return len(green), [sum(getattr(color, channel)() for color in green) / max(1, len(green)) for channel in ("red", "green", "blue")]
    _near, near_color = look(False, 60)                          # полная модель вблизи — образец цвета
    trees, _far_color = look(False)
    quads, quad_color = look(True)
    assert trees > 30 and quads > trees, (trees, quads)          # снимок есть и не реже облезлой дальней модели
    assert all(abs(near_value - quad_value) < 25 for near_value, quad_value in zip(near_color, quad_color)), (near_color, quad_color)
