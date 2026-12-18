"""Окно «Иерархия» — на C# (engine/src/PG.Editor/Hierarchy). Здесь — оно в редакторе: показывает сцену, щелчок выделяет,
F2 переименовывает, перетаскивание переносит, меню создаёт. Само дерево и список проверяют тесты на C#:
engine/tests/PG.Editor.Tests/HierarchyTreeTests.cs и HierarchyListTests.cs."""
import os

from pg_editor.core import presets, scene_ops
from test_engine import built, wait
from test_play import errors, game, pause  # noqa: F401

VIEW = "builtin:hierarchy"
ROW = 24                    # высота строки: HierarchyList.RowHeight


def opened(win):
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views[VIEW]
    wait(lambda: any(draw.get("text") == "Camera" for draw in view.picture.draws), 30000)
    return view


def texts(view):
    return [draw["text"] for draw in view.picture.draws if draw.get("text")]


def place_of(view, name):
    """Середина строки с таким именем."""
    box = next(draw["box"] for draw in view.picture.draws if draw.get("text") == name)
    return box[0] + 30, box[1] + box[3] / 2


def click(view, at, **keys):
    view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": True, **keys})
    view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": False, **keys})


@built
def test_hierarchy_shows_the_scene_and_selects(game):     # noqa: F811
    win = game
    view = opened(win)
    folder = scene_ops.create_folder(win.doc, "Лес")
    tree = presets.create(win.doc, "tree", folder)
    win.doc.patch("x", "scene", tree, ["name"], "Ёлка")
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [])
    wait(lambda: "Ёлка" in texts(view) and "Лес" in texts(view), 20000)
    assert texts(view).index("Лес") < texts(view).index("Ёлка")           # ребёнок — под своей папкой
    if os.environ.get("PG_SHOT"):
        win.resize(1300, 800)
        win.show()
        pause(500)
        win.docks["hierarchy"].grab().save(os.environ["PG_SHOT"])
    click(view, place_of(view, "Ёлка"))
    wait(lambda: win.doc.selection["scene"] == [tree], 20000)
    click(view, place_of(view, "Lamp"), ctrl=True)                        # Ctrl — добавить к выделенному
    wait(lambda: set(win.doc.selection["scene"]) == {tree, lamp}, 20000)
    win.doc.select("scene", [lamp])                                       # выделили в сцене — окно показывает
    wait(lambda: win.hierarchy.state()["selection"] == [lamp], 20000)
    assert not errors(win), errors(win)


@built
def test_rename_drag_and_menu(game):     # noqa: F811
    win = game
    view = opened(win)
    folder = scene_ops.create_folder(win.doc, "Лес")
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [])
    wait(lambda: "Лес" in texts(view) and "Lamp" in texts(view), 20000)
    # F2 — переименовать: печатают сразу, Enter принимает; одна отмена возвращает имя
    click(view, place_of(view, "Lamp"))
    wait(lambda: win.doc.selection["scene"] == [lamp], 20000)
    count = win.doc.undo.count()
    view.said.emit({"type": "key", "key": "F2"})
    pause(300)
    view.said.emit({"type": "text", "text": "2"})
    view.said.emit({"type": "key", "key": "Enter"})
    wait(lambda: win.doc.data["scene"][lamp]["name"] == "Lamp2", 20000)
    assert win.doc.undo.count() == count + 1
    wait(lambda: "Lamp2" in texts(view), 20000)
    wait(lambda: not win.extensions.busy, 20000)
    pause(300)
    # перетащили лампу на папку — она внутри; Ctrl+Z возвращает
    lamp_place, forest_place = place_of(view, "Lamp2"), place_of(view, "Лес")
    view.said.emit({"type": "mouse", "x": lamp_place[0], "y": lamp_place[1], "held": True})
    view.said.emit({"type": "mouse", "x": forest_place[0], "y": forest_place[1], "held": True})
    view.said.emit({"type": "mouse", "x": forest_place[0], "y": forest_place[1], "held": False})
    wait(lambda: win.doc.data["scene"][lamp]["parent"] == folder, 20000)
    wait(lambda: not win.extensions.busy, 20000)
    assert win.doc.undo.count() == count + 2                      # перенос — свой шаг отмены, не вместе с именем
    win.doc.undo.undo()
    assert not win.doc.data["scene"][lamp]["parent"] and win.doc.data["scene"][lamp]["name"] == "Lamp2"
    # унесли строку за край окна — дальше её несёт редактор (в поле «Свойств», в «Проект»)
    wait(lambda: "Lamp2" in texts(view), 20000)
    lamp_place = place_of(view, "Lamp2")
    view.said.emit({"type": "mouse", "x": lamp_place[0], "y": lamp_place[1], "held": True})
    view.said.emit({"type": "mouse", "x": lamp_place[0] + 900, "y": lamp_place[1], "held": True})
    wait(lambda: getattr(view, "carried", None) == [lamp], 20000)
    # правая кнопка по объекту: «Создать», префаб, переименовать и команды редактора
    wait(lambda: not win.extensions.busy, 20000)
    lamp_place = place_of(view, "Лес")
    view.said.emit({"type": "context", "x": lamp_place[0], "y": lamp_place[1]})
    wait(lambda: any(text.startswith("Создать") for text in texts(view)) and "Переименовать" in texts(view), 20000)
    assert "Удалить" in texts(view) and "Дублировать" in texts(view)
    assert not errors(win), errors(win)


@built
def test_typing_in_search_does_not_trigger_editor_shortcuts(game):     # noqa: F811
    """Печатают в поиске «Иерархии»: W, E, R — буквы поиска, а не инструменты сцены; Delete стирает букву, а не объект.
    Поиск оставляет подходящие объекты и их родителей."""
    from PyQt6.QtCore import Qt
    from PyQt6.QtTest import QTest
    from PyQt6.QtWidgets import QApplication
    win = game
    view = opened(win)
    folder = scene_ops.create_folder(win.doc, "Лес")
    tree = presets.create(win.doc, "tree", folder)
    win.doc.select("scene", [tree])
    win.resize(1300, 800)
    win.show()
    win.activateWindow()
    win.scene_page.use("move")
    count = len(win.doc.data["scene"])
    click(view, (40, 20))                                         # поле поиска — в левом верхнем углу окна
    wait(lambda: view.keys.typing, 20000)                         # окно сказало: в нём печатают
    view.setFocus()
    QApplication.processEvents()
    for key in (Qt.Key.Key_T, Qt.Key.Key_R, Qt.Key.Key_E, Qt.Key.Key_E):
        QTest.keyClick(view, key)
    wait(lambda: "Tree" in texts(view) and "Лес" in texts(view) and "Camera" not in texts(view), 20000)
    assert win.viewport.tool.name == "move"                       # R и E не переключили инструмент
    QTest.keyClick(view, Qt.Key.Key_Backspace)
    QTest.keyClick(view, Qt.Key.Key_Delete)
    pause(300)
    assert len(win.doc.data["scene"]) == count                    # Delete в поле — не удаление объекта
    assert not errors(win), errors(win)


@built
def test_skeleton_branch_and_pointing(game):     # noqa: F811
    """Ветка «Скелет» под выделенной моделью: сначала свёрнута, стрелка раскрывает кости, щелчок по кости выбирает её.
    На объект указали из «Свойств» — папка над ним раскрывается, чтобы его было видно."""
    win = game
    view = opened(win)
    folder = scene_ops.create_folder(win.doc, "Лес")
    hidden = presets.create(win.doc, "tree", folder)
    win.doc.patch("x", "scene", hidden, ["name"], "Ёлка")
    hero = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", hero, ["name"], "Hero")
    win.doc.select("scene", [hero])
    wait(lambda: "Hero" in texts(view) and "Ёлка" in texts(view), 20000)
    chosen = []
    win.hierarchy.bone_chosen.connect(chosen.append)
    win.hierarchy.show_bones(hero, [{"name": "Root", "parent": -1}, {"name": "Arm", "parent": 0}], "")
    wait(lambda: "Скелет" in texts(view), 20000)
    assert "Arm" not in texts(view)                               # костей бывает сотня: ветка сначала свёрнута
    box = next(draw["box"] for draw in view.picture.draws if draw.get("text") == "Скелет")
    click(view, (box[0] - 10, box[1] + box[3] / 2))               # стрелка слева от надписи
    wait(lambda: "Root" in texts(view) and "Arm" in texts(view), 20000)
    click(view, place_of(view, "Arm"))
    wait(lambda: chosen and chosen[-1] == "Arm", 20000)
    assert win.doc.selection["scene"] == [hero]                   # кость — не объект: выделена её модель
    # свернули папку — Ёлки не видно; указали на неё — папка раскрылась
    box = next(draw["box"] for draw in view.picture.draws if draw.get("text") == "Лес")
    click(view, (box[0] - 28, box[1] + box[3] / 2))               # стрелка папки: левее значка
    wait(lambda: "Ёлка" not in texts(view), 20000)
    win.hierarchy.point(hidden)
    wait(lambda: "Ёлка" in texts(view), 20000)
    assert win.hierarchy.state()["pointed"] == hidden
    wait(lambda: win.hierarchy.state()["pointed"] == "", 5000)    # подсветка гаснет сама
    assert not errors(win), errors(win)


@built
def test_plus_opens_the_create_menu_and_makes_nothing_by_itself(game, monkeypatch):     # noqa: F811
    """Её 16.12: «плюсик создаёт новую папку, а не открывает меню для создания нужного объекта». «＋» — меню «Создать»."""
    from animator_hands import Menus
    win = game
    win.resize(1400, 900)
    win.show()
    view = opened(win)
    pause(500)
    scene = win.doc.data["scene"]
    count = len(scene)
    menus = Menus(monkeypatch)
    plus = next(draw["box"] for draw in view.picture.draws if draw.get("text") == "＋")
    spot = (plus[0] + plus[2] / 2, plus[1] + plus[3] / 2)
    click(view, spot)                                             # меню открылось и закрылось без выбора
    wait(lambda: menus.shown, 20000)
    assert "Новая папка" in menus.shown and any(text.startswith("Фигуры") for text in menus.shown), menus.shown
    wait(lambda: not win.extensions.busy, 20000)
    assert len(scene) == count                                    # сам «＋» ничего не создаёт
    menus.pick = "Новая папка"
    click(view, spot)
    wait(lambda: len(scene) == count + 1, 20000)
    assert any(entity["folder"] for entity in scene.values())
    assert not errors(win), errors(win)
