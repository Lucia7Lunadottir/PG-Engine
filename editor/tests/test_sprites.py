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
    game.doc.reset(_still_camera_2d(game))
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


def _still_camera_2d(game):
    """Шаблон 2D без камеры за героем: камера стоит, и видно, кто куда сдвинулся."""
    scene = presets.starter(game.doc, "2d")
    scene["scene"] = {key: item for key, item in scene["scene"].items() if item["name"] != "2D Follow Camera"}
    return scene


def _blue_place(image):
    """Середина синих точек (герой 2D) в долях кадра (x слева, y сверху); None — героя не видно."""
    points = [(x, y) for x in range(0, image.width(), 3) for y in range(0, image.height(), 3)
              if (lambda c: c.blue() > 200 and 120 < c.red() < 170 and 150 < c.green() < 200)(image.pixelColor(x, y))]
    if not points:
        return None
    return sum(x for x, _ in points) / len(points) / image.width(), sum(y for _, y in points) / len(points) / image.height()


@built
@pytest.mark.parametrize("key", ["Right", "Space", None])
def test_platformer_hero_runs_and_jumps(game, key):        # noqa: F811
    """Шаблон 2D: герой-платформер. Стрелка вправо — бежит вправо, пробел — подпрыгивает, ничего — стоит."""
    from PyQt6.QtCore import Qt
    from PyQt6.QtTest import QTest
    game.doc.reset(_still_camera_2d(game))
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None and _blue_place(view.image) is not None, 20000)
    pause(1500)                                                  # долетел до земли
    start = _blue_place(view.image)
    view.setFocus()
    highest = start[1]
    if key:
        QTest.keyPress(view, getattr(Qt.Key, "Key_" + key))
        for _ in range(12):
            pause(50)
            highest = min(highest, _blue_place(view.image)[1])
        QTest.keyRelease(view, getattr(Qt.Key, "Key_" + key)) if key == "Space" else None
    pause(500)
    if key == "Right":
        QTest.keyRelease(view, Qt.Key.Key_Right)
    end = _blue_place(view.image)
    assert not errors(game), errors(game)
    moved, jumped = end[0] - start[0], start[1] - highest
    # кадр шириной ~17,8 м: за ~1,1 с на 6 м/с — треть кадра вправо; прыжок 2,5 м — четверть кадра по высоте
    if key == "Right":
        assert moved > .15 and jumped < .03, (moved, jumped)
    elif key == "Space":
        assert abs(moved) < .02 and jumped > .08, (moved, jumped)
    else:
        assert abs(moved) < .01 and jumped < .01, (moved, jumped)


@built
@pytest.mark.parametrize("key", ["Up", None])
def test_top_down_hero_walks_without_falling(game, key):        # noqa: F811
    """Герой с видом сверху: без тяжести висит на месте; стрелка вверх — идёт вверх."""
    from PyQt6.QtCore import Qt
    from PyQt6.QtTest import QTest
    _two_d(game)
    game.doc.select("scene", [])
    from pg_editor.core.presets import create
    create(game.doc, "hero_top_down")
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None and _blue_place(view.image) is not None, 20000)
    pause(800)
    start = _blue_place(view.image)
    view.setFocus()
    if key:
        QTest.keyPress(view, Qt.Key.Key_Up)
    pause(800)
    if key:
        QTest.keyRelease(view, Qt.Key.Key_Up)
    end = _blue_place(view.image)
    assert not errors(game), errors(game)
    # 5 м/с за 0,8 с — 4 м из 10 м высоты кадра
    assert (start[1] - end[1] > .2) if key else abs(start[1] - end[1]) < .01, (start, end)


@built
def test_follow_camera_2d_keeps_the_hero_in_frame(game):        # noqa: F811
    """Полный шаблон 2D: камера за героем. Герой бежит вправо, а в кадре остаётся у середины (без неё — уезжает на треть)."""
    from PyQt6.QtCore import Qt
    from PyQt6.QtTest import QTest
    game.doc.reset(presets.starter(game.doc, "2d"))
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None and _blue_place(view.image) is not None, 20000)
    pause(1500)
    start = _blue_place(view.image)
    view.setFocus()
    QTest.keyPress(view, Qt.Key.Key_Right)
    pause(1100)
    QTest.keyRelease(view, Qt.Key.Key_Right)
    pause(1000)                                                  # камера догнала
    end = _blue_place(view.image)
    assert not errors(game), errors(game)
    assert abs(end[0] - start[0]) < .06 and abs(start[0] - .5) < .1, (start, end)


@built
@pytest.mark.parametrize("particles", [True, False])
def test_flat_particles_show_in_a_2d_game(game, particles):        # noqa: F811
    """Её 19.12: «система частиц может работать с 2D нормально». Огонь с Flat2D под плоской камерой виден в кадре."""
    data = presets.starter(game.doc, "2d")
    data["scene"] = {entity_id: item for entity_id, item in data["scene"].items() if "SpriteRenderer" not in item["components"]}
    if particles:
        fire = presets.make(game.doc, "empty")
        fire["components"]["Transform"]["Position"] = [0, -1, 0]
        fire["components"]["ParticleSystem"] = {"Flat2D": True, "Rate": 120, "Speed": 2, "StartSize": 0.6}
        data["scene"][presets.new_id()] = fire
    game.doc.reset(data)
    play(game)
    image = _frame(game)
    assert not errors(game), errors(game)
    warm = _share(image, lambda c: min(c.red(), c.green(), c.blue()) > 232)        # частицы белые (без цветов), небо — серо-голубое
    assert (warm > .002) if particles else (warm < .0005), warm
