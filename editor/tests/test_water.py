"""«Создать → Вода» (её 10.12: «попыталась создать шейдер воды — не получилось»): шейдер и материал кладутся в проект,
вода видна — бирюзовая, а не белая (путь к шейдеру в материале — от корня проекта, иначе материал белый)."""
import json
from pathlib import Path

from PyQt6.QtGui import QColor, QVector3D

from test_engine import built
from test_input import live                                      # noqa: F401
from test_play import pause
from test_tools import place

from pg_editor.app import starter_files


def test_files_are_put_once_and_her_edits_stay(tmp_path):
    made = starter_files.ensure(tmp_path, "water")
    assert {p.name for p in made} == {"Water.pgsl", "Water.pgmat"}
    material = json.loads((tmp_path / "Water/Water.pgmat").read_text())
    assert (tmp_path / material["Shader"]).exists()                 # путь от корня проекта
    (tmp_path / "Water/Water.pgsl").write_text("// её вода")
    assert starter_files.ensure(tmp_path, "water") == []
    assert (tmp_path / "Water/Water.pgsl").read_text() == "// её вода"


@built
def test_water_is_seen(live):                                    # noqa: F811
    win = live
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    bottom = place(win, "cube", 0, -3, 0)
    win.doc.patch("x", "scene", bottom, ["components", "Transform", "Scale"], [60, 1, 60])
    win.create("water")
    assert win.doc.data["scene"][win.doc.selection["scene"][-1]]["components"]["MeshRenderer"]["Mesh"] == "Water"
    assert (Path(win.workspace.project) / "Water/Water.pgsl").exists()
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(20, 0, 20), 30, 35, 12
    for _ in range(6):
        win.viewport.refresh()
        pause(500)
    image = win.viewport.image
    x0, y0 = image.width() // 2, image.height() // 2               # среднее по квадрату: линии сетки редактора тонкие
    pixels = [QColor(image.pixel(x0 + dx, y0 + dy)) for dx in range(-20, 21, 4) for dy in range(-20, 21, 4)]
    r, g, b = (sum(getattr(c, k)() for c in pixels) / len(pixels) for k in ("red", "green", "blue"))
    assert b > r + 40 and g > r + 40, (r, g, b)


def _frames(win, gap_ms):
    """Два кадра «Сцены» с промежутком, сами по себе: правок в сцене нет."""
    pause(gap_ms)
    first = win.viewport.image.copy()
    pause(gap_ms)
    return first, win.viewport.image.copy()


@built
def test_always_refresh_moves_water_and_pause_freezes_it(live):  # noqa: F811
    win = live
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    win.create("water")
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(20, 0, 20), 30, 35, 12
    clock = win.scene_page.clock
    win.viewport.refresh()
    pause(1500)
    first, second = _frames(win, 400)
    assert first == second                              # по умолчанию кадры только по правке: вода стоит
    clock.set_always(True)
    first, second = _frames(win, 400)
    assert first != second                              # волны бегут
    clock.set_paused(True)
    pause(600)
    first, second = _frames(win, 400)
    assert first == second                              # пауза: кадры идут, а время сцены стоит
    clock.set_always(False)
    clock.set_paused(False)
