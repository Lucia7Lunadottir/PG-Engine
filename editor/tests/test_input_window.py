"""Окно «Управление» — на C# (engine/src/PG.Editor/InputActions). Здесь — оно в редакторе: три колонки, щелчок выбирает,
«＋» добавляет, окно «Чем вызывать действие» ищет и выбирает. Что редактор отдаёт окну и что делает по его просьбе —
test_input.py."""
import os

from test_engine import built, wait
from test_play import errors, game, pause  # noqa: F401

VIEW = "builtin:input"


def opened(win):
    win.tabs.setCurrentWidget(win.input.host)
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views[VIEW]
    wait(lambda: "Jump" in texts(view), 30000)
    return view


def texts(view):
    return [draw["text"] for draw in view.picture.draws if draw.get("text")]


def place_of(view, text, last=False):
    """Середина надписи."""
    boxes = [draw["box"] for draw in view.picture.draws if draw.get("text") == text]
    box = boxes[-1 if last else 0]
    return box[0] + box[2] / 2, box[1] + box[3] / 2


def click(win, view, at):
    for held in (False, True, False):                            # сначала навести, потом нажать и отпустить
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": held})
    wait(lambda: not win.extensions.busy, 20000)


def current(win):
    return win.doc.data["input"][win.input.current]


@built
def test_input_window_shows_three_columns_and_edits(game):     # noqa: F811
    win = game
    view = opened(win)
    seen = texts(view)
    assert {"Действия", "Game", "Move", "WASD", "Вверх: W [Клавиатура]", "Space [Клавиатура]"} <= set(seen)
    assert current(win)["name"] == "Move" and "Свойства действия" in seen and "Тип действия" in seen       # первое действие выбрано сразу
    pause(500)                                                   # окно только что открылось: достраивается
    click(win, view, place_of(view, "WASD"))                      # составное назначение: справа — его вид
    wait(lambda: win.input.where[1] == 0 and "Составное" in texts(view), 20000)
    click(win, view, place_of(view, "Левый стик [Геймпад]"))      # обычное назначение: справа — путь
    wait(lambda: win.input.where[1] == 2 and "Левый стик [Геймпад]  ▾" in texts(view), 20000)
    click(win, view, place_of(view, "Левый стик [Геймпад]  ▾"))   # окно «Чем вызывать действие»
    wait(lambda: "Чем вызывать действие" in texts(view), 20000)
    if os.environ.get("PG_SHOT"):
        pause(400)
        win.grab().save(os.environ["PG_SHOT"].replace(".png", "_picker.png"))
    for letter in "L4":                                          # поиск: задняя кнопка Steam Deck
        view.said.emit({"type": "text", "text": letter})
    # обе буквы дошли: осталась задняя кнопка, а бампер (в его названии только «L») пропал
    wait(lambda: "Pad/LeftPaddle1" in texts(view) and "Pad/LeftShoulder" not in texts(view), 20000)
    pause(200)
    click(win, view, place_of(view, "Pad/LeftPaddle1"))
    wait(lambda: current(win)["bindings"][2]["path"] == "Pad/LeftPaddle1" and "Чем вызывать действие" not in texts(view), 20000)
    win.doc.undo.undo()
    wait(lambda: "Левый стик [Геймпад]" in texts(view), 20000)    # отмена видна в окне
    count = len(win.doc.data["input"])
    click(win, view, place_of(view, "＋", last=False))             # первый «＋» — новый набор: поле имени
    pause(300)
    view.said.emit({"type": "key", "key": "Escape"})
    wait(lambda: not win.extensions.busy, 20000)
    assert len(win.doc.data["input"]) == count
    if os.environ.get("PG_SHOT"):
        pause(400)
        win.grab().save(os.environ["PG_SHOT"])
    assert not errors(win), errors(win)


@built
def test_input_is_shown_on_the_settings_page_too(game):     # noqa: F811
    """Её 10.12: страница «Управление» в «Настройках» показывает само окно, а не кнопку «Открыть». Это ещё один вид того же
    окна на C#: показывает то же и правит тот же документ."""
    win = game
    opened(win)
    win.settings_window.open("input")
    views = win.extensions.windows
    wait(lambda: views.embedded.names, 20000)
    second = views.views[next(iter(views.embedded.names))]
    wait(lambda: "Jump" in texts(second) and "WASD" in texts(second), 30000)
    pause(500)
    click(win, second, place_of(second, "WASD"))
    wait(lambda: win.input.where[1] == 0 and "Составное" in texts(second), 20000)
    first = views.views[VIEW]
    wait(lambda: "Составное" in texts(first), 20000)             # и вкладка показывает то же: выбранное — общее
    win.settings_window.open("Game")                             # ушли со страницы — её вид «Управления» закрылся
    wait(lambda: not views.embedded.names, 20000)
    assert not errors(win), errors(win)
