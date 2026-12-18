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


def _orange_height(image):
    """Средняя строка оранжевых точек (ящик 2D) сверху вниз в долях кадра; None — ящика не видно."""
    rows = [y for x in range(0, image.width(), 4) for y in range(0, image.height(), 4)
            if (lambda c: c.red() > 180 and 110 < c.green() < 200 and c.blue() < 130)(image.pixelColor(x, y))]
    return sum(rows) / len(rows) / image.height() if rows else None


@built
@pytest.mark.parametrize("gravity", [1.0, 0.0])
def test_box_2d_falls_onto_ground_2d(game, gravity):        # noqa: F811
    """Шаблон 2D: ящик с Rigidbody2D падает на землю с Collider2D; при GravityScale 0 висит."""
    game.doc.reset(presets.starter(game.doc, "2d"))
    box = next(entity_id for entity_id, item in game.doc.data["scene"].items() if "Rigidbody2D" in item["components"])
    game.doc.patch("x", "scene", box, ["components", "Rigidbody2D", "GravityScale"], gravity)
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None and _orange_height(view.image) is not None, 20000)
    start = _orange_height(view.image)
    pause(2500)
    end = _orange_height(view.image)
    assert not errors(game), errors(game)
    # кадр 10 м по высоте: ящик с высоты 1 м ложится на землю у −2,5 м — ниже на 3,5 м, ~35 % кадра
    assert (end - start > .2) if gravity else abs(end - start) < .02, (start, end)


@built
@pytest.mark.parametrize("playing", [True, False])
def test_sprite_animation_walks_through_the_sheet(game, tmp_path, playing):        # noqa: F811
    """Лист 2 × 1: левая клетка красная, правая синяя. Два кадра в секунду — в центре кадра то красное, то синее."""
    from PyQt6.QtGui import QPainter
    sheet = QImage(64, 32, QImage.Format.Format_ARGB32)
    painter = QPainter(sheet)
    painter.fillRect(0, 0, 32, 32, QColor("#ff0000"))
    painter.fillRect(32, 0, 32, 32, QColor("#0000ff"))
    painter.end()
    sheet.save(str(tmp_path / "Sheet.png"))
    _two_d(game)
    sprite = _sprite(game, "Sheet.png", [0, 0, 0])
    game.doc.select("scene", [sprite])
    game.inspector.add_component("SpriteAnimation")
    for field, value in (("Columns", 2), ("FramesPerSecond", 2.0), ("Playing", playing)):
        game.doc.patch("x", "scene", sprite, ["components", "SpriteAnimation", field], value)
    play(game)
    _frame(game)
    seen = set()
    for _ in range(10):
        image = game.game_view.image
        middle = image.pixelColor(image.width() // 2, image.height() // 2)
        seen.add("red" if _red(middle) else "blue" if _blue(middle) else middle.name())
        pause(170)
    assert not errors(game), errors(game)
    assert seen == ({"red", "blue"} if playing else {"red"}), seen
