"""Связь Edge (её 19.12: «Edge как у графов, для UI и в 2д тоже»; «2д линии как связь, или точнее просто вид»):
выделены два объекта — связь сразу от первого ко второму; в сцене это линия в кадре, на холсте — линия между элементами."""
import pytest
from PyQt6.QtGui import QVector3D

from pg_editor.core import presets
from test_canvas import page, put, settled                      # noqa: F401
from test_engine import built, wait
from test_input import live                                      # noqa: F401
from test_play import game                                       # noqa: F401
from test_tools import screen

RED = "#ff2020"


def _red_at(win, place):
    """Вокруг точки мира в кадре «Сцены» — красная линия."""
    point = screen(win, QVector3D(*place))
    colors = [win.viewport.image.pixelColor(int(point.x()) + dx, int(point.y()) + dy) for dx in range(-2, 3) for dy in range(-2, 3)]
    return max(color.red() - color.green() for color in colors) > 100


@built
@pytest.mark.parametrize("shape", ["Curve", "Angled"])
def test_edge_between_two_selected_objects_is_drawn_and_follows_them(live, shape):      # noqa: F811
    win = live
    win.resize(1200, 800)
    win.show()
    win.tabs.setCurrentWidget(win.scene_page)
    cards = []
    for place in ([-3, -1, 0], [3, 1, 0]):
        card = presets.create(win.doc, "sprite")
        win.doc.patch("x", "scene", card, ["components", "Transform", "Position"], place)
        win.doc.patch("x", "scene", card, ["components", "SpriteRenderer", "Color"], "#3060c0")
        cards.append(card)
    win.doc.select("scene", cards)
    edge = presets.create(win.doc, "edge")
    values = win.doc.data["scene"][edge]["components"]["Edge"]
    assert (values["From"], values["To"]) == tuple(cards)
    for name, value in (("Color", RED), ("Width", 12.0), ("Shape", shape)):
        win.doc.patch("x", "scene", edge, ["components", "Edge", name], value)
    win.doc.select("scene", [])
    win.viewport.look_from("2d")
    win.viewport.camera.target = QVector3D(0, 0, 0)
    win.viewport.camera.distance = 8
    # середина у обеих форм — между картами; у Angled ещё и колено (-1.5, -1), а у прямой там пусто
    wait(lambda: win.viewport.image is not None and _red_at(win, (0, 0, 0)) and _red_at(win, (-1.5, -1, 0)) == (shape == "Angled"), 120000)
    # потащили карту — связь пошла за ней
    win.doc.patch("x", "scene", cards[1], ["components", "Transform", "Position"], [3, 3, 0])
    now, before = {"Curve": ((0, 1, 0), (0, 0, 0)), "Angled": ((1.5, 3, 0), (1.5, 1, 0))}[shape]      # у ломаной верх ушёл с y 1 на 3
    wait(lambda: _red_at(win, now) and not _red_at(win, before), 60000)
    # обратная проверка: без To линии нет
    win.doc.patch("x", "scene", edge, ["components", "Edge", "To"], "")
    wait(lambda: not _red_at(win, now), 60000)


def _edge_strokes(page):
    """Отрезки связи на холсте: полоски цвета RED, повёрнутые вдоль линии."""
    view = page.window().extensions.windows.views["builtin:canvas"]
    return [draw for draw in view.picture.draws if draw.get("turn") and draw["color"][0] > .9 and draw["color"][1] < .2]


@built
def test_edge_inside_canvas_links_two_elements(page):                                   # noqa: F811
    doc = page.doc
    left = put(page, "ui_image", 300, 300, 200, 100)
    right = put(page, "ui_image", 900, 600, 200, 100)
    doc.select("scene", [left, right])
    edge = presets.create(doc, "ui_edge")
    assert doc.data["scene"][edge]["parent"] == doc.data["scene"][left]["parent"]
    doc.patch("x", "scene", edge, ["components", "Edge", "Color"], RED)
    settled(page)
    wait(lambda: len(_edge_strokes(page)) > 10, 30000)
    # линия идёт от правого края левого элемента к левому краю правого
    xs = [draw["box"][0] + draw["box"][2] / 2 for draw in _edge_strokes(page)]
    span = max(xs) - min(xs)
    doc.patch("x", "scene", edge, ["components", "Edge", "To"], "")
    settled(page)
    wait(lambda: not _edge_strokes(page), 30000)
    assert span > 100
