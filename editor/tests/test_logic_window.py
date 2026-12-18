"""Вкладка «Логика» — окно на C# (engine/src/PG.Editor/LogicPage) в своей вкладке, мышью и клавишами, как им пользуется она:
каждая кнопка полосы «Собрать» и панели справа хотя бы раз. Что граф собирает и как переименования идут по ссылкам —
test_logic.py; сам граф мышью — test_graph_window.py."""
import os
from pathlib import Path

import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest

from graph_hands import GraphHands
from helpers import run
from test_engine import built, wait
from test_play import errors, game, pause                        # noqa: F401


class LogicHands(GraphHands):
    """Руки у вкладки «Логика»: щёлкнуть по надписи и ответить на вопрос об имени."""

    def choose(self, text, last=False):
        """Щёлкнуть по кнопке или строке с такой надписью (last — по последней из одинаковых)."""
        wait(lambda: text in self.texts(), 20000)
        self.reach(text, last)
        x, y, width, height = self.box_of(text, last)
        self.click(QPointF(x + width / 2, y + height / 2))
        pause(250)

    def reach(self, text, last):
        """Панель справа высокая: докрутить её колесом, пока надпись не окажется на виду (как делает она)."""
        over_side = QPointF(self.view.width() - 100, self.view.height() / 2)
        for _ in range(40):
            x, y, width, height = self.box_of(text, last)
            if y + height < self.view.height() - 4:
                return
            self.wheel(over_side, -1)
            pause(120)
        raise AssertionError(f"не докрутить до «{text}»")

    def answer(self, question, text, key=Qt.Key.Key_Return):
        """Дождаться вопроса об имени, допечатать text к тому, что уже стоит в поле, и нажать Enter (или Escape)."""
        wait(lambda: self.asked(question), 20000)
        wait(lambda: self.view.keys.typing, 20000)              # окно сказало: в нём печатают
        self.view.setFocus()
        QTest.keyClicks(self.view, text)
        QTest.keyClick(self.view, key)
        wait(lambda: not self.asked(question), 20000)

    def asked(self, question):
        """Виден ли вопрос: в узкой панели он переносится, поэтому ищем его первую строку."""
        return any(len(text) > 8 and question.startswith(text) for text in self.texts())

    def shot(self, name):
        """Снимок вкладки — посмотреть глазами: PG_SHOT=/папка."""
        if folder := os.environ.get("PG_SHOT"):
            self.view.grab().save(str(Path(folder) / f"{name}.png"))


NAME = "Как назвать? Это же имя будет у компонента:"
INTERFACE = "Имя интерфейса (обычно с I: IInteractable, IDamageable):"
TYPE = "Имя (латиницей, как в C#):"


@pytest.fixture
def hands(game):                                                 # noqa: F811
    """Проект открыт, вкладка «Логика» показана: граф ещё без файла."""
    win = game
    win.resize(1700, 950)
    win.show()
    page = win.links.logic.page
    win.tabs.setCurrentWidget(page.editor.host)
    made = LogicHands(win, "logic")
    wait(lambda: "▶ Собрать" in made.texts() and "Переменные" in made.texts(), 30000)
    pause(500)
    assert win.tabs.currentWidget() is page.editor.host          # окно — в своей вкладке, не отдельным окном
    return made


@built
def test_bar_new_logic_collapse_and_build(hands):
    win, page, home = hands.win, hands.win.links.logic.page, Path(hands.win.workspace.project)
    assert any("без файла" in text for text in hands.texts())    # строка рядом с «Собрать» говорит, что нужен файл
    hands.choose("＋ Новая логика")
    hands.answer(NAME, "X", Qt.Key.Key_Escape)                   # передумала — файла нет
    assert not list(home.glob("Logic/*.pglogic"))
    hands.choose("＋ Новая логика")
    hands.answer(NAME, "A")                                      # в поле уже стоит Logic
    wait(lambda: page.editor.file == "Logic/LogicA.pglogic", 20000)
    wait(lambda: "LogicA.pglogic" in hands.texts() and "Turn" in " ".join(hands.texts()), 20000)        # заготовка видна в графе
    hands.shot("logic_new")
    turn = hands.id_of("Turn")
    run(win, "graph_select", section="logic", ids=[turn])
    count = win.doc.undo.count()
    hands.choose("Свернуть в метод")
    hands.answer("Имя нового метода:", "1")
    wait(lambda: any(node["type"] == "Method" and node["values"]["Name"] == "Method1" for node in win.doc.data["logic"].values()), 20000)
    assert win.doc.undo.count() == count + 1                     # одна отмена
    wait(lambda: any("Method1" in text for text in hands.texts()), 20000)        # и об этом сказано рядом с «Собрать»
    hands.choose("▶ Собрать")
    wait(lambda: "LogicA" in page.status, 90000)                 # собрано: компонент с именем логики
    wait(lambda: any("LogicA" in text and "Собрано" in text for text in hands.texts()), 20000)
    assert (home / "Scripts/Logic/LogicA.cs").exists()
    assert not errors(win), errors(win)


@built
def test_build_of_a_graph_without_a_file_asks_its_name(hands):
    win, page, home = hands.win, hands.win.links.logic.page, Path(hands.win.workspace.project)
    page.editor.edits.add("OnStart", 0, 0)                       # нарисовала, не создав файла
    wait(lambda: "OnStart" in hands.texts(), 20000)
    hands.choose("▶ Собрать")
    hands.answer(NAME, "")                                       # спросило имя: Logic
    wait(lambda: page.editor.file == "Logic/Logic.pglogic", 20000)
    wait(lambda: "Logic" in page.status and (home / "Scripts/Logic/Logic.cs").exists(), 90000)
    assert not [node for node in win.doc.data["logic"].values() if not node.get("file")]          # граф переехал в файл
    assert not errors(win), errors(win)


@built
def test_side_variables_interfaces_and_types(hands):
    win, page, home = hands.win, hands.win.links.logic.page, Path(hands.win.workspace.project)
    doc = win.doc
    run(win, "logic_new", name="Door")
    wait(lambda: "Door.pglogic" in hands.texts(), 20000)
    pause(300)
    hands.choose("＋ Переменная")                                # переменная: узел с именем, выделена, в «Свойствах»
    wait(lambda: "Variable   ·   float" in hands.texts(), 20000)
    variable = page.variables.state()[0]["id"]
    assert doc.selection["logic"] == [variable] and win.inspector.section == "logic"
    doc.select("logic", [])
    hands.choose("Variable   ·   float")                         # щелчок по строке — выделена
    wait(lambda: doc.selection["logic"] == [variable], 20000)

    hands.choose("＋ Интерфейс")
    hands.answer(INTERFACE, "")                                  # в поле уже стоит IInteractable
    wait(lambda: (home / "Logic/IInteractable.pginterface").exists(), 20000)
    wait(lambda: "IInteractable" in hands.texts() and "Этот граф реализует" in hands.texts(), 20000)
    assert (home / "Scripts/Logic/IInteractable.cs").exists()    # его C# собран сразу
    hands.choose("Этот граф реализует")                          # галочка: узел Implements, одна отмена
    wait(lambda: page.interfaces.marks("IInteractable"), 20000)
    hands.choose("Переименовать")
    hands.answer(INTERFACE, "2")
    wait(lambda: (home / "Logic/IInteractable2.pginterface").exists(), 20000)
    mark = page.interfaces.marks("IInteractable2")[0]
    assert doc.data["logic"][mark]["values"]["Interface"] == "IInteractable2"            # ссылка в графе — следом
    wait(lambda: "＋" in hands.texts(), 20000)
    hands.choose("＋")                                           # «＋» под методами: ещё один метод
    wait(lambda: len(page.interfaces.methods) == 2, 20000)
    hands.choose("↓")                                            # первый метод — ниже (оба Interact: порядок тот же, файл записан)
    hands.choose("✕")                                            # и убрать его
    wait(lambda: len(page.interfaces.methods) == 1, 20000)

    hands.choose("＋ Перечисление")
    hands.answer(TYPE, "")                                       # State
    wait(lambda: (home / "Logic/State.pgtype").exists(), 20000)
    hands.choose("＋ Структура")
    hands.answer(TYPE, "")                                       # Stats
    wait(lambda: (home / "Logic/Stats.pgtype").exists() and page.types.chosen.stem == "Stats", 20000)
    wait(lambda: "Stats   ·   структура" in hands.texts() and "State   ·   перечисление" in hands.texts(), 20000)
    hands.shot("logic_side")
    hands.choose("State   ·   перечисление")                     # выбрала перечисление — ниже его значения
    wait(lambda: page.types.chosen.stem == "State", 20000)
    hands.choose("Переименовать тип")
    hands.answer(TYPE, "X")
    wait(lambda: (home / "Logic/StateX.pgtype").exists() and not (home / "Logic/State.pgtype").exists(), 20000)
    wait(lambda: "StateX   ·   перечисление" in hands.texts(), 20000)
    hands.choose("＋", last=True)                                # «＋» под значениями перечисления
    wait(lambda: page.types.rows() == [{"Name": "Idle"}, {"Name": "Walk"}, {"Name": "Value"}], 20000)
    assert not errors(win), errors(win)
