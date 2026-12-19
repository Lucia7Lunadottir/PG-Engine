"""Шаблоны «2D карты» и «2D карты со связями» — её 19.12: «не шаблоны, а обман, просто визуал… двигать ничего нельзя».
Проверка её путём: проект из лаунчера, «Играть», мышью в окне игры."""
import logging

import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest

from pg_editor.core.log import log
from test_engine import built, wait
from test_play import build, errors, pause

HALF_HEIGHT = 5


class Catch(logging.Handler):
    """Строки журнала редактора: ошибки сборки и игры (как в test_play)."""

    def __init__(self, lines):
        super().__init__()
        self.lines = lines

    def emit(self, record):
        self.lines.append((record.levelname, record.getMessage()))                         # OrthographicSize камеры 2D


@pytest.fixture
def cards(win, tmp_path, request, monkeypatch):
    told, win.told, win.lines = [], [], []
    handler = Catch(win.lines)
    log.addHandler(handler)
    for kind in ("information", "warning", "critical"):
        monkeypatch.setattr(f"pg_editor.app.workspace.QMessageBox.{kind}", lambda *arguments: told.append(arguments[-1]))
    win.resize(1280, 800)
    win.show()
    (tmp_path / "Game").mkdir()                         # лаунчер создаёт папку сам
    win.workspace.make_project(tmp_path / "Game", template=request.param)
    assert not told, told
    build(win)
    assert not errors(win), errors(win)
    win.play.toggle()
    wait(lambda: win.play.playing and win.game_view.image is not None, 60000)
    pause(1500)
    yield win
    win.play.stop()
    log.removeHandler(handler)


def to_screen(view, x, y):
    """Метры мира 2D → точка окна игры."""
    area = view.area()
    aspect = area.width() / area.height()
    return QPointF(area.x() + (x / (HALF_HEIGHT * aspect) + 1) / 2 * area.width(), area.y() + (1 - (y / HALF_HEIGHT + 1) / 2) * area.height()).toPoint()


def pixel(view, x, y):
    """Цвет кадра игры в точке мира."""
    image = view.image
    return image.pixelColor(int((x / (HALF_HEIGHT * image.width() / image.height()) + 1) / 2 * image.width()),
                            int((1 - (y / HALF_HEIGHT + 1) / 2) * image.height()))


def paper(color):
    return color.red() > 200 and color.green() > 190 and color.blue() > 160


def felt(color):
    return color.green() > color.red() + 20 and color.green() < 170


def drag(view, start, end, steps=12, holding=None):
    QTest.mouseMove(view, to_screen(view, *start))
    pause(120)
    QTest.mousePress(view, Qt.MouseButton.LeftButton, pos=to_screen(view, *start))
    pause(120)
    for step in range(1, steps + 1):
        point = (start[0] + (end[0] - start[0]) * step / steps, start[1] + (end[1] - start[1]) * step / steps)
        QTest.mouseMove(view, to_screen(view, *point))
        pause(40)
    if holding:                         # взятая карта видна под мышью, пока её тащат (не уходит за камеру)
        pause(500)
        holding(view, end)
    QTest.mouseRelease(view, Qt.MouseButton.LeftButton, pos=to_screen(view, *end))
    pause(900)


def click(view, place):
    QTest.mouseMove(view, to_screen(view, *place))
    pause(100)
    QTest.mousePress(view, Qt.MouseButton.LeftButton, pos=to_screen(view, *place))
    pause(100)
    QTest.mouseRelease(view, Qt.MouseButton.LeftButton, pos=to_screen(view, *place))
    pause(900)


@built
@pytest.mark.parametrize("cards", ["2d_cards"], indirect=True)
def test_card_from_hand_goes_to_table_and_deck_deals(cards):
    view = cards.game_view
    view.image.save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/cards_start.png")
    assert felt(pixel(view, -2, 2.2))                               # стол пуст
    def seen(view, place):
        view.image.save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/cards_holding.png")
        blank = (place[0] - .4, place[1] - .4)                          # бумага между рисунком и углом
        assert paper(pixel(view, *blank)), pixel(view, *blank).name()
    drag(view, (0, -3.2), (-2, 2.2), holding=seen)                   # средняя карта руки — на стол
    view.image.save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/cards_dragged.png")
    assert paper(pixel(view, -2.4, 1.8)), pixel(view, -2.4, 1.8).name()     # карта легла, где отпустили
    drag(view, (-2, 2.2), (2.5, -3.4))                               # обратно в руку
    assert felt(pixel(view, -2.4, 1.8))
    click(view, (-6.2, 1.6))                                        # колода: верхняя карта — в руку
    click(view, (-6.2, 1.6))
    view.image.save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/cards_dealt.png")
    assert not errors(cards), errors(cards)


def double_click(view, place):
    QTest.mouseMove(view, to_screen(view, *place))
    pause(100)
    for _ in range(2):
        QTest.mousePress(view, Qt.MouseButton.LeftButton, pos=to_screen(view, *place))
        pause(60)
        QTest.mouseRelease(view, Qt.MouseButton.LeftButton, pos=to_screen(view, *place))
        pause(60)
    pause(1200)


@built
@pytest.mark.parametrize("cards", ["2d_cards"], indirect=True)
def test_house_splits_into_parts_and_parts_craft_back(cards):
    """Её 19.12: «противника можно разложить на несколько карт, как дом — на окно, дверь, стены и мебель»; «это похоже на крафт».
    Дом (2.5, 1.6) → Window 0.1, Door 1.7, Walls 3.3, Furniture 4.9; Door → Handle 0.9, Lock 2.5; Lock на Handle → снова Door."""
    view = cards.game_view
    assert felt(pixel(view, 4.9, 1.6))
    double_click(view, (2.5, 1.6))
    view.image.save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/craft_split.png")
    for x in (0.1, 1.7, 3.3, 4.9):
        assert paper(pixel(view, x - .5, 1.1)), (x, pixel(view, x - .5, 1.1).name())       # четыре части легли в ряд
    double_click(view, (1.7, 1.6))                                   # дверь — ещё глубже
    view.image.save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/craft_door_split.png")
    assert paper(pixel(view, 2.0, 1.0))                               # замок
    drag(view, (2.75, 1.6), (1.1, 1.6))                              # замок на ручку — стопка, рецепт двери
    pause(800)
    view.image.save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/craft_door_made.png")
    assert felt(pixel(view, 2.0, 1.0)), pixel(view, 2.0, 1.0).name()  # замка больше нет, на месте ручки — дверь
    assert not errors(cards), errors(cards)


@built
@pytest.mark.parametrize("cards", ["2d_card_links"], indirect=True)
def test_board_card_drags_with_its_links_and_token_walks_roads(cards):
    view = cards.game_view
    view.image.save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/board_start.png")
    assert felt(pixel(view, 4, 4))
    drag(view, (2, 2.4), (4, 4))                                    # «Замок» тащим — связи за ним
    view.image.save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/board_dragged.png")
    assert paper(pixel(view, 4.45, 3.3)), pixel(view, 4.45, 3.3).name()      # низ карты «Замок» — на новом месте
    assert felt(pixel(view, 2, 2.4))                                         # на старом — сукно
    click(view, (2, -2.4))                                          # Пещера: до неё нет дороги от Старта — фишка стоит
    click(view, (-2, 2.4))                                          # Лес: дорога есть — фишка пошла
    pause(800)
    view.image.save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/board_token.png")
    assert not errors(cards), errors(cards)


@built
def test_logic_graph_splits_the_house_and_sees_card_events(win, tmp_path, monkeypatch):
    """Её 19.12: «как это можно использовать в Blueprint?» — действия карты видны в «Логике» (CallComponent: Card, Split),
    события карты — в «Свойствах» (＋ Что вызвать), список Parts — файлы префабов."""
    import json
    from pg_editor.core import schema
    from pg_editor.core.logic import choices as logic_choices
    from test_logic_code import node, wire
    for kind in ("information", "warning", "critical"):
        monkeypatch.setattr(f"pg_editor.app.workspace.QMessageBox.{kind}", lambda *arguments: None)
    win.lines = []
    handler = Catch(win.lines)
    log.addHandler(handler)
    win.resize(1280, 800)
    win.show()
    project = tmp_path / "Game"
    project.mkdir()
    win.workspace.make_project(project, template="2d_cards")
    build(win)
    assert {"Split", "Flip", "ToHand", "ToTable"} <= set(schema.CALLS.get("Card", {})), schema.CALLS.get("Card")
    fields = {field.name: field for field in schema.COMPONENTS["Card"]}
    assert all(fields[name].kind == "event" for name in ("OnClicked", "OnPlayed", "OnDroppedOnCard", "OnSplit")), list(fields)
    assert [(row.name, row.kind) for row in fields["Parts"].item] == [("Value", "file")], fields["Parts"]     # строка списка — файл префаба
    graph = {"start": node("OnStart"), "split": node("CallComponent", Component="Card", Method="Split"), "1": wire("start", "Do", "split", "Do")}
    (project / "SplitAtStart.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(project / "SplitAtStart.pglogic")
    split = next(key for key, value in win.doc.data["logic"].items() if value.get("type") == "CallComponent")
    assert "Split" in logic_choices.options("component_methods:none", win.doc, split)
    win.links.logic.build()
    wait(lambda: "SplitAtStart" in win.links.logic.page.status or errors(win), 90000)
    assert "SplitAtStart" in win.links.logic.page.status, (win.links.logic.page.status, errors(win))
    house = next(key for key, item in win.doc.data["scene"].items() if item["name"] == "House")
    win.doc.select("scene", [house])
    win.inspector.show_section("scene")
    win.inspector.add_component("SplitAtStart")
    win.play.toggle()
    wait(lambda: win.play.playing and win.game_view.image is not None, 60000)
    pause(2000)
    view = win.game_view
    view.image.save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/logic_split.png")
    assert all(paper(pixel(view, x - .5, 1.1)) for x in (0.1, 1.7, 3.3, 4.9))       # «Логика» разобрала дом при старте
    assert not errors(win), errors(win)
    win.play.stop()
    log.removeHandler(handler)
