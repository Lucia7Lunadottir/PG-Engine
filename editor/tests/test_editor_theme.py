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
