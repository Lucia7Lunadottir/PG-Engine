"""Кости 2D и скиннинг (её 19.12: «знаю, есть 2д кости и скиннинг»): кости рисуют мышью в окне «Кости спрайта»
по картинке, цепочкой; повернула кость — картинка в кадре гнётся за ней. Без SpriteSkin картинка остаётся ровной."""
import math

import pytest
from PyQt6.QtCore import Qt
from PyQt6.QtGui import QImage, QVector3D

from helpers import run
from pg_editor.app.sprite_bones import Pose
from pg_editor.core import presets
from test_engine import built, wait
from test_input import live                                      # noqa: F401
from test_play import pause
from test_tools import screen

VIEW = "builtin:bones"


def test_pose_inside_undoes_then():
    parent = Pose(1, 2, 30)
    child = Pose(.5, -.25, 45)
    world = parent.then(child)
    assert [round(value, 5) for value in parent.inside(world.x, world.y, world.angle)] == [.5, -.25, 45]
    assert math.isclose(world.angle, 75)


def _strip(folder):
    """Красная полоса 128 × 32: при 32 пикселях на метр — 4 × 1 метра, опора в середине."""
    strip = QImage(128, 32, QImage.Format.Format_ARGB32)
    strip.fill(Qt.GlobalColor.red)
    strip.save(str(folder / "Strip.png"))
    return "Strip.png"


def _drag(win, view, start, end):
    view.said.emit({"type": "mouse", "x": start[0], "y": start[1], "held": False})
    view.said.emit({"type": "mouse", "x": start[0], "y": start[1], "held": True})
    for step in range(1, 5):
        view.said.emit({"type": "mouse", "x": start[0] + (end[0] - start[0]) * step / 4, "y": start[1] + (end[1] - start[1]) * step / 4, "held": True})
    view.said.emit({"type": "mouse", "x": end[0], "y": end[1], "held": False})
    wait(lambda: not win.extensions.busy, 20000)


def _red_at(win, place):
    """Вокруг точки мира в кадре «Сцены» — красная полоса (а не серое небо)."""
    point = screen(win, QVector3D(*place))
    colors = [win.viewport.image.pixelColor(int(point.x()) + dx, int(point.y()) + dy) for dx in range(-4, 5, 2) for dy in range(-4, 5, 2)]
    return sum(color.red() - color.green() for color in colors) / len(colors) > 60


def _straight(win):
    return _red_at(win, (1.5, 0, 0)) and not _red_at(win, (0, 1.5, 0))


def _bones(win):
    return {key: item for key, item in win.doc.data["scene"].items() if "Bone2D" in item["components"]}


@built
@pytest.mark.parametrize("skinned", [True, False])
def test_bones_drawn_in_the_window_bend_the_sprite(live, tmp_path, skinned):          # noqa: F811
    win = live
    win.resize(1200, 800)
    win.show()
    win.tabs.setCurrentWidget(win.scene_page)
    picture = _strip(tmp_path)
    for key, item in list(win.doc.data["scene"].items()):
        if "MeshRenderer" in item["components"]:
            win.doc.edit("x", "scene", {key: None})
    sprite = presets.create(win.doc, "skinned_sprite")
    for name, value in (("Sprite", picture), ("PixelsPerUnit", 32)):
        win.doc.patch("x", "scene", sprite, ["components", "SpriteRenderer", name], value)
    run(win, "bones_open", id=sprite)
    view = win.extensions.windows.views[VIEW]
    assert win.extensions.windows.dialogs["bones"].isVisible()
    wait(lambda: any((draw.get("image") or "").endswith("Strip.png") for draw in view.picture.draws), 30000)
    pause(500)                                                  # окно только что появилось: даём ему разложиться, как человеку
    shown = next(draw["box"] for draw in view.picture.draws if (draw.get("image") or "").endswith("Strip.png"))
    fit = shown[2] / 128

    def at(x, y):
        return shown[0] + x * fit, shown[1] + y * fit

    _drag(win, view, at(2, 16), at(64, 16))
    wait(lambda: len(_bones(win)) == 1, 20000)
    _drag(win, view, at(64, 16), at(126, 16))                   # следующая растёт от выбранной — от первой
    wait(lambda: len(_bones(win)) == 2, 20000)
    bones = _bones(win)
    first, second = sorted(bones, key=lambda key: bones[key]["components"]["Bone2D"]["RestPosition"][0])
    assert bones[first]["parent"] == sprite and bones[second]["parent"] == first
    rest = bones[second]["components"]["Bone2D"]
    assert [round(value, 2) for value in rest["RestPosition"]] == [0, 0] and abs(rest["RestAngle"]) < .5 and abs(rest["Length"] - 1.94) < .05
    assert [round(value, 2) for value in bones[second]["components"]["Transform"]["Position"]] == [1.94, 0, 0]
    if not skinned:
        run(win, "remove_component", id=sprite, component="SpriteSkin")
    win.doc.select("scene", [])
    win.viewport.look_from("2d")
    win.viewport.camera.target = QVector3D(0, 0, 0)
    win.viewport.camera.distance = 8
    wait(lambda: win.viewport.image is not None and _straight(win), 120000)
    # правая кость встала вверх: правая половина полосы — над серединой (со SpriteSkin) или осталась на месте (без него)
    win.doc.patch("x", "scene", second, ["components", "Transform", "Rotation"], [0, 0, 90])
    if skinned:
        wait(lambda: _red_at(win, (0, 1.5, 0)) and not _red_at(win, (1.5, 0, 0)), 60000)
    else:
        pause(3000)
        assert _straight(win)
    if skinned:
        # «Вернуть позу покоя» — снова ровно; Ctrl+Z — опять согнута
        win.doc.select("scene", [sprite])
        assert run(win, "bones_reset") == 2
        assert _bones(win)[second]["components"]["Transform"]["Rotation"] == [0, 0, 0]
        win.doc.select("scene", [])
        wait(lambda: _straight(win), 60000)
        win.doc.undo.undo()
        assert _bones(win)[second]["components"]["Transform"]["Rotation"] == [0, 0, 90]
