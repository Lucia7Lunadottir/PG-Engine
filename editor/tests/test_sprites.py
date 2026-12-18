"""2D: спрайты (SpriteRenderer) и ортокамера: кто впереди — по SortingOrder, далёкое не мельчает."""
import pytest
from PyQt6.QtGui import QColor, QImage

from pg_editor.core import presets
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401


def _picture(folder, name, color):
    image = QImage(32, 32, QImage.Format.Format_ARGB32)
    image.fill(QColor(color))
    image.save(str(folder / name))
    return name


def _share(image, test):
    points = [image.pixelColor(x, y) for x in range(0, image.width(), 6) for y in range(0, image.height(), 6)]
    return sum(test(color) for color in points) / max(1, len(points))


def _red(color):
    return color.red() > 150 and color.green() < 90 and color.blue() < 90


def _blue(color):
    return color.blue() > 150 and color.red() < 90 and color.green() < 120


def _two_d(game):
    """Сцена 2D-шаблона без спрайта: камера 2D и небо."""
    data = presets.starter(game.doc, "2d")
    data["scene"] = {entity_id: item for entity_id, item in data["scene"].items() if "SpriteRenderer" not in item["components"]}
    game.doc.reset(data)


def _sprite(game, picture, position, order=0):
    sprite = presets.create(game.doc, "sprite")
    game.doc.patch("x", "scene", sprite, ["components", "Transform", "Position"], position)
    for field, value in (("Sprite", picture), ("PixelsPerUnit", 8.0), ("SortingOrder", order)):
        game.doc.patch("x", "scene", sprite, ["components", "SpriteRenderer", field], value)
    return sprite


def _frame(game):
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(800)
    return view.image


@built
@pytest.mark.parametrize("red_first", [True, False])
def test_sorting_order_decides_who_is_in_front(game, tmp_path, red_first):        # noqa: F811
    _two_d(game)
    red, blue = _picture(tmp_path, "Red.png", "#ff0000"), _picture(tmp_path, "Blue.png", "#0000ff")
    _sprite(game, red, [0, 0, 0], 2 if red_first else 1)
    _sprite(game, blue, [0, 0, 0], 1 if red_first else 2)
    play(game)
    image = _frame(game)
    assert not errors(game), errors(game)
    middle = image.pixelColor(image.width() // 2, image.height() // 2)
    assert (_red if red_first else _blue)(middle), middle.name()


@built
@pytest.mark.parametrize("depth, flat", [(0, True), (-40, True), (-40, False)])
def test_orthographic_camera_keeps_far_sprites_the_same_size(game, tmp_path, depth, flat):        # noqa: F811
    _two_d(game)
    camera = next(entity_id for entity_id, item in game.doc.data["scene"].items() if "Camera" in item["components"])
    game.doc.patch("x", "scene", camera, ["components", "Camera", "Orthographic"], flat)
    _sprite(game, _picture(tmp_path, "Red.png", "#ff0000"), [0, 0, depth])
    play(game)
    image = _frame(game)
    assert not errors(game), errors(game)
    share = _share(image, _red)
    # спрайт 4×4 м в кадре высотой 10 м (OrthographicSize 5): 16 / (10 · 10 · 16/9) ≈ 9 % кадра — на любой глубине.
    # С перспективой в 50 м от камеры он мельчает
    assert (.06 < share < .12) if flat else share < .03, share
