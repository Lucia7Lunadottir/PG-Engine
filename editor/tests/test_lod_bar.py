"""Полоса уровней LOD на странице модели в «Свойствах» (engine/src/PG.Editor/Inspector/LodBar.cs): её 17.12 — «LOD настроить
невозможно, это заглушка». Список уровней из настроек → движок считает уровни (--lod-shots) → полоса с треугольниками."""
import os
import shutil
from pathlib import Path

from pg_editor.core.assets import model_import
from test_assets import blender, painted_glb               # noqa: F401
from test_engine import built, wait
from test_inspector_new import VIEW, drawn, settled, texts        # noqa: F401
from test_play import errors, game                               # noqa: F401


def test_old_lod_settings_become_a_list():
    """Старые настройки (Screen) переходят списком: последний порог — «не рисовать ниже», выше него — импостор."""
    old = {"LodLevels": 3, "LodQuality": .5, "LodMode": "Screen", "Lod0": 25, "Lod1": 12.5, "Lod2": 1, "Lod3": 0}
    assert model_import.lods_from_old(old) == {"Lods": [{"Screen": 25.0, "Triangles": 100.0, "Parts": ""}, {"Screen": 12.5, "Triangles": 50.0, "Parts": ""}],
                                               "Impostor": True, "Cull": 1.0}
    auto = model_import.lods_from_old({})
    assert [row["Screen"] for row in auto["Lods"]] == [50.0, 25.0, 10.0, 5.0] and auto["Impostor"] and auto["Cull"] == 0.0


@blender
@built
def test_model_page_shows_the_levels(game, painted_glb):         # noqa: F811
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1600)
    dock.show()
    settled(win)
    home = Path(win.workspace.project)
    (home / "Models").mkdir(exist_ok=True)
    model = Path(shutil.copy(painted_glb, home / "Models/Pony.glb"))
    win.assets.open_settings(model)
    wait(lambda: "Уровни подробности" in texts(win), 30000)
    try:
        wait(lambda: "LOD 0" in texts(win) and any(text.endswith("треуг.") for text in texts(win)), 60000)       # движок посчитал
    except AssertionError:
        print("TEXTS", texts(win), "KNOWN", win.lod_preview.known, "PROC", win.lod_preview.process, "ASKED", win.lod_preview.asked)
        raise
    assert "Импостор" in texts(win), texts(win)
    key = str(model.relative_to(home))
    rows = [{"Screen": 40.0, "Triangles": 100.0}, {"Screen": 20.0, "Triangles": 30.0}]
    win.doc.patch("x", "models", key, ["Lods"], rows)                          # правка списка — полоса другая
    win.doc.patch("x", "models", key, ["Impostor"], False)
    wait(lambda: "Импостор" not in texts(win) and "от 20 %" in texts(win), 60000)
    assert "Sphere" in texts(win) and "Sphere.001" in texts(win)                # галочки деталей в строках уровней
    rows = [{"Screen": 40.0, "Triangles": 100.0, "Parts": ""}, {"Screen": 20.0, "Triangles": 100.0, "Parts": "Sphere"}]
    win.doc.patch("x", "models", key, ["Lods"], rows)                          # на LOD 1 — только одна деталь, как Renderers в Unity
    wait(lambda: "12032 треуг." in texts(win) and "6016 треуг." in texts(win), 60000)
    if os.environ.get("PG_SHOT"):
        win.extensions.windows.views[VIEW].grab().save(os.environ["PG_SHOT"])
    assert not errors(win), errors(win)
