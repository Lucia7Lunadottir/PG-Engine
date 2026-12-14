"""Ошибки сборки C# из «Логики» — на узлах графа (её 11.12, «Логика» до production, пункт 1).

Перед каждой сборкой скриптов все графы пересобираются в C#: номера узлов в метках «// @узел» совпадают с открытыми.
Сборка сказала «Scripts/Logic/Door.cs:12 …» — узел краснеет, текст ошибки — в его подсказке. Двойной щелчок по такой
ошибке в «Консоли» открывает граф на этом узле, а не сгенерированный .cs. Метки ставит сборщик, ищет — core/logic/errors.py."""
from pathlib import Path

from PyQt6.QtCore import QObject

from ..core import layout
from ..core.logic import errors as logic_errors


class LogicProblems(QObject):
    def __init__(self, window, actions, editor):
        super().__init__(window)
        self.window = window
        self.actions = actions
        self.editor = editor
        self.marked = {}
        window.play.building_soon.connect(self._before)
        window.play.builder.problem.connect(self._problem)

    def _project(self):
        return Path(self.window.workspace.project) if self.window.workspace.project else None

    def _before(self):
        """Сейчас соберут скрипты: графы — в C# заново, прошлые красные метки — долой."""
        for item_id in list(self.marked):
            self._mark(item_id, "")
        self.actions.compile_all()

    def _find(self, file, line):
        """(граф, узел в документе) по месту ошибки; None — это не «Логика» или узла уже нет."""
        project = self._project()
        if project is None:
            return None
        path = layout.root(str(project)) / file
        if not path.is_file():
            return None
        text = path.read_text(encoding="utf-8", errors="replace")
        key = logic_errors.source_of(text)
        node = logic_errors.node_at(text, line)
        return (key, node) if key else None

    def _problem(self, bad, message):
        if not bad or not (place := logic_errors.parse(message)):
            return
        found = self._find(place[0], place[1])
        if found and found[1] in self.window.doc.data["logic"]:
            self._mark(found[1], place[2])

    def _mark(self, item_id, text):
        if text:
            self.marked[item_id] = text
        else:
            self.marked.pop(item_id, None)
        if (item := self.editor.view.items_by_id.get(item_id)) is not None and hasattr(item, "show_problem"):
            item.show_problem(text)

    def reveal(self, file, line):
        """Двойной щелчок по ошибке в «Консоли»: True — это «Логика», граф открыт на узле."""
        found = self._find(file, line)
        if not found:
            return False
        key, node = found
        if not (self._project() / key).exists():
            return False                        # граф удалён: открыть нечего (её 12.12), откроется сам .cs
        self.actions.open(self._project() / key)
        if (item := self.editor.view.items_by_id.get(node)) is not None:
            self.window.doc.select("logic", [node])
            self.editor.view.centerOn(item)
            if node in self.marked:
                item.show_problem(self.marked[node])
        return True
