"""Зоны света и темноты (LightZone) — в игре, а не только в редакторе (её идея 07.12, LIGHTING.md «Зоны»).
Проверка её путём: «Играть», в кадре земля; Создать → Darkness Zone — темнеет, Light Zone — светлеет."""
from pg_editor.core import presets
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401


def ground(image):
    """Средняя яркость земли под камерой: нижняя треть кадра, середина."""
    total, count = 0.0, 0
    for y in range(image.height() * 2 // 3, image.height(), 6):
        for x in range(image.width() // 3, image.width() * 2 // 3, 6):
            color = image.pixelColor(x, y)
            total += color.red() + color.green() + color.blue()
            count += 1
    return total / count / 3


def blueness(image):
    color = image.pixelColor(image.width() // 2, image.height() * 5 // 6)
    return color.blue() - color.red()


@built
def test_light_and_darkness_zones_change_the_game_frame(game):         # noqa: F811
    win = game
    for key in [key for key, item in win.doc.data["scene"].items() if item["name"] == "Pony"]:
        win.doc.edit("x", "scene", {key: None})
    play(win)
    wait(lambda: win.game_view.image is not None or errors(win), 240000)
    assert win.game_view.image is not None, '\n'.join(text for _level, text in win.lines if 'Exception' in text or 'error' in text.lower())[:3000]
    pause(1500)
    plain, plain_blue = ground(win.game_view.image), blueness(win.game_view.image)
    dark = presets.create(win.doc, "dark_zone")
    win.doc.patch("x", "scene", dark, ["components", "LightZone", "Size"], [40.0, 10.0, 40.0])
    pause(1200)
    darker = ground(win.game_view.image)
    assert darker < plain * .8, (plain, darker)                        # темнота гасит свет
    assert blueness(win.game_view.image) > plain_blue, "темнота окрашена своим цветом"
    win.doc.edit("x", "scene", {dark: None})
    light = presets.create(win.doc, "light_zone")
    win.doc.patch("x", "scene", light, ["components", "LightZone", "Size"], [40.0, 10.0, 40.0])
    pause(1200)
    lighter = ground(win.game_view.image)
    assert lighter > plain * 1.04, (plain, lighter)                    # свет прибавился (светлая земля упирается в тонмаппинг)
    assert blueness(win.game_view.image) < plain_blue - 5, "свет зоны тёплый: синего меньше, чем было"
    win.doc.edit("x", "scene", {light: None})
    pause(1200)
    assert abs(ground(win.game_view.image) - plain) < plain * .05     # зону убрали — как было
    assert not errors(win), errors(win)
    win.play.stop()
