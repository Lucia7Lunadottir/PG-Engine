"""Рябь на воде от тех, кто в ней (её 17.12: «реальная вода — реагирует на то, что кто-то или что-то в воде, всплески»):
куб проходит сквозь воду — за ним круги и след; спокойная вода без него ровная. Water/WaterRipples.cs, шейдер PgRipples."""
import os

from PyQt6.QtGui import QColor, QVector3D

from test_engine import built
from test_input import live                                      # noqa: F401
from test_play import pause
from test_tools import place
from test_water import _warm


def _calm_waves(win, water):
    """Свои синусоидные волны и рябь воды — в ноль: видно только то, что сделали предметы."""
    for name in ("WaveHeight", "Ripples", "Caustics", "FoamWidth"):
        win.doc.patch("x", "scene", water, ["components", "Water", name], 0.0)
    win.doc.patch("x", "scene", water, ["components", "Water", "Clarity"], 0.3)        # мутная: видно поверхность, а не дно


def _difference(image, other):
    """Насколько отличаются два кадра в средней части (сумма разниц яркости по сетке точек)."""
    width, height = image.width(), image.height()
    return sum(abs(QColor(image.pixel(x, y)).lightness() - QColor(other.pixel(x, y)).lightness())
               for x in range(width // 4, 3 * width // 4, 4) for y in range(height // 4, 3 * height // 4, 4))


@built
def test_a_thing_moving_through_water_leaves_ripples(live):      # noqa: F811
    win = live
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    bottom = place(win, "cube", 0, -3, 0)
    win.doc.patch("x", "scene", bottom, ["components", "Transform", "Scale"], [60, 1, 60])
    win.create("water")
    water = win.doc.selection["scene"][-1]
    win.doc.patch("x", "scene", water, ["components", "Transform", "Scale"], [4, 1, 4])
    _calm_waves(win, water)
    boat = place(win, "cube", -6, 0, 0)
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(0, 0, 0), 20, 35, 12
    _warm(win)
    win.scene_page.clock.set_always(True)
    pause(1500)
    calm = win.viewport.image.copy()
    pause(500)
    still = _difference(calm, win.viewport.image.copy())
    for step in range(40):                                        # куб плывёт сквозь воду
        win.doc.patch("x", "scene", boat, ["components", "Transform", "Position"], [-6 + step * 0.3, 0, 0], merge="boat")
        pause(50)
    wake = win.viewport.image.copy()
    pause(1500)
    later = win.viewport.image.copy()                             # круги расходятся и гаснут
    if os.environ.get("PG_SHOT"):
        calm.save(os.environ["PG_SHOT"] + "-calm.png")
        wake.save(os.environ["PG_SHOT"] + "-wake.png")
        later.save(os.environ["PG_SHOT"] + "-later.png")
    moved = _difference(calm, wake)
    win.scene_page.clock.set_always(False)
    assert moved > still * 4 + 2000, (still, moved)


@built
def test_falling_in_splashes(live):                              # noqa: F811
    """Брызги (её 17.12: «брызг должен быть»): куб падает в воду — вверх летят капли (PG_SPLASH_DEBUG пишет их число)."""
    win = live
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    bottom = place(win, "cube", 0, -3, 0)
    win.doc.patch("x", "scene", bottom, ["components", "Transform", "Scale"], [60, 1, 60])
    win.create("water")
    water = win.doc.selection["scene"][-1]
    win.doc.patch("x", "scene", water, ["components", "Transform", "Scale"], [4, 1, 4])
    if os.environ.get("PG_DROPS"):                                # сколько капель в самом сильном всплеске: SplashDrops
        win.doc.patch("x", "scene", water, ["components", "Water", "SplashDrops"], float(os.environ["PG_DROPS"]))
    if os.environ.get("PG_SPLASH_GPU"):                           # брызги на видеокарте
        win.doc.patch("x", "scene", water, ["components", "Water", "SplashOnGpu"], True)
    stone = place(win, "cube", 0, 4, 0)
    win.doc.select("scene", [])
    cam = win.viewport.camera
    cam.target, cam.yaw, cam.pitch, cam.distance = QVector3D(0, 0.5, 0), 20, 15, 9
    _warm(win)
    win.scene_page.clock.set_always(True)
    pause(500)
    shots = os.environ.get("PG_SHOT")
    for step in range(12):                                        # падает: 0,6 м за 50 мс — 12 м/с
        win.doc.patch("x", "scene", stone, ["components", "Transform", "Position"], [0, 4 - step * 0.6, 0], merge="stone")
        pause(50)
        if shots and step in (7, 9, 11):
            win.viewport.image.save(f"{shots}-splash-{step}.png")
    pause(int(os.environ.get("PG_SPLASH_WAIT", 1500)))            # капли в воздухе: кадры успевают нарисоваться
    if shots:
        win.viewport.image.save(f"{shots}-splash-after.png")
    win.scene_page.clock.set_always(False)


def _wake_after_a_boat(win, quality):
    """Качество воды из «Настроек» → куб проплывает сквозь воду: насколько изменилась вода (и насколько — сама по себе)."""
    win.resize(900, 600)
    win.tabs.setCurrentWidget(win.scene_page)
    bottom = place(win, "cube", 0, -3, 0)
    win.doc.patch("x", "scene", bottom, ["components", "Transform", "Scale"], [60, 1, 60])
    win.create("water")
    water = win.doc.selection["scene"][-1]
    win.doc.patch("x", "scene", water, ["components", "Transform", "Scale"], [4, 1, 4])
    _calm_waves(win, water)
    boat = place(win, "cube", -6, 0, 0)
    win.doc.select("scene", [])
    camera = win.viewport.camera
    camera.target, camera.yaw, camera.pitch, camera.distance = QVector3D(0, 0, 0), 20, 35, 12
    _warm(win)
    win.engine.send(type="settings", settings={"Quality": {"Water": quality}})   # после прогрева: редактор шлёт свои настройки при открытии
    win.scene_page.clock.set_always(True)
    pause(1500)
    calm = win.viewport.image.copy()
    pause(500)
    still = _difference(calm, win.viewport.image.copy())
    for step in range(40):
        win.doc.patch("x", "scene", boat, ["components", "Transform", "Position"], [-6 + step * 0.3, 0, 0], merge="boat")
        pause(50)
    win.doc.patch("x", "scene", boat, ["components", "Transform", "Position"], [-6, 0, 0], merge="back")   # куба в кадре нет: видна только вода
    pause(300)
    moved = _difference(calm, win.viewport.image.copy())
    win.scene_page.clock.set_always(False)
    win.engine.send(type="settings", settings={"Quality": {}})
    return still, moved


@built
def test_low_water_quality_stays_smooth(live):                   # noqa: F811
    """18.12 её настройки: «Качество воды» низкое — вода гладкая, проплывший куб ряби не оставляет."""
    still, moved = _wake_after_a_boat(live, "Low")
    assert moved < still * 4 + 2000, (still, moved)


@built
def test_medium_water_quality_still_ripples(live):               # noqa: F811
    """Обратная сторона: «Среднее» — рябь есть (без брызг)."""
    still, moved = _wake_after_a_boat(live, "Medium")
    assert moved > still * 4 + 2000, (still, moved)
