"""Окно «Слои и теги» — на C# (engine/src/PG.Editor/Layers). Здесь — оно в редакторе: открывается по меню отдельным окном,
показывает слои и теги проекта, галочка таблицы меняет файл. Что редактор делает по просьбе окна — test_layout_folders.py."""
import os

from helpers import run
from pg_editor.core import layers
from test_engine import built, wait
from test_play import errors, game, pause  # noqa: F401

VIEW = "builtin:layers"


def texts(view):
    return [draw["text"] for draw in view.picture.draws if draw.get("text")]


def click(win, view, at):
    for held in (False, True, False):
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": held})
    wait(lambda: not win.extensions.busy, 20000)


def middle(view, text, last=False):
    boxes = [draw["box"] for draw in view.picture.draws if draw.get("text") == text]
    box = boxes[-1 if last else 0]
    return box[0] + box[2] / 2, box[1] + box[3] / 2


@built
def test_layers_window_is_shown_and_edits_the_project(game):     # noqa: F811
    win = game
    for name in ("Enemy", "Wall"):
        assert run(win, "layers_add", kind="layers", name=name)
    assert run(win, "layers_add", kind="tags", name="Player")
    win.show_layers()
    view = win.extensions.windows.views[VIEW]
    dialog = win.extensions.windows.dialogs["layers"]
    wait(lambda: {"Слои", "Теги", "Кто с кем сталкивается", "Default", "Enemy", "Wall", "Player"} <= set(texts(view)), 30000)
    assert dialog.isVisible()
    pause(500)
    # таблица: заголовки столбцов — слои с конца (Wall, Enemy, Default), сбоку — по порядку. Клетка «Enemy + Wall» — под
    # заголовком «Wall» в строке «Enemy». «Wall» и «Enemy» есть ещё и в списке слоёв слева: в таблице они правее
    walls = sorted((draw["box"] for draw in view.picture.draws if draw.get("text") == "Wall"), key=lambda box: box[1])
    enemies = sorted((draw["box"] for draw in view.picture.draws if draw.get("text") == "Enemy"), key=lambda box: box[0])
    head = walls[0]                                              # самый верхний «Wall» — заголовок столбца
    side = next(enemy for enemy in enemies if enemy[0] > 400 and enemy[1] > head[1] + 20)      # «Enemy» в таблице, ниже заголовков — строка
    cell = (head[0] + head[2] / 2, side[1] + side[3] / 2)
    click(win, view, cell)
    project = win.workspace.project
    wait(lambda: layers.load(project)["ignore"] == [["Enemy", "Wall"]], 20000)
    click(win, view, cell)
    wait(lambda: layers.load(project)["ignore"] == [], 20000)
    if os.environ.get("PG_SHOT"):
        run(win, "layers_collide", a="Enemy", b="Wall", on=False)
        pause(600)
        dialog.grab().save(os.environ["PG_SHOT"])
    assert win.show_layers() is win.layers and not errors(win), errors(win)
