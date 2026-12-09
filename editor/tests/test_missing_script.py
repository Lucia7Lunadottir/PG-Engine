"""Скрипт удалили: карточка говорит, какой компонент и какой файл вернуть; данные на объекте не теряются."""
from helpers import pony
from pg_editor.panels.inspector.missing_card import MissingCard
from test_engine import built
from test_play import build, errors, game, give_mover, write      # noqa: F401


@built
def test_deleted_script_shows_its_name_and_file(game):          # noqa: F811
    win = game
    write(win, "transform.Position.X += Speed * time.Delta;")
    build(win)
    give_mover(win, Speed=7.0)
    code = win.script.read_text()
    win.script.unlink()                                          # удалили скрипт (хоть файловым менеджером)
    win.script_watch.check()
    win.doc.select("scene", [])
    win.doc.select("scene", [pony(win)])
    card = next(c for c in win.inspector.cards if c.group.title == "Mover")
    assert isinstance(card, MissingCard)
    assert "Mover" in card.note.text() and "Scripts/Mover.cs" in card.note.text()
    assert win.doc.data["scene"][pony(win)]["components"]["Mover"]["Speed"] == 7.0      # данные на месте
    win.script.write_text(code)                                  # вернули скрипт и собрали
    build(win)
    win.doc.select("scene", [])
    win.doc.select("scene", [pony(win)])
    card = next(c for c in win.inspector.cards if c.group.title == "Mover")
    assert not isinstance(card, MissingCard)
    assert win.doc.data["scene"][pony(win)]["components"]["Mover"]["Speed"] == 7.0
    assert not errors(win), errors(win)
