"""Вкладка «Логика» (Blueprint, её 10.12: «редактор графов не готов»): тот же редактор графов, что у шейдеров и VFX,
файлы .pglogic, а при сохранении каждый открытый граф собирается в компонент C# (core/logic_files.py, logic_code.py)."""
from PyQt6.QtCore import QObject

from ..core import logic_files
from ..kit import call, tr
from ..panels.console.panel import log
from ..panels.graph.panel import GraphEditor
from .graphs import GraphActions


class LogicActions(GraphActions):
    files, words = logic_files, "logic"

    def _save(self):
        super()._save()
        if not self.workspace.project:
            return
        nodes = self.files.by_file(self.doc.data[self.files.SECTION])
        for key in self.opened:
            path, problems = logic_files.compile_to(self.project, key, nodes.get(key, {}))
            for problem in problems:
                log.warning(f"{key}: {problem}")
            log.info(str(tr("logic.compiled")).format(path.relative_to(self.project).as_posix()))


class LogicLink(QObject):
    """Создаёт вкладку и связывает её с «Проектом»: двойной щелчок по .pglogic, «Создать → Логика»."""

    def __init__(self, window):
        super().__init__(window)
        self.page = GraphEditor(window.doc, "logic")
        call(window.tabs.addTab, self.page, tr("tab.logic"))
        self.actions = LogicActions(window.doc, window.workspace, self.page, lambda: window.tabs.setCurrentWidget(self.page))
        window.files.open_logic.connect(self.actions.open)
        window.files.logic_requested.connect(self.actions.new)
        self.actions.made.connect(window.files.rename)
        window.renames.moved_file.connect(self.actions.renamed)
