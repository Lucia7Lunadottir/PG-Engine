"""Вкладка «Логика» (Blueprint, её 10.12: «редактор графов не готов»): тот же редактор графов, что у шейдеров и VFX,
файлы .pglogic, а при сохранении каждый открытый граф собирается в компонент C# (core/logic/files.py, code.py)."""
from pathlib import Path

from PyQt6.QtCore import QFile, QObject, QTimer
from PyQt6.QtWidgets import QInputDialog

from ..core import schema
from ..core.logic import collapse as logic_collapse
from ..core.logic import files as logic_files
from ..core.logic import interfaces as logic_interfaces
from ..core.logic import rename as logic_rename
from ..core.logic import types as logic_types
from ..core.logic.names import name_of
from ..engine.logic_compiler import compile_to
from ..kit import call, tr
from ..core.log import log
from ..engine import console_lines
from ..panels.logic.page import LogicPage
from ..core.free_name import free_path
from .graph_link import GraphLink
from .graphs import GraphActions
from .logic_debugger import LogicDebugger
from .logic_problems import LogicProblems


class LogicActions(GraphActions):
    files = logic_files
    words = "logic"

    def _opened(self, folder):
        logic_interfaces.all_in(folder)         # сначала интерфейсы: обещанные методы по ним знают свои кружки
        logic_types.all_in(folder)              # и свои типы: по ним кружки Make/Break и список типов переменной
        super()._opened(folder)

    def _save(self):
        super()._save()
        self.compile_all()

    def deleted(self, path):
        """Граф (или папку с графами) удалили в «Проекте»: открытые — закрыть, их собранный C# — в корзину следом.
        Иначе граф пересобирался из открытой вкладки, а его C# без графа уже никто не мог поправить (её 12.12)."""
        if not self.workspace.project:
            return
        gone = Path(path).resolve()
        for key in [k for k in self.opened if self.project / k == gone or gone in (self.project / k).parents]:
            self.forget(key)
        for code, key in logic_files.orphans(self.project):
            if self.project / key == gone or gone in (self.project / key).parents:
                for one in (code, Path(f"{code}.meta")):
                    if one.exists():
                        QFile.moveToTrash(str(one))
                log.info(str(tr("logic.code_removed")).format(code.relative_to(self.project).as_posix()))

    def compile_all(self):
        """Каждый открытый граф — в C# (и перед сборкой скриптов: метки узлов совпадут, logic_problems)."""
        if not self.workspace.project:
            return
        nodes = self.files.by_file(self.doc.data[self.files.SECTION])
        for key in self.opened:
            path, problems = compile_to(self.project, key, nodes.get(key, {}))
            for problem in problems:
                log.warning(f"{key}: {problem}")
            log.info(str(tr("logic.compiled")).format(path.relative_to(self.project).as_posix()))


class LogicLink(QObject):
    """Создаёт вкладку и связывает её с «Проектом»: двойной щелчок по .pglogic, «Создать → Логика», кнопка «Собрать»."""

    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.page = LogicPage(window.doc, GraphLink(window.doc, "logic"), lambda: window.workspace.project)
        window.logic_graph = self.page.editor           # связка графа «Логики»: по этому имени её находят окно на C# и команды
        window.extensions.watch_graph(self.page.editor)
        call(window.tabs.addTab, self.page, tr("tab.logic"))
        self.actions = LogicActions(window.doc, window.workspace, self.page.editor, lambda: window.tabs.setCurrentWidget(self.page))
        window.files.open_logic.connect(self.actions.open)
        window.files.deleted.connect(self.actions.deleted)
        window.files.logic_requested.connect(self.actions.new)
        self.actions.made.connect(window.files.rename)
        window.renames.moved_file.connect(self.actions.renamed)
        self.page.build.connect(self.build)
        window.workspace.project_opened.connect(lambda _folder: self.page.interfaces.refresh())
        self.page.new.connect(self.new)
        self.page.collapse.connect(self.collapse)
        self.page.editor.touched.connect(lambda: window.inspector.show_section("logic"))     # щёлкнула узел — он в «Свойствах»
        self.page.variables.list.itemClicked.connect(lambda _item: window.inspector.show_section("logic"))
        console_lines.traced.append(self._traced)
        self.destroyed.connect(lambda: self._traced in console_lines.traced and console_lines.traced.remove(self._traced))
        self.problems = LogicProblems(window, self.actions, self.page.editor)
        self.debugger = LogicDebugger(window, self.actions, self.page)
        self.names = logic_rename.names(window.doc.data["logic"])
        window.doc.changed.connect(self._renamed)
        self.page.editor.opened.connect(lambda _key: setattr(self, "names", logic_rename.names(window.doc.data["logic"])))   # граф кладётся в документ без сигнала правки
        self.waiting = QTimer(self, interval=300)
        self.waiting.timeout.connect(self._built)

    def build(self):
        """Сохранить (граф соберётся в C#) и собрать скрипты — как Ctrl+S, потом Ctrl+B. Графа без файла не соберёшь:
        у компонента не было бы имени — тогда сначала спросим его (её 10.12: «не даёт назвать, не говорит, что нужен файл»)."""
        if not self.page.editor.file and not self.new(keep=True):
            return
        if not self.window.workspace.save():
            return
        self.window.play.build()
        self.waiting.start()

    def collapse(self):
        """Выделенное — в свой метод (core/logic/collapse.py): спросить имя, сделать одной правкой или сказать, почему нельзя."""
        doc = self.window.doc
        name, ok = QInputDialog.getText(self.page, str(tr("logic.collapse")), str(tr("logic.collapse_ask")), text="Method")
        if not ok or not name.strip():
            return
        changes, problem = logic_collapse.collapse(doc.data["logic"], doc.selection["logic"], name.strip())
        if problem:
            return self.page.tell(str(tr(problem)))
        doc.edit("logic.collapse", "logic", changes)
        self.page.tell(str(tr("logic.collapsed")).format(name.strip()))

    def _renamed(self, section, _ids):
        """Переменную или метод переименовали — узлы со старым именем следом (core/logic/rename.py)."""
        if section != "logic":
            return
        items = self.window.doc.data["logic"]
        before, self.names = self.names, logic_rename.names(items)
        if changes := logic_rename.follow(before, items):
            # следующей правкой, а не внутри этой: отмена Qt не принимает новую команду, пока выполняет текущую
            QTimer.singleShot(0, lambda: self.window.doc.edit("logic.rename", "logic", {i: v for i, v in changes.items() if i in self.window.doc.data["logic"]}))

    def _traced(self, graph, nodes):
        """Игра сказала, что сработало: подсветить, если этот граф сейчас открыт."""
        if graph == self.page.editor.file:
            self.page.editor.flash(nodes)

    def new(self, keep=False):
        """Спросить имя и положить логику в Logic/Имя.pglogic. keep — взять то, что уже нарисовано без файла."""
        if not self.window.workspace.project:
            self.page.tell(str(tr("logic.no_project")))
            return False
        name, ok = QInputDialog.getText(self.page, str(tr("logic.name_title")), str(tr("logic.name_ask")), text="Logic")
        if not ok or not name.strip():
            return False
        items = self.window.doc.data["logic"]
        loose = {i: {k: v for k, v in item.items() if k != "file"} for i, item in items.items() if not item.get("file")} if keep else {}
        path = free_path(Path(self.window.workspace.project) / "Logic", name_of(name.strip()), logic_files.SUFFIX)
        path.parent.mkdir(parents=True, exist_ok=True)
        logic_files.save(path, loose or logic_files.starter())
        for i in loose:
            items.pop(i)
        self.actions.open(path)
        return True

    def _built(self):
        if self.window.play.building:
            return
        self.waiting.stop()
        key = self.page.editor.file
        name = name_of(Path(key).stem) if key else ""
        known = name in schema.COMPONENTS
        self.page.tell(str(tr("logic.built")).format(name, name) if known else str(tr("logic.not_built")))
