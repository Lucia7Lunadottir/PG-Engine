"""Дизайнер интерфейса: элементы друг в друге, ряды, якоря."""
import pytest
from PyQt6.QtCore import QPoint, QPointF, Qt

from helpers import drag
from pg_editor.core import ui_layout
from pg_editor.core.sections import SECTIONS
from test_engine import built, wait
from test_play import errors, game, play                         # noqa: F401
from test_ui import color


@pytest.fixture
def page(win):
    win.tabs.setCurrentWidget(win.ui_page)
    return win.ui_page


def put(page, kind, **values):
    i = page.view.add(kind)
    page.view.doc.edit("x", "ui", {i: {**page.view.doc.copy("ui", i), **values}})
    return i


def ui(page):
    return page.view.doc.data["ui"]


def test_new_element_goes_into_selected_empty(page):
    empty = put(page, "Empty", x=100, y=50, w=400, h=400)
    button = put(page, "Button", x=10, y=20)
    other = put(page, "Text")                           # выделена кнопка: текст встаёт рядом с ней
    assert ui(page)[button]["parent"] == ui(page)[other]["parent"] == empty
    assert page.view.rects[button][:2] == (110, 70)
    assert [r.data(0, Qt.ItemDataRole.UserRole) for r in (page.tree.topLevelItem(0), page.tree.topLevelItem(0).child(0))] == [empty, button]


def test_children_follow_dragged_parent(page):
    panel = put(page, "Panel", x=200, y=200)
    child = put(page, "ProgressBar", x=16, y=16)
    item, before = page.view.items_by_id[panel], page.view.rects[child]
    at = page.view.mapFromScene(item.mapToScene(QPointF(160, 150)))
    drag(page.view.viewport(), at, at + QPoint(80, 40))
    after = page.view.rects[child]
    assert after[0] > before[0] and after[1] > before[1] and (ui(page)[child]["x"], ui(page)[child]["y"]) == (16, 16)
    page.view.doc.undo.undo()
    assert page.view.rects[child] == before


def test_left_handle_keeps_right_edge(page):
    panel = put(page, "Panel", x=400, y=200, w=320, h=200)
    item = page.view.items_by_id[panel]
    at = page.view.mapFromScene(item.mapToScene(QPointF(0, 100)))
    drag(page.view.viewport(), at, at - QPoint(60, 0))
    x, y, w, h = page.view.rects[panel]
    assert x < 400 and w > 320 and x + w == 720 and (y, h) == (200, 200)


def test_row_places_children_and_drag_changes_order(page):
    row = put(page, "Empty", x=100, y=100, w=600, h=100, layout="Row", gap=10, padding=20)
    ids = []
    for _ in range(3):
        page.view.doc.select("ui", [row])
        ids.append(put(page, "Panel", w=100, h=60))
    assert [page.view.rects[i] for i in ids] == [(120 + n * 110, 120, 100, 60) for n in range(3)]
    item = page.view.items_by_id[ids[0]]
    page.view.doc.select("ui", [ids[0]])
    at = page.view.mapFromScene(item.mapToScene(QPointF(50, 30)))
    drag(page.view.viewport(), at, page.view.mapFromScene(QPointF(480, 150)))
    assert ui_layout.children(ui(page))[row] == [ids[1], ids[2], ids[0]]


def test_tree_moves_without_jump_and_not_into_itself(page):
    a = put(page, "Empty", x=100, y=100, w=400, h=300)
    page.view.doc.select("ui", [])
    b = put(page, "Panel", x=240, y=160, w=100, h=80)
    place = page.view.rects[b]
    page.tree.move([b], a)
    assert ui(page)[b]["parent"] == a and page.view.rects[b] == place
    page.tree.move([a], b)
    assert ui(page)[a]["parent"] is None
    page.tree.move([b], None)
    assert ui(page)[b]["parent"] is None and page.view.rects[b] == place


def test_wrap_hide_copy_delete(page):
    doc = page.view.doc
    a, b = put(page, "Text", x=100, y=100, w=100, h=40), put(page, "Text", x=300, y=200, w=100, h=40)
    places = page.view.rects[a], page.view.rects[b]
    doc.select("ui", [a, b])
    empty = page.view.wrap()
    assert page.view.rects[empty] == (100, 100, 300, 140) and (page.view.rects[a], page.view.rects[b]) == places
    page.tree.rows[empty].setCheckState(0, Qt.CheckState.Unchecked)
    assert not page.view.items_by_id[a].isVisible() and not ui(page)[empty]["active"]
    copies = doc.duplicate("x", "ui", [empty])
    assert len(copies) == 3 and ui(page)[copies[a]]["parent"] == copies[empty] and ui(page)[copies[a]]["x"] == ui(page)[a]["x"]
    doc.delete("x", "ui", [empty])
    assert set(ui(page)) == set(copies.values())


@pytest.mark.parametrize("x", ["Left", "Center", "Right", "Stretch"])
def test_anchor_change_keeps_place(page, x):
    panel = put(page, "Panel", x=200, y=200, w=880, h=200)          # по 200 с обеих сторон
    before = page.view.rects[panel]
    page.anchors.choose(x, "Bottom")
    assert ui(page)[panel]["anchor_x"] == x and page.view.rects[panel] == before


def test_old_file_and_broken_parent():
    items = {"a": {"type": "Text", "parent": "b"}, "b": {"type": "Panel", "parent": "a"}, "c": {"type": "Text"}, "d": {"type": "Text", "parent": "нет"}}
    SECTIONS["ui"].repair(items)
    assert items["c"]["parent"] is None is items["d"]["parent"] and items["c"]["active"]
    assert len(ui_layout.walk(items)) == 4                          # круг разорван: все на месте


@built
def test_game_shows_what_designer_shows(game):                    # noqa: F811
    page = game.ui_page
    row = put(page, "Empty", x=200, y=100, w=800, h=200, layout="Row", gap=40, padding=20, justify="End", align="Center")
    for values in ({"color": "#ff0000", "w": 100, "h": 60}, {"color": "#00ff00", "anchor_x": "Stretch", "anchor_y": "Stretch"}, {"color": "#0000ff", "w": 120, "h": 100}):
        page.view.doc.select("ui", [row])
        last = put(page, "Panel", radius=0, **values)
    inner = put(page, "Panel", radius=0, color="#ffffff", x=8, y=8, w=40, h=40)
    page.view.doc.select("ui", [])
    put(page, "Panel", radius=0, color="#ff00ff", x=0, y=700, active=False)
    assert ui(page)[inner]["parent"] == last
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None and color(view, .5, .25).green() > 200, 20000)
    wide = view.image.width() / view.image.height() * 800           # страница высотой 800 точек

    def middle(i):
        x, y, w, h = page.view.rects[i]
        return color(view, (x + w / 2) / wide, (y + h / 2) / 800)
    for i, want in ui(page).items():
        if want["type"] == "Panel" and want["active"] and i != last:
            assert middle(i).name() == want["color"], (want, page.view.rects[i])
    assert color(view, 60 / wide, 750 / 800).name() != "#ff00ff"
    assert not errors(game), errors(game)
