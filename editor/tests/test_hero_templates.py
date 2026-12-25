"""Шаблоны «3D от третьего лица» и «3D от первого лица»: её 19.12 — «использовать пони сразу, а не капсулу», «возьми
пока что Pony». Проверка её путём: проект из лаунчера, «Играть», клавиша W."""
import pytest
from PyQt6.QtCore import Qt
from PyQt6.QtTest import QTest

from pg_editor.core.log import log
from test_card_templates import Catch
from test_engine import built, wait
from test_play import build, errors, game, pause, play                 # noqa: F401


def pony_pixels(image):
    """Сколько в кадре пикселей Pony: она белая (базовая модель, без раскраски персонажа) — светлая и без оттенка,
    не трава, не голубое небо, не сиреневый куб."""
    count = 0
    for y in range(0, image.height(), 4):
        for x in range(0, image.width(), 4):
            color = image.pixelColor(x, y)
            red, green, blue = color.red(), color.green(), color.blue()
            if min(red, green, blue) > 170 and max(red, green, blue) - min(red, green, blue) < 30:
                count += 1
    return count


def cube_pixels(image):
    """Сколько в кадре сиреневых кубов шаблона."""
    count = 0
    for y in range(0, image.height(), 4):
        for x in range(0, image.width(), 4):
            color = image.pixelColor(x, y)
            if color.blue() > color.green() + 30 and color.red() > color.green() + 15:
                count += 1
    return count


@built
@pytest.mark.parametrize("template", ["3d_third_person", "3d_first_person"])
def test_hero_templates_start_with_pony_who_walks(win, tmp_path, monkeypatch, template):
    told, win.lines = [], []
    handler = Catch(win.lines)
    log.addHandler(handler)
    for kind in ("information", "warning", "critical"):
        monkeypatch.setattr(f"pg_editor.app.workspace.QMessageBox.{kind}", lambda *arguments: told.append(arguments[-1]))
    win.resize(1280, 800)
    win.show()
    project = tmp_path / "Game"
    project.mkdir()
    win.workspace.make_project(project, template=template)
    assert not told, told
    assert (project / "Models" / "Pony" / "Pony.glb").is_file() and (project / "Textures" / "Pony" / "Body.png").is_file()
    hero = next(item for item in win.doc.data["scene"].values() if item["name"] == "Pony")
    assert hero["components"]["MeshRenderer"]["Model"] == "Models/Pony/Pony.glb"
    assert hero["components"]["Animator"]["Controller"] == "Animations/V3/Pony.pgcontroller"      # её анимации аликорна
    assert (project / "Animations" / "V3" / "Walking v3.anim").is_file()
    build(win)
    assert not errors(win), errors(win)
    win.play.toggle()
    wait(lambda: win.play.playing and win.game_view.image is not None, 60000)
    wait(lambda: pony_pixels(win.game_view.image) > 0 or "first" in template, 30000)
    pause(3000)
    view = win.game_view
    view.image.save(str(tmp_path / "start.png"))
    first = "first" in template
    if not first:
        assert pony_pixels(view.image) > 100, pony_pixels(view.image)          # Pony в кадре, а не капсула
    cubes = cube_pixels(view.image)
    QTest.keyPress(view, Qt.Key.Key_W)
    pause(300 if first else 600)
    view.image.save(str(tmp_path / "walking.png"))
    pause(300 if first else 600)                                # от первого лица — пока кубы ещё впереди
    QTest.keyRelease(view, Qt.Key.Key_W)
    pause(500)
    view.image.save(str(tmp_path / "walked.png"))
    if first:
        assert cube_pixels(view.image) > cubes * 1.3, (cubes, cube_pixels(view.image))     # подошла к кубам
    else:
        assert pony_pixels(view.image) > 100, pony_pixels(view.image)          # камера идёт за ней
    assert not errors(win), errors(win)
    win.play.stop()
    log.removeHandler(handler)


@built
def test_pony_from_create_menu_is_pony_not_a_capsule(game, tmp_path):      # noqa: F811
    """Её 19.12: «я создала объект пони, это всё ещё Capsule». Создать → Пони в открытом проекте: модель Pony, файлы
    в проекте; герои из меню — тоже."""
    win = game
    old = [key for key, item in win.doc.data["scene"].items() if item["name"] == "Pony"]
    win.doc.edit("x", "scene", {key: None for key in old})                 # капсула прежнего шаблона мешала бы кадру
    win.create("pony")
    pony = next(item for item in win.doc.data["scene"].values() if item["name"] == "Pony")
    assert pony["components"]["MeshRenderer"]["Model"] == "Models/Pony/Pony.glb", pony["components"]["MeshRenderer"]
    assert (tmp_path / "Models" / "Pony" / "Pony.glb").is_file() and (tmp_path / "Animations" / "V3" / "Pony.pgcontroller").is_file()
    win.create("hero3")
    hero = next(item for item in win.doc.data["scene"].values() if "ThirdPersonMovement" in item["components"])
    assert hero["components"]["MeshRenderer"]["Model"] == "Models/Pony/Pony.glb" and "FlyController" in hero["components"]
    win.doc.edit("x", "scene", {key: None for key, item in win.doc.data["scene"].items() if "ThirdPersonMovement" in item["components"]})
    play(win)
    wait(lambda: pony_pixels(win.game_view.image) > 100 or errors(win), 30000)
    win.game_view.image.save(str(tmp_path / "pony.png"))
    assert pony_pixels(win.game_view.image) > 100, pony_pixels(win.game_view.image)     # в кадре Pony, а не капсула
    assert not errors(win), errors(win)
    win.play.stop()
