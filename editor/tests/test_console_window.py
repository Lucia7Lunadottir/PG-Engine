"""Окно «Консоль» — на C# (engine/src/PG.Editor/Console). Здесь — оно в редакторе: сообщения журнала появляются сами,
кнопки-счётчики фильтруют, щелчок показывает сообщение целиком, двойной — открывает место в коде, «Очистить» очищает."""
import os

from pg_editor.core.log import log
from test_engine import built, wait
from test_play import game, pause  # noqa: F401

VIEW = "builtin:console"


def texts(view):
    return [draw["text"] for draw in view.picture.draws if draw.get("text")]


def place_of(view, part):
    """Середина строки, в тексте которой есть part."""
    box = next(draw["box"] for draw in view.picture.draws if part in draw.get("text", ""))
    return box[0] + 20, box[1] + box[3] / 2


def click(view, at):
    view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": True})
    view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": False})


@built
def test_console_window_shows_filters_and_opens_code(game):     # noqa: F811
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views[VIEW]
    win.console.clear()
    win.resize(1300, 800)
    win.show()
    win.docks["console"].show()
    win.docks["console"].raise_()
    log.info("игра началась")
    log.warning("мало света")
    log.error("Scripts/Door.cs:12 дверь не открылась\nподробности ниже")
    wait(lambda: any("дверь не открылась" in text for text in texts(view)) and any("мало света" in text for text in texts(view)), 20000)
    assert not any("подробности ниже" in text for text in texts(view))      # в списке — только первая строка
    assert ["1", "1", "1"] == [text for text in texts(view) if text in ("0", "1", "2", "3")][:3]      # счётчики: по одному каждого вида
    click(view, place_of(view, "дверь не открылась"))
    wait(lambda: any("подробности ниже" in text for text in texts(view)), 20000)       # внизу — сообщение целиком
    pause(300)
    if os.environ.get("PG_SHOT"):
        win.docks["console"].grab().save(os.environ["PG_SHOT"])
    opened = []
    win.console.open_code.connect(lambda file, line: opened.append((file, line)))
    pause(500)                                                    # первый щелчок был давно: это уже не двойной
    click(view, place_of(view, "Scripts/Door.cs:12 дверь"))
    click(view, place_of(view, "Scripts/Door.cs:12 дверь"))       # двойной щелчок — открыть код
    wait(lambda: opened == [("Scripts/Door.cs", 12)], 20000)
    # кнопка-счётчик предупреждений (вторая из трёх): выключили — предупреждения из списка ушли
    counters = sorted((draw["box"] for draw in view.picture.draws if draw.get("text") == "1"), key=lambda box: box[0])
    click(view, (counters[1][0] + 2, counters[1][1] + counters[1][3] / 2))
    wait(lambda: not any("мало света" in text for text in texts(view)) and any("игра началась" in text for text in texts(view)), 20000)
    click(view, place_of(view, "Очистить"))
    wait(lambda: not any("игра началась" in text for text in texts(view)), 20000)
    assert win.console.texts() == []
