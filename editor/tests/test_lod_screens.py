"""LOD как LOD Group в Unity (её 10.12: «LOD я не могу настроить, ибо есть модели с их LOD»): пороги доли экрана из её WWT,
ниже последнего — модель не рисуется. Проверено с обеих сторон: Auto — та же сосна видна."""
import json
from pathlib import Path

from PyQt6.QtGui import QColor, QVector3D

from pg_editor.app import unity
from pg_editor.core.assets import model_import
from pg_editor.core import schema
from helpers import bare_scene
from test_engine import built
from test_input import live                                      # noqa: F401
from test_play import pause
from test_tools import place
from test_unity_trees import GRASS, PINE, needs
from test_water import _warm

MODEL = "Plugins/CartoonStyleFantasyEnvironment/Models/Trees/Pine_Tree_2.glb"


@needs
def test_import_writes_her_thresholds(tmp_path):
    unity.bring(tmp_path, PINE)
    unity.bring(tmp_path, GRASS)
    pine = model_import.read_settings(tmp_path / MODEL)
    assert ([row["Screen"] for row in pine["Lods"]], pine["Impostor"], pine["Cull"]) == ([25, 12.5], True, 1)     # с 17.12 — списком
    grass = model_import.read_settings(tmp_path / "Plugins/CartoonStyleFantasyEnvironment/Models/Grass/grass_1_ALL_LOD.glb")
    assert abs(grass["Lods"][0]["Screen"] - 2.9283) < .001
    # «её правка главнее: второй перенос не трогает» — engine/tests/PG.Import.Tests (Her_own_lod_settings_stay)


def _green(win):
    image = win.viewport.image
    return sum(1 for x in range(0, image.width(), 2) for y in range(0, image.height(), 2)
               if (color := QColor(image.pixel(x, y))).green() > color.red() + 25 and color.green() > color.blue() + 10)


def _look(win, mode):
    path = Path(win.workspace.project) / MODEL
    old = {"LodMode": mode, "Lod0": 25, "Lod1": 15, "Lod2": 10, "Lod3": 0}          # с 17.12 — списком Lods (тем же переводом)
    model_import.write_settings(path, {**model_import.read_settings(path), **old, **model_import.lods_from_old(old)})
    win.engine.refresh_files()
    for _ in range(6):                  # модель перечитывается в движке: несколько кадров
        win.viewport.refresh()
        pause(500)
    return _green(win)


@needs
@built
def test_far_tree_is_culled_only_with_screen_thresholds(live):   # noqa: F811
    win = live
    bare_scene(win)                                               # пометки поверх кадра (их рисует движок) — не считать
    prefab = json.loads(unity.bring(win.workspace.project, PINE).read_text())
    parts = prefab["items"][prefab["root"]]["components"]["MeshRenderer"]["Materials"]       # хвоя и ствол
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    for name, where in (("single", (0, 0, 0)), ("scatter", (6, 0, 0))):
        item = place(win, "cube", *where)
        if name == "single":
            win.doc.patch("x", "scene", item, ["components", "MeshRenderer", "Model"], MODEL)
            win.doc.patch("x", "scene", item, ["components", "MeshRenderer", "Materials"], parts)
        else:
            win.doc.patch("x", "scene", item, ["components"], {"Transform": win.doc.data["scene"][item]["components"]["Transform"],
                                                              "Scatter": {**schema.defaults(schema.COMPONENTS["Scatter"]), "Model": MODEL, "Materials": parts,
                                                                          "Area": [4, 4], "Density": 50, "Spacing": 1}})
    ground = place(win, "terrain", 0, 0, 0)                     # рассыпке нужна земля
    win.doc.patch("x", "scene", ground, ["components", "Terrain", "Size"], 64.0)
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(3, 5, 0), 0, 0, 150      # сосна — ~6 % высоты кадра
    _warm(win)                                                     # первые секунды движок собирает шейдеры: кадр чёрный
    seen = _look(win, "Auto")
    hidden = _look(win, "Screen")                                  # ниже 10 % — не рисуется
    assert seen > 20 and hidden == 0, (seen, hidden)        # выборка через пиксель: одна сосна — ~10
    cam.distance = 40                                              # ближе — снова видна (LOD1)
    assert _look(win, "Screen") > 20
