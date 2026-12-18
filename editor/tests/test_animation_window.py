"""Окно «Анимация» — на C# (engine/src/PG.Editor/Animation). Здесь — оно в редакторе: показывает клип выделенного объекта,
дерево выбирает дорожку, ключ тянут по ленте, число в поле ставит ключ, Ctrl+Z его отменяет, Delete удаляет ключ,
а не объект сцены. Мышь на кривых и на ленте по частям проверяют тесты на C#: CurveViewTests, AnimationPartsTests."""
import os

from PyQt6.QtCore import QPoint, Qt
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from helpers import run
from pg_editor.core.anim import anim_clip
from test_engine import built, wait
from test_play import errors, game, pause  # noqa: F401
from test_tools import place

VIEW = "builtin:animation"
LEFT = 306                  # левее — дерево и поле значения, правее — лента ключей (AnimationWindow: .an-left шириной 300)


def texts(view):
    return [draw["text"] for draw in view.picture.draws if draw.get("text")]


def box_of(view, text, left=None):
    """Рамка надписи; left=True — только в дереве слева, False — только на ленте справа."""
    return next(draw["box"] for draw in view.picture.draws if draw.get("text") == text and (left is None or (draw["box"][0] < LEFT) == left))


def middle(box):
    return box[0] + box[2] / 2, box[1] + box[3] / 2


def ruler(view):
    """x начала клипа и его середины на ленте — по меткам линейки «0.1» и «0.5» (метка «0» есть ещё и в поле времени)."""
    tenth, half = middle(box_of(view, "0.1", left=False))[0], middle(box_of(view, "0.5", left=False))[0]
    return tenth - (half - tenth) / 4, half


def click(view, at):
    view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": True})
    view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": False})


def drag(view, start, end, steps=4):
    view.said.emit({"type": "mouse", "x": start[0], "y": start[1], "held": True})
    for index in range(1, steps + 1):
        view.said.emit({"type": "mouse", "x": start[0] + (end[0] - start[0]) * index / steps, "y": start[1] + (end[1] - start[1]) * index / steps, "held": True})
    view.said.emit({"type": "mouse", "x": end[0], "y": end[1], "held": False})


def opened(win):
    """Красный куб выделен, у него новый клип, окно «Анимация» показано."""
    win.door = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [win.door])
    win.resize(1400, 900)
    win.show()
    win.docks["animation"].show()
    win.docks["animation"].raise_()
    win.clips.new()
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views[VIEW]
    wait(lambda: {"Rotation", "Кривые"} <= set(texts(view)), 30000)
    return view


def keys_of(win, kind="Position"):
    track = anim_clip.find(win.animation.own, kind, "")
    return track["keys"] if track else []


@built
def test_animation_window_edits_a_clip(game):     # noqa: F811
    win = game
    view = opened(win)
    panel = win.animation
    assert {"Объект", "Position", "Rotation", "Scale", "Время", "Длина", "Кривые"} <= set(texts(view))
    click(view, middle(box_of(view, "Rotation", left=True)))               # дерево: выбрать дорожку
    wait(lambda: panel.target == ("Rotation", ""), 20000)
    click(view, middle(box_of(view, "Position", left=True)))
    wait(lambda: panel.target == ("Position", ""), 20000)
    run(win, "anim_add_key")                                               # кнопка «ключ»: как объект стоит сейчас
    wait(lambda: any(draw["box"][0] > LEFT for draw in view.picture.draws if draw.get("text") == "Position"), 20000)      # дорожка появилась на ленте
    row = middle(box_of(view, "Position", left=False))[1]
    start, half = ruler(view)
    count = win.doc.undo.count()
    drag(view, (start, row), (half, row))                                  # ключ тянут по времени
    wait(lambda: keys_of(win) and abs(keys_of(win)[0][0] - .5) < .03, 20000)
    assert win.doc.undo.count() == count + 1 and abs(panel.time - keys_of(win)[0][0]) < 1e-6      # бегунок пришёл за ключом
    quarter = (start + half) / 2
    click(view, (quarter, middle(box_of(view, "0.5", left=False))[1]))     # по линейке — перемотать
    wait(lambda: abs(panel.time - .25) < .03, 20000)
    if os.environ.get("PG_SHOT"):
        pause(400)
        win.docks["animation"].grab().save(os.environ["PG_SHOT"])
    click(view, middle(box_of(view, "Кривые")))                            # вместо ленты — кривые выбранной дорожки
    wait(lambda: {"X", "Y", "Z"} <= set(texts(view)), 20000)               # подписи составляющих справа сверху
    def back():
        """Фон кнопки «Кривые», как он нарисован сейчас."""
        button = box_of(view, "Кривые")
        return next(draw for draw in view.picture.draws if not draw.get("text") and draw["box"][0] <= button[0] <= draw["box"][0] + draw["box"][2] and draw["box"][3] < 40
                    and draw["box"][1] <= button[1] <= draw["box"][1] + draw["box"][3])
    for _ in range(60):                                                    # такты: кнопка плавно меняет цвет (в редакторе их шлёт мышь);
        if back()["color"][0] > .5:                                        # под нагрузкой шести тактов не хватало — ждём сам цвет
            break
        view.said.emit({"type": "tick"})
        pause(50)
    back = back()
    assert back["color"][0] > .5                                           # нажатая «Кривые» подсвечена цветом акцента
    if os.environ.get("PG_SHOT"):
        pause(400)
        win.docks["animation"].grab().save(os.environ["PG_SHOT"].replace(".png", "-curves.png"))
    assert not errors(win), errors(win)


@built
def test_value_field_sets_a_key_and_ctrl_z_undoes_it(game):     # noqa: F811
    """Её 10.12: «Ctrl-Z не работает в анимации»: число в поле забирало Ctrl+Z себе. Здесь печатают в поле окна на C#,
    а Ctrl+Z нажимают по-настоящему, через Qt: он должен дойти до отмены редактора."""
    win = game
    view = opened(win)
    panel = win.animation
    click(view, middle(box_of(view, "Scale", left=True)))
    wait(lambda: panel.target == ("Scale", "") and "Value" in texts(view), 20000)      # под деревом — поле значения
    ones = sorted((draw["box"] for draw in view.picture.draws if draw.get("text") == "1" and draw["box"][0] < LEFT), key=lambda box: box[0])
    assert len(ones) == 3                                                   # X, Y, Z размера
    click(view, middle(ones[0]))
    wait(lambda: view.keys.typing, 20000)
    view.said.emit({"type": "text", "text": "5"})
    view.said.emit({"type": "key", "key": "Enter"})
    wait(lambda: keys_of(win, "Scale") and keys_of(win, "Scale")[0][1][0] == 15, 20000)      # было 1, допечатали 5
    wait(lambda: not view.keys.typing and not win.extensions.busy, 20000)      # окно закончило действие: правка записана одним шагом
    win.activateWindow()
    view.setFocus()
    QApplication.processEvents()
    QTest.keyClick(view, Qt.Key.Key_Z, Qt.KeyboardModifier.ControlModifier)
    wait(lambda: not keys_of(win, "Scale"), 20000)
    assert win.door in win.doc.data["scene"] and not errors(win), errors(win)


@built
def test_delete_removes_the_key_not_the_scene_object(game):     # noqa: F811
    """Delete в окне «Анимация» — клавиша ключа. Раньше редактор успевал первым: его Delete удаляет выделенный объект."""
    win = game
    view = opened(win)
    click(view, middle(box_of(view, "Position", left=True)))
    wait(lambda: win.animation.target == ("Position", ""), 20000)
    run(win, "anim_add_key")
    wait(lambda: any(draw["box"][0] > LEFT for draw in view.picture.draws if draw.get("text") == "Position"), 20000)
    row = middle(box_of(view, "Position", left=False))[1]
    start, _half = ruler(view)
    click(view, (start, row))                                              # выбрать ключ на ленте
    pause(200)
    view.setFocus()
    QApplication.processEvents()
    QTest.mouseMove(view, QPoint(int(start), int(row)))
    QTest.keyClick(view, Qt.Key.Key_Delete)
    wait(lambda: not keys_of(win), 20000)
    assert win.door in win.doc.data["scene"]                               # объект сцены на месте
    # отрицательная проверка: окно клавишу себе не берёт — тогда Delete удаляет объект, как в любом другом месте редактора
    view.keys.wanted = frozenset()
    QTest.keyClick(view, Qt.Key.Key_Delete)
    wait(lambda: win.door not in win.doc.data["scene"], 20000)


@built
def test_middle_button_reaches_the_window(game):     # noqa: F811
    """Средняя кнопка мыши (ею двигают вид кривых) доходит до окна на C# с пометкой middle."""
    win = game
    view = opened(win)
    said = []
    view.said.connect(said.append)
    QTest.mousePress(view, Qt.MouseButton.MiddleButton, pos=QPoint(600, 200))
    QTest.mouseRelease(view, Qt.MouseButton.MiddleButton, pos=QPoint(600, 200))
    mouse = [message for message in said if message["type"] == "mouse"]
    assert [(message["held"], message["middle"]) for message in mouse] == [(True, True), (False, True)]
    QTest.mousePress(view, Qt.MouseButton.LeftButton, pos=QPoint(600, 200))
    assert said[-1]["middle"] is False                                     # левая — как раньше
    QTest.mouseRelease(view, Qt.MouseButton.LeftButton, pos=QPoint(600, 200))


@built
def test_window_plays_the_clip_and_stops_at_the_end(game):     # noqa: F811
    """«Играть»: время двигает само окно тактами; клип не по кругу доходит до конца и останавливается, по кругу — идёт дальше."""
    win = game
    view = opened(win)
    panel = win.animation
    run(win, "anim_change", length=.4, loop=False)
    poses = []
    panel.preview.connect(lambda item, clip, time: poses.append(time))
    assert run(win, "anim_play", on=True)["playing"]
    wait(lambda: not panel.playing, 20000)                                  # дошёл до конца — стоп
    assert panel.time == .4 and len(poses) > 3 and poses == sorted(poses)   # поза в «Сцене» шла за бегунком, без скачков назад
    assert "0.4" in texts(view)                                             # и поле времени показывает конец
    run(win, "anim_change", loop=True)
    run(win, "anim_play", on=True)
    del poses[:]
    wait(lambda: len(poses) > 3 and poses != sorted(poses), 20000)          # по кругу: время вернулось к началу
    assert panel.playing
    run(win, "anim_play", on=False)
    wait(lambda: not view.always, 20000)                                    # такты окну больше не нужны
    assert not errors(win), errors(win)
