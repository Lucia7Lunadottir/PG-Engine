"""Вода, встроенная в движок (её 10.12: «попыталась создать шейдер воды — не получилось», «встроить Water Shader в движок»):
компонент Water, «Создать → Вода» — и вода видна, бирюзовая, с волнами; файлов в проекте не нужно."""
import json
from pathlib import Path

from PyQt6.QtGui import QColor, QVector3D

from helpers import bare_scene
from test_engine import built, wait
from test_input import live                                      # noqa: F401
from test_play import pause
from test_tools import place



def _warm(win):
    """Первые секунды движок собирает шейдеры, кадр ещё не тот: ждём, пока картинка устоится."""
    clock = win.scene_page.clock
    clock.set_always(True)
    wait(lambda: win.viewport.image is not None and QColor(win.viewport.image.pixel(5, 5)).lightness() > 20, 30000)
    pause(3000)
    clock.set_always(False)
    pause(800)


@built
def test_water_is_seen(live):                                    # noqa: F811
    win = live
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    bottom = place(win, "cube", 0, -3, 0)
    win.doc.patch("x", "scene", bottom, ["components", "Transform", "Scale"], [60, 1, 60])
    win.create("water")
    assert "Water" in win.doc.data["scene"][win.doc.selection["scene"][-1]]["components"]
    assert not (Path(win.workspace.project) / "Water").exists()          # встроена в движок: файлов в проекте нет
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(20, 0, 20), 30, 35, 12
    _warm(win)
    image = win.viewport.image
    x0, y0 = image.width() // 2, image.height() // 2               # среднее по квадрату: линии сетки редактора тонкие
    pixels = [QColor(image.pixel(x0 + dx, y0 + dy)) for dx in range(-20, 21, 4) for dy in range(-20, 21, 4)]
    red, green, blue = (sum(getattr(pixel, channel)() for pixel in pixels) / len(pixels) for channel in ("red", "green", "blue"))
    assert blue > red + 40 and green > red + 40, (red, green, blue)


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
    _warm(win)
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


@built
def test_no_foam_around_a_thing_standing_in_front_of_water(live):    # noqa: F811
    """Её 11.12: белые края вокруг пони над глубокой водой. Глубина за водой бралась у самой пони (она ближе воды) — отрицательная
    обрезалась до нуля, ноль — «мелко», пена. Вокруг тёмного куба над глубокой водой белого быть не должно."""
    win = live
    win.resize(900, 600)
    bare_scene(win)                                               # пометки поверх кадра (их рисует движок) — не считать
    win.tabs.setCurrentWidget(win.scene_page)
    for entity_id, entity in list(win.doc.data["scene"].items()):             # пол стартовой сцены у самой воды дал бы законную пену
        if "MeshRenderer" in entity["components"]:
            win.doc.patch("x", "scene", entity_id, ["active"], False)
    bottom = place(win, "cube", 0, -30, 0)                        # дно глубоко: своей пены у воды нет
    win.doc.patch("x", "scene", bottom, ["components", "Transform", "Scale"], [200, 1, 200])
    win.create("water")
    water = win.doc.selection["scene"][-1]
    win.doc.patch("x", "scene", water, ["components", "Water", "WaveHeight"], 0.0)
    box = place(win, "cube", 0, 1.5, 0)
    win.doc.patch("x", "scene", box, ["components", "MeshRenderer", "Color"], "#202020")
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(0, 1, 0), 30, 30, 6
    _warm(win)
    for step in range(16):                                        # куб едет: глубина прошлого кадра у его края — сам куб
        win.doc.patch("x", "scene", box, ["components", "Transform", "Position"], [step * .12, 1.5, 0])
        pause(60)
    image = win.viewport.image
    cx, cy = image.width() // 2, image.height() // 2                # вокруг куба, без неба вдали
    white = sum(QColor(image.pixel(x, y)).lightness() > 200 for x in range(cx - 150, cx + 150, 2) for y in range(cy - 120, cy + 150, 2))
    assert white < 30, white


@built
def test_water_reflects_things_above_it(live):                   # noqa: F811
    """Её 11.12: «у воды нельзя включить отражения». Красный куб над водой: под ним в воде — красное отражение (поле Reflect),
    при Reflect = 0 его нет. Нужны «Отражения» в Post Processing камеры, как у зеркал."""
    from pg_editor.core import schema
    win = live
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    for item_id, entity in list(win.doc.data["scene"].items()):
        if "MeshRenderer" in entity["components"]:
            win.doc.patch("x", "scene", item_id, ["active"], False)
    camera = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if "Camera" in entity["components"])
    win.doc.patch("x", "scene", camera, ["components", "PostProcessing"], {**schema.defaults(schema.COMPONENTS["PostProcessing"]), "Reflections": "Full"})
    bottom = place(win, "cube", 0, -30, 0)
    win.doc.patch("x", "scene", bottom, ["components", "Transform", "Scale"], [200, 1, 200])
    win.create("water")
    water = win.doc.selection["scene"][-1]
    win.doc.patch("x", "scene", water, ["components", "Transform", "Scale"], [10, 1, 10])
    for field, value in (("WaveHeight", 0.0), ("Ripples", 0.0), ("Clarity", 0.05)):
        win.doc.patch("x", "scene", water, ["components", "Water", field], value)
    box = place(win, "cube", 0, 2, 0)
    win.doc.patch("x", "scene", box, ["components", "MeshRenderer", "Color"], "#ff0000")
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(0, 0, 0), 20, 12, 14

    def red_below():
        _warm(win)
        image = win.viewport.image
        cx, cy = image.width() // 2, image.height() // 2               # отражение — настолько же ниже воды, насколько куб над ней
        return sum(max(0, (color := QColor(image.pixel(x, y))).red() - (color.green() + color.blue()) // 2) for x in range(cx - 60, cx + 60, 2) for y in range(cy + 10, cy + 90, 2))
    seen = red_below()
    win.doc.patch("x", "scene", water, ["components", "Water", "Reflect"], 0.0)
    off = red_below()
    assert seen > off * 2 + 500, (seen, off)
