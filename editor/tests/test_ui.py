"""Интерфейс в игре: страницы HTML и вкладка «Интерфейс»."""
import pytest
from PyQt6.QtCore import QEvent, QPointF, Qt
from PyQt6.QtGui import QMouseEvent
from PyQt6.QtWidgets import QApplication

from pg_editor.core import presets
from test_assets import png
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401

PAGE = """<link rel="stylesheet" href="menu.css">
<div class="menu"><h1 id="title">Пони</h1>
<button id="go" onclick="Menu3.Press(7)">Играть</button></div>"""
CSS = """.menu { position: absolute; left: 0; top: 0; width: 100%; height: 100%; background: #00ff00; display: flex; flex-direction: column }
#go { width: 100%; flex: 1; background: #ff0000; font-size: 60px }
#go:hover { background: #0000ff }"""
CODE = """
public partial struct Menu3 : IComponent
{
    public int N;
    public void Press(int n) => Console.WriteLine($"PRESS {n} {++N}");
    void Update() { if (N == 0) Ui.SetText("#title", "Код"); }
}
"""


def mouse(view, kind, x, y):
    """x, y — доли картинки."""
    area, down = view.area(), kind != QEvent.Type.MouseMove
    at = QPointF(area.x() + x * area.width(), area.y() + y * area.height())
    held = Qt.MouseButton.LeftButton if kind == QEvent.Type.MouseButtonPress else Qt.MouseButton.NoButton
    QApplication.sendEvent(view, QMouseEvent(kind, at, at, Qt.MouseButton.LeftButton if down else Qt.MouseButton.NoButton, held, Qt.KeyboardModifier.NoModifier))


def color(view, x, y):
    image = view.image
    return image.pixelColor(int(x * (image.width() - 1)), int(y * (image.height() - 1)))


@pytest.fixture
def page(game, tmp_path):                                        # noqa: F811
    (tmp_path / "Pages").mkdir()
    (tmp_path / "Pages/menu.html").write_text(PAGE)
    (tmp_path / "Pages/menu.css").write_text(CSS)
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Menu3.cs").write_text(CODE)
    game.play.build()
    wait(lambda: not game.play.building, 60000)
    assert not errors(game), errors(game)
    item = presets.create(game.doc, "empty")
    game.doc.select("scene", [item])
    for name in ("UiDocument", "Menu3"):
        game.inspector.add_component(name)
    game.doc.patch("x", "scene", item, ["components", "UiDocument", "Page"], "Pages/menu.html")
    return game, item


@built
def test_page_is_drawn_hovered_and_clicked(page):
    win, view = page[0], page[0].game_view
    play(win)
    wait(lambda: view.image is not None and color(view, .1, .8).red() > 200, 20000)
    assert color(view, .95, .02).green() > 200 and not errors(win), errors(win)
    letters = sum(color(view, x / 400, .04).lightness() > 220 for x in range(100))
    assert letters > 3                                           # заголовок виден
    mouse(view, QEvent.Type.MouseMove, .1, .8)
    wait(lambda: color(view, .1, .8).blue() > 200, 15000)
    for kind in (QEvent.Type.MouseButtonPress, QEvent.Type.MouseButtonRelease):
        mouse(view, kind, .1, .8)
        pause(200)
    wait(lambda: any("PRESS 7 1" in x for _l, x in win.lines), 15000)
    assert not errors(win), errors(win)


@built
def test_fast_click_is_not_lost(page):
    """Нажали и отпустили между двумя кадрами."""
    win, view = page[0], page[0].game_view
    play(win)
    wait(lambda: view.image is not None and color(view, .1, .8).red() > 200, 20000)
    for kind in (QEvent.Type.MouseMove, QEvent.Type.MouseButtonPress, QEvent.Type.MouseButtonRelease):
        mouse(view, kind, .1, .8)
    wait(lambda: any("PRESS 7 1" in x for _l, x in win.lines), 10000)
    pause(300)
    assert not any("PRESS 7 2" in x for _l, x in win.lines)


@built
def test_missing_page_is_told(page):
    win, item = page
    win.doc.patch("x", "scene", item, ["components", "UiDocument", "Page"], "Pages/нет.html")
    play(win)
    wait(lambda: errors(win), 20000)
    assert "нет.html" in errors(win)[0]


@built
def test_canvas_tab_is_drawn_and_calls_events(page, tmp_path):
    win, item = page
    win.doc.edit("x", "scene", {item: None})
    png(tmp_path / "Textures/blue.png", (0, 0, 255))
    ui = win.tabs.widget(2).view
    button, bar, image = ui.add("Button"), ui.add("ProgressBar"), ui.add("Image")
    for i, values in ((button, {"anchor_x": "Stretch", "anchor_y": "Top", "x": 0, "y": 0, "h": 400, "radius": 0, "color": "#ff0000", "text": ""}),
                      (bar, {"anchor_x": "Stretch", "anchor_y": "Bottom", "x": 0, "y": 0, "h": 100, "radius": 0, "color": "#00ff00", "value": .5}),
                      (image, {"anchor_x": "Center", "anchor_y": "Bottom", "x": 0, "y": 150, "w": 200, "h": 200, "source": "Textures/blue.png"})):
        win.doc.edit("x", "ui", {i: {**win.doc.copy("ui", i), **values}})
    pony = next(i for i, e in win.doc.data["scene"].items() if e["name"] == "Pony")
    win.doc.select("scene", [pony])
    win.inspector.add_component("Menu3")
    win.doc.patch("x", "ui", button, ["on_click"], [{"object": pony, "call": "Menu3.Press", "value": 3}])
    play(win)
    view = win.game_view
    wait(lambda: view.image is not None and color(view, .5, .1).red() > 200, 20000)
    assert color(view, .2, .97).green() > 200 and color(view, .8, .97).green() < 200 and color(view, .5, .7).blue() > 200
    for kind in (QEvent.Type.MouseMove, QEvent.Type.MouseButtonPress, QEvent.Type.MouseButtonRelease):
        mouse(view, kind, .5, .1)
        pause(200)
    wait(lambda: any("PRESS 3 1" in x for _l, x in win.lines), 15000)
    win.doc.patch("x", "ui", button, ["color"], "#0000ff")       # правка на вкладке видна в идущей игре
    wait(lambda: color(view, .5, .3).blue() > 150, 15000)
