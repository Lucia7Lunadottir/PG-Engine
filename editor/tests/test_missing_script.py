"""Скрипт удалили: карточка в «Свойствах» говорит, какой компонент и какой файл вернуть; данные на объекте не теряются."""
from helpers import pony, run
from test_engine import built, wait
from test_play import build, errors, game, give_mover, write      # noqa: F401

VIEW = "builtin:inspector"


@built
def test_deleted_script_shows_its_name_and_file(game):          # noqa: F811
    win = game
    write(win, "transform.Position.X += Speed * time.Delta;")
    build(win)
    give_mover(win, Speed=7.0)
    code = win.script.read_text()
    assert run(win, "missing_script", component="Mover") == ""   # скрипт на месте
    win.script.unlink()                                          # удалили скрипт (хоть файловым менеджером)
    win.script_watch.check()
    win.doc.select("scene", [])
    win.doc.select("scene", [pony(win)])
    note = run(win, "missing_script", component="Mover")
    assert "Mover" in note and "Scripts/Mover.cs" in note
    view = win.extensions.windows.views[VIEW]
    wait(lambda: any("Scripts/Mover.cs" in text for text in view.texts()), 20000)      # карточка в окне говорит то же
    assert win.doc.data["scene"][pony(win)]["components"]["Mover"]["Speed"] == 7.0      # данные на месте
    win.script.write_text(code)                                  # вернули скрипт и собрали
    build(win)
    win.doc.select("scene", [])
    win.doc.select("scene", [pony(win)])
    assert run(win, "missing_script", component="Mover") == ""
    wait(lambda: view.widget_of("Speed") is not None and not any("Scripts/Mover.cs" in text for text in view.texts()), 20000)
    assert win.doc.data["scene"][pony(win)]["components"]["Mover"]["Speed"] == 7.0
    assert not errors(win), errors(win)
