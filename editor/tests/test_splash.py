"""Заставка перед первой сценой: картинки, GIF, пропуск клавишей. Настройки — страница «Заставка»."""
from pathlib import Path

from PIL import Image
from PyQt6.QtCore import Qt

from pg_editor.core import project_settings
from test_engine import built, wait
from test_input import key
from test_play import errors, game, pause, play                 # noqa: F401


def magenta(image):
    """Сколько точек кадра — фон заставки."""
    return sum((color := image.pixelColor(x, y)).red() > 200 and color.blue() > 200 and color.green() < 60
               for x in range(0, image.width(), 8) for y in range(0, image.height(), 8))


def colour_in_middle(image):
    color = image.pixelColor(image.width() // 2, image.height() // 2)
    return color.red(), color.green(), color.blue()


def splash(win, **values):
    project = win.workspace.project
    settings = project_settings.load(project)
    settings["Splash"].update(Show=True, InEditor=True, Background="#ff00ff", **values)
    project_settings.save(project, settings)


@built
def test_splash_shows_pictures_then_the_scene(game):
    """Сначала фон и картинка, GIF меняет кадры; потом — сцена, и заставка больше не мешает."""
    frames = [Image.new("RGB", (64, 64), colour) for colour in ((0, 255, 0), (0, 0, 255))]
    frames[0].save(Path(game.workspace.project) / "logo.gif", save_all=True, append_images=frames[1:], duration=200, loop=0)
    splash(game, Logos=[{"Image": "logo.gif", "Seconds": 2.5, "Motion": "None", "Size": .5}])
    seen = []
    game.play.toggle()
    wait(lambda: game.play.playing or not game.play.building, 60000)
    wait(lambda: game.game_view.image is not None, 20000)
    game.play.session.frame.connect(lambda image: seen.append(colour_in_middle(image)) if magenta(image) > 50 else None)
    wait(lambda: len(seen) > 30, 20000)
    assert any(green > 150 and blue < 100 for _r, green, blue in seen) and any(blue > 150 and green < 100 for _r, green, blue in seen), seen[:10]   # оба кадра GIF
    wait(lambda: magenta(game.game_view.image) == 0, 20000)          # заставка ушла сама
    assert not errors(game), errors(game)


@built
def test_any_key_skips_splash(game):
    Image.new("RGB", (64, 64), (0, 255, 0)).save(Path(game.workspace.project) / "logo.png")
    splash(game, Logos=[{"Image": "logo.png", "Seconds": 60, "Motion": "Fade", "Size": .5}])
    play(game)
    assert magenta(game.game_view.image) > 50                         # идёт
    pause(500)
    for down in (True, False):
        key(game.game_view, Qt.Key.Key_Space, down, 65)
    wait(lambda: magenta(game.game_view.image) == 0, 10000)
    assert not errors(game), errors(game)


def test_splash_page_in_settings(win):
    from pg_editor.core.settings_pages import GROUPS
    pages = [page.name for group in GROUPS.values() for page in group]
    assert "Splash" in pages
    values = project_settings.load(None)["Splash"]
    assert values["Show"] is False and values["Skip"] is True and values["Logos"] == []


@built
def test_splash_video_after_pictures(game):
    """Её список 09.12: «видео в заставке». После картинки — ролик (красный, потом синий) на весь экран, потом игра."""
    import shutil
    import pytest
    if not shutil.which("ffmpeg"):
        pytest.skip("нет ffmpeg")
    from test_video import make, tone
    project = Path(game.workspace.project)
    Image.new("RGB", (64, 64), (0, 255, 0)).save(project / "logo.png")
    make(project / "intro.mp4", .8)
    splash(game, Logos=[{"Image": "logo.png", "Seconds": .6, "Motion": "None", "Size": .5}], Video="intro.mp4")
    seen = []
    game.play.toggle()
    wait(lambda: game.play.playing or not game.play.building, 60000)
    wait(lambda: game.game_view.image is not None, 20000)
    game.play.session.frame.connect(lambda image: seen.append(tone(image.pixelColor(image.width() // 2, image.height() // 2))))
    wait(lambda: "blue" in seen, 20000)                              # ролик дошёл до синей половины
    wait(lambda: seen[-1] is None and magenta(game.game_view.image) == 0, 20000)       # потом — игра
    assert "red" in seen or seen.index("blue") > 0
    assert not errors(game), errors(game)
