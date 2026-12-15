"""Вкладка «Логика» (Blueprint): что показывает её окно, кроме самого графа, — полоска «Собрать» с подсказкой, справа
переменные, интерфейсы и свои типы (её 10.12: «как пользоваться непонятно, сохранять непонятно как»).

Окно — на C#: engine/src/PG.Editor/LogicPage (оно же рисует граф). Раньше это была вкладка на Qt (panels/logic) — её нет
с 16.12.2026; имена, за которые держится остальной редактор (editor, variables, interfaces, types, tell), прежние.
Команды для окна — app/remote_logic.py."""
from PyQt6.QtCore import QObject, pyqtSignal

from ..kit import tr
from .logic_interfaces import LogicInterfaces
from .logic_types import LogicTypes
from .logic_variables import LogicVariables


class LogicPageLink(QObject):
    changed = pyqtSignal()          # окну — перечитать то, что вокруг графа

    def __init__(self, doc, editor, project=lambda: None):
        """editor — связка графа «Логики» (app/graph_link.py): во вкладке стоит её место (editor.host).
        project — функция: папка открытого проекта (интерфейсы и типы лежат в нём)."""
        super().__init__(editor)
        self.editor = editor
        self.project = project
        self.status = ""            # что сейчас происходит: строка рядом с «Собрать»
        self.variables = LogicVariables(doc, editor)
        self.interfaces = LogicInterfaces(doc, editor, project)
        self.types = LogicTypes(doc, editor, project)
        self.interfaces.changed.connect(self.changed)
        self.types.changed.connect(self.changed)
        editor.opened.connect(lambda key: self.tell("" if key else str(tr("logic.no_file"))))

    def tell(self, text):
        """Сказать в строке рядом с «Собрать»."""
        self.status = text
        self.changed.emit()

    def state(self):
        """Всё, что окно показывает вокруг графа."""
        return {"file": self.editor.file, "project": bool(self.project()), "status": self.status,
                "variables": self.variables.state(), "interfaces": self.interfaces.state(), "types": self.types.state()}
