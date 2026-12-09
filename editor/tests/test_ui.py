"""Интерфейс в игре: страницы HTML."""
import pytest
from PyQt6.QtCore import QEvent, QPointF, Qt
from PyQt6.QtGui import QMouseEvent
from PyQt6.QtWidgets import QApplication

from pg_editor.core import presets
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


TOOLKIT = """
using PG.UIElements;

public partial struct Built : IComponent
{
    bool made;

    void Update()
    {
        if (made || ObjectLink.Find("Menu").UIDocument.rootVisualElement is not { } root) return;
        made = true;
        var play = new Button(() => Console.WriteLine("BUILT CLICK")) { name = "play", text = "Играть" };
        play.style.position = Position.Absolute;
        play.style.left = 0;
        play.style.top = 0;
        play.style.width = Length.Percent(100);
        play.style.height = Length.Percent(100);
        play.style.backgroundColor = Color.red;
        play.RegisterCallback<PointerEnterEvent>(_ => play.style.backgroundColor = Color.blue);
        root.Add(play);
        Console.WriteLine($"BUILT {root.Q<Button>("play")?.text}");
    }
}
"""


@built
def test_interface_built_in_code_like_ui_toolkit(game, tmp_path):     # noqa: F811
    """UiDocument без файла: скрипт собирает кнопку через rootVisualElement, мышь её подсвечивает и нажимает."""
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Built.cs").write_text(TOOLKIT)
    game.play.build()
    wait(lambda: not game.play.building, 60000)
    assert not errors(game), errors(game)
    item = presets.create(game.doc, "empty")
    game.doc.patch("x", "scene", item, ["name"], "Menu")
    game.doc.select("scene", [item])
    for name in ("UiDocument", "Built"):
        game.inspector.add_component(name)
    view = game.game_view
    play(game)
    wait(lambda: any("BUILT Играть" in x for _l, x in game.lines), 20000)
    wait(lambda: view.image is not None and color(view, .5, .5).red() > 200, 20000)
    mouse(view, QEvent.Type.MouseMove, .5, .5)
    wait(lambda: color(view, .5, .5).blue() > 200, 15000)        # PointerEnterEvent перекрасил
    for kind in (QEvent.Type.MouseButtonPress, QEvent.Type.MouseButtonRelease):
        mouse(view, kind, .5, .5)
        pause(200)
    wait(lambda: any("BUILT CLICK" in x for _l, x in game.lines), 15000)
    assert not errors(game), errors(game)
