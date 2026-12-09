"""«Свойства» на новом интерфейсе (PG.Editor/Inspector): вкладка рядом со старыми, те же данные, та же отмена."""
from pg_editor.core import presets
from pg_editor.panels.extensions.view import ExtensionView
from test_engine import built, wait
from test_extensions import click
from test_play import errors, game, pause                        # noqa: F401

VIEW = "builtin:inspector"


def texts(win):
    view = win.extensions.windows.views.get(VIEW)
    return [d.get("text") for d in view.picture.draws if d.get("text")] if view else []


def where(win, text):
    view = win.extensions.windows.views[VIEW]
    return next(d["box"] for d in view.picture.draws if d.get("text") == text)


@built
def test_new_inspector_shows_and_edits_the_selection(game):     # noqa: F811
    win = game
    wait(lambda: VIEW in win.extensions.windows.docks, 30000)
    dock = win.extensions.windows.docks[VIEW]
    dock.setFloating(True)                                       # размер не зависит от соседних вкладок
    dock.resize(420, 820)
    dock.show()
    dock.raise_()
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [lamp])
    wait(lambda: "Intensity" in texts(win), 20000)
    assert "▾ Light" in texts(win) and "▾ Transform" in texts(win)
    win.doc.patch("x", "scene", lamp, ["components", "Light", "Intensity"], 7.0)        # поменяли в старых «Свойствах»
    wait(lambda: "7" in texts(win), 20000)
    shadows = lambda: win.doc.data["scene"][lamp]["components"]["Light"]["CastShadows"]     # noqa: E731
    before, count = shadows(), win.doc.undo.count()
    x, y, w, h = where(win, "Cast Shadows")
    pause(300)
    click(win.extensions.windows.views[VIEW], x + 130, y + h / 2)
    wait(lambda: shadows() != before, 20000)
    wait(lambda: not win.extensions.busy)
    assert win.doc.undo.count() == count + 1
    win.doc.undo.undo()
    assert shadows() == before
    assert not errors(win), errors(win)
    assert isinstance(win.extensions.windows.views[VIEW], ExtensionView)


@built
def test_long_inspector_scrolls(game):                           # noqa: F811
    """Окно ниже содержимого: колесо прокручивает, нижние поля становятся видны."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.docks, 30000)
    dock = win.extensions.windows.docks[VIEW]
    dock.setFloating(True)
    dock.resize(420, 220)
    dock.show()
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [lamp])
    wait(lambda: "▾ Light" in texts(win), 20000)
    view = win.extensions.windows.views[VIEW]
    wait(lambda: "Cast Shadows" in texts(win), 20000)
    assert where(win, "Cast Shadows")[1] > view.height()          # ниже края окна
    for _ in range(6):
        view.said.emit({"type": "wheel", "x": 100.0, "y": 100.0, "notches": -3.0})
    wait(lambda: where(win, "Cast Shadows")[1] < view.height() - 10, 20000)     # прокрутили — видно
