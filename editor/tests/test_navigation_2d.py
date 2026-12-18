"""2D-навигация в идущей игре: враг вида сбоку прыгает на уступ к герою, враг вида сверху обходит стену."""
import pytest

from pg_editor.core import presets
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401


def _red(color):
    return color.red() > 200 and 110 < color.green() < 165 and 130 < color.blue() < 175


def _place(image):
    """Середина красных точек (враг) в метрах мира: кадр 2D-камеры в (0, 0) высотой 10 м. None — врага не видно."""
    points = [(x, y) for x in range(0, image.width(), 3) for y in range(0, image.height(), 3) if _red(image.pixelColor(x, y))]
    if not points:
        return None
    metres = 10 / image.height()
    x = sum(point[0] for point in points) / len(points)
    y = sum(point[1] for point in points) / len(points)
    return (x - image.width() / 2) * metres, (image.height() / 2 - y) * metres


def _scene(game, items):
    """Камера 2D и предметы: (пресет, место, масштаб)."""
    scene = {}
    for order, (preset, position, scale) in enumerate([("camera_2d", [0, 0, 10], None)] + items):
        item = presets.make(game.doc, preset)
        item["order"] = order
        item["components"]["Transform"].update(Position=position, **({"Scale": scale} if scale else {}))
        scene[presets.new_id()] = item
    presets._follow_hero(scene)
    game.doc.reset({"scene": scene})


def _run(game, seconds):
    """Где враг через столько секунд игры; (None, None) — ушёл из кадра."""
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None and _place(view.image) is not None, 120000)        # Play сперва пересобирает изменённый движок
    pause(int(seconds * 1000))
    assert not errors(game), errors(game)
    return _place(view.image) or (None, None)


@built
@pytest.mark.parametrize("ledge, reachable", [(1.5, True), (4.0, False)])
def test_side_view_enemy_jumps_onto_the_ledge_to_the_hero(game, ledge, reachable):        # noqa: F811
    """Земля, справа уступ; герой стоит на уступе. Враг слева бежит к нему и запрыгивает, а на уступ в 4 м — не может."""
    top = -2.5 + ledge
    _scene(game, [("ground_2d", [0, -3, 0], [14, 1, 1]), ("ground_2d", [4.5, -2.5 + ledge / 2, 0], [5, ledge, 1]),
                  ("hero_2d", [5, top + .7, 0], None), ("enemy_2d", [-5, -1.8, 0], None)])
    x, y = _run(game, 7)
    if reachable:
        assert y > top and x > 2, (x, y)
    else:
        assert y < top and 0 < x < 2.2, (x, y)                    # подошёл к стене уступа так близко, как смог


@built
@pytest.mark.parametrize("closed", [False, True])
def test_top_down_enemy_walks_around_the_wall(game, closed):        # noqa: F811
    """Вид сверху: между врагом и героем стена. Враг обходит её и доходит; к герою в закрытой коробке — не доходит."""
    walls = [("ground_2d", [0, 0, 0], [.6, 6, 1])]
    if closed:
        walls = [("ground_2d", [2.5, 0, 0], [.4, 3, 1]), ("ground_2d", [5.5, 0, 0], [.4, 3, 1]),
                 ("ground_2d", [4, 1.5, 0], [3.4, .4, 1]), ("ground_2d", [4, -1.5, 0], [3.4, .4, 1])]
    _scene(game, walls + [("hero_top_down", [4, 0, 0], None), ("enemy_top_down", [-4, 0, 0], None)])
    x, y = _run(game, 7)
    near = ((x - 4) ** 2 + y ** 2) ** .5
    if closed:
        assert not (2.5 < x < 5.5 and abs(y) < 1.5) and near > 1.3, (x, y)        # снаружи коробки, как можно ближе
    else:
        assert near < 1.5, (x, y)                                 # обошёл стену и стоит у героя, не толкая его


@built
@pytest.mark.parametrize("gap, crosses", [(2.5, True), (8.0, False)])
def test_side_view_enemy_jumps_over_a_gap(game, gap, crosses):        # noqa: F811
    """Две площадки с пропастью: через 2,5 м враг перепрыгивает к герою, через 8 м — остаётся на своей и не прыгает вниз."""
    left, right = -gap / 2, gap / 2
    _scene(game, [("ground_2d", [left - 4, -3, 0], [8, 1, 1]), ("ground_2d", [right + 4, -3, 0], [8, 1, 1]),
                  ("hero_2d", [right + 3, -1.8, 0], None), ("enemy_2d", [left - 3, -1.8, 0], None)])
    x, y = _run(game, 7)
    assert y > -2.5, (x, y)                                       # не упал в пропасть
    assert (x > right) if crosses else (left - 1 < x < left + .5), (x, y)        # не перепрыгнуть — дошёл до края и стоит


@built
def test_side_view_enemy_drops_from_a_high_ledge_to_the_hero(game):        # noqa: F811
    """Враг на уступе в 4 м, герой внизу справа: враг спрыгивает с края и подходит к герою."""
    _scene(game, [("ground_2d", [0, -3, 0], [14, 1, 1]), ("ground_2d", [-4.5, -.5, 0], [5, 4, 1]),
                  ("hero_2d", [4, -1.8, 0], None), ("enemy_2d", [-5, 2.2, 0], None)])
    x, y = _run(game, 6)
    assert y < -1 and x > 1.5, (x, y)


@built
@pytest.mark.parametrize("hole", [True, False])
def test_top_down_enemy_finds_the_door_in_a_tile_wall(game, hole):        # noqa: F811
    """Стена из плиток поперёк мира с дверью: враг вида сверху проходит в дверь; без двери — нет."""
    rows = [y for y in range(-30, 30) if not (hole and y in (3, 4))]          # 60 м: обойти за 8 с не успеть
    _scene(game, [("tilemap", [0, 0, 0], None), ("hero_top_down", [4, 0, 0], None), ("enemy_top_down", [-4, 0, 0], None)])
    tiles = next(key for key, item in game.doc.data["scene"].items() if "Tilemap" in item["components"])
    game.doc.patch("x", "scene", tiles, ["components", "Tilemap", "Tiles"], "".join(f"0,{y},0;" for y in rows))
    x, y = _run(game, 8)
    # дверь в 3–4 м над героем: прошёл в неё. Без двери к герою не попал — ушёл в долгий обход за кадр или стоит у стены
    assert (x is not None and x > .5) if hole else (x is None or x < 0), (x, y)


@built
@pytest.mark.parametrize("go", [True, False])
def test_logic_move_to_drives_a_2d_agent(game, tmp_path, go):        # noqa: F811
    """«Логика»: OnStart → MoveTo(Self, (4, 0, 0)) ведёт врага вида сверху (без Follow) в обход стены; без узла стоит."""
    import json
    from test_logic_code import node, wire
    graph = {"s": node("OnStart"), "me": node("Self"), "to": node("Vector3", X=4), "go": node("MoveTo"),
             "1": wire("s", "Do", "go", "Do"), "2": wire("me", "Value", "go", "Target"), "3": wire("to", "Value", "go", "Destination")}
    if not go:
        graph = {"s": node("OnStart")}
    (tmp_path / "Chase.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    page = game.links.logic.page
    game.links.logic.actions.open(tmp_path / "Chase.pglogic")
    game.links.logic.build()
    wait(lambda: "Chase" in page.status, 90000)
    _scene(game, [("ground_2d", [0, 0, 0], [.6, 6, 1]), ("enemy_top_down", [-4, 0, 0], None)])
    enemy = next(key for key, item in game.doc.data["scene"].items() if "NavAgent2D" in item["components"])
    game.doc.select("scene", [enemy])
    game.inspector.show_section("scene")
    game.inspector.add_component("Chase")
    game.doc.select("scene", [])
    x, y = _run(game, 7)
    assert (x > 3 and abs(y) < 1) if go else (x < -3.5), (x, y)
