"""Её слова 10.12: «проблема слишком тёмного фона», «у Catppuccin Mocha всё ок». Фон редактора не темнее, чем у Mocha."""
from equestria_kit import palette, themes

from pg_editor.app.editor_theme import BACKGROUNDS, lifted


def test_dark_character_backgrounds_are_lifted_to_mocha_and_keep_their_text():
    mocha = themes.fallback_colors()
    sunset = {**mocha, "crust": "#100b0c", "mantle": "#171012", "base": "#1d1416", "surface0": "#2b1d20", "surface1": "#38262a",
              "surface2": "#4c3338", "text": "#fbeeea", "accent": "#e0634f"}
    soft = lifted(sunset)
    for role in BACKGROUNDS:
        assert palette.luminance(soft[role]) >= palette.luminance(mocha[role]) * .98, role
        assert palette.luminance(soft[role]) > palette.luminance(sunset[role]), role       # и правда светлее
    assert (soft["text"], soft["accent"]) == (sunset["text"], sunset["accent"])


def test_mocha_and_light_themes_stay_as_they_are():
    mocha = themes.fallback_colors()
    assert lifted(mocha) == mocha
    light = {**mocha, "base": "#f4efe8", "mantle": "#ece6de", "crust": "#e2dbd2", "text": "#2a2420"}
    assert lifted(light) == light


def test_splash_takes_its_colours_from_the_theme():
    """Её просьба 10.12: заставка — в цветах темы; без темы — прежние фиолетовый с золотом."""
    from pg_editor.app.splash import Splash
    theme = {"crust": "#111111", "surface0": "#222222", "accent": "#ffcf33", "accent2": "#ff5a4a", "text": "#fbeeea", "subtext": "#d0aeab"}
    colours = Splash(theme).colors
    assert (colours["bar"].name(), colours["glow"].name(), colours["title"].name(), colours["dark"].name()) == ("#ffcf33", "#ff5a4a", "#fbeeea", "#111111")
    assert Splash().colors["bar"].name() == "#ffd000"
    green = Splash({**theme, "accent": "#5cc98b", "accent2": "#f69696"}).colors          # Canterlot: главный цвет — зелёный, а не второй розовый
    assert green["glow"].name() == "#5cc98b"


def test_logo_hexagon_takes_the_theme_colour():
    """Её 10.12: «фон картинки чисто перекрасить можно?» — фиолетовое лого цветом темы, кольцо и звезда как были."""
    from PyQt6.QtGui import QPixmap
    from pg_editor.app.logo_colors import recoloured
    from pg_editor.app.splash import LOGO
    logo = QPixmap(str(LOGO))
    new = recoloured(logo, "#ff5a4a").toImage()
    old = logo.toImage()
    hexagon = next((x, 256) for x in range(40, 200) if old.pixelColor(x, 256).name() == "#8243c7")
    star = next((256, y) for y in range(150, 360) if old.pixelColor(256, y).name() == "#ffd100")
    assert new.pixelColor(*hexagon).name() == "#ff5a4a" and new.pixelColor(*star).name() == "#ffd100"


def test_app_icon_takes_the_theme_colour():
    """Её 10.12: «и значок тоже перекрась» — значок окна в цвете темы, без темы — как в файле."""
    from pg_editor.app.splash import app_icon
    coloured = app_icon({"accent": "#ff5a4a", "accent2": "#5cc98b"}).pixmap(64, 64).toImage()
    plain = app_icon().pixmap(64, 64).toImage()
    assert coloured.pixelColor(8, 32).name() == "#ff5a4a" and plain.pixelColor(8, 32).name() == "#8243c7"
