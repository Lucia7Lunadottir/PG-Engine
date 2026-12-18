"""Вкладка «Логика» (Blueprint, её 10.12: «редактор графов не готов»): тот же редактор графов, что у шейдеров и VFX,
файлы .pglogic, а при сохранении каждый открытый граф собирается в компонент C# (core/logic/files.py, code.py)."""
from pathlib import Path

from PyQt6.QtCore import QFile, QObject, QTimer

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
from ..core.free_name import free_path
from .graph_link import GraphLink
from .graphs import GraphActions
from .logic_debugger import LogicDebugger
from .logic_page import LogicPageLink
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
        for key in [file_key for file_key in self.opened if self.project / file_key == gone or gone in (self.project / file_key).parents]:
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
        self.page = LogicPageLink(window.doc, GraphLink(window.doc, "logic"), lambda: window.workspace.project)
        window.logic_graph = self.page.editor           # связка графа «Логики»: по этому имени её находят окно на C# и команды
        window.extensions.watch_graph(self.page.editor)
        self.page.changed.connect(window.extensions.note_changed)      # строка рядом с «Собрать», интерфейсы, типы — окну перечитать
        tab = self.page.editor.host                     # во вкладке — окно на C#: граф и всё, что вокруг него
        call(window.tabs.addTab, tab, tr("tab.logic"))
        self.actions = LogicActions(window.doc, window.workspace, self.page.editor, lambda: window.tabs.setCurrentWidget(tab))
        window.files.open_logic.connect(self.actions.open)
        window.files.deleted.connect(self.actions.deleted)
        window.files.logic_requested.connect(self.actions.new)
        self.actions.made.connect(window.files.rename)
        window.renames.moved_file.connect(self.actions.renamed)
        window.workspace.project_opened.connect(lambda _folder: self.page.interfaces.refresh())
        self.page.editor.touched.connect(lambda: window.inspector.show_section("logic"))     # щёлкнула узел — он в «Свойствах»
        console_lines.traced.append(self._traced)
        self.destroyed.connect(lambda: self._traced in console_lines.traced and console_lines.traced.remove(self._traced))
        self.problems = LogicProblems(window, self.actions, self.page.editor)
        self.debugger = LogicDebugger(window, self.actions, self.page)
        self.names = logic_rename.names(window.doc.data["logic"])
        window.doc.changed.connect(self._renamed)
        self.page.editor.opened.connect(lambda _key: setattr(self, "names", logic_rename.names(window.doc.data["logic"])))   # граф кладётся в документ без сигнала правки
        self.waiting = QTimer(self, interval=300)
        self.waiting.timeout.connect(self._built)

    def build(self, name=""):
        """Сохранить (граф соберётся в C#) и собрать скрипты — как Ctrl+S, потом Ctrl+B. Графа без файла не соберёшь:
        у компонента не было бы имени — поэтому окно сначала спрашивает name (её 10.12: «не даёт назвать, не говорит,
        что нужен файл»). True — сборка пошла."""
        if not self.page.editor.file and not (name and self.new(name, keep=True)):
            return False
        if not self.window.workspace.save():
            return False
        self.window.play.build()
        self.waiting.start()
        return True

    def collapse(self, name):
        """Выделенное — в свой метод name (core/logic/collapse.py): одной правкой. False — нельзя: почему, сказано в строке
        рядом с «Собрать»."""
        doc = self.window.doc
        changes, problem = logic_collapse.collapse(doc.data["logic"], doc.selection["logic"], name.strip())
        if problem:
            self.page.tell(str(tr(problem)))
            return False
        doc.edit("logic.collapse", "logic", changes)
        self.page.tell(str(tr("logic.collapsed")).format(name.strip()))
        return True

    def _renamed(self, section, _ids):
        """Переменную или метод переименовали — узлы со старым именем следом (core/logic/rename.py)."""
        if section != "logic":
            return
        items = self.window.doc.data["logic"]
        before, self.names = self.names, logic_rename.names(items)
        if changes := logic_rename.follow(before, items):
            # следующей правкой, а не внутри этой: отмена Qt не принимает новую команду, пока выполняет текущую
            QTimer.singleShot(0, lambda: self.window.doc.edit("logic.rename", "logic", {change_key: change for change_key, change in changes.items() if change_key in self.window.doc.data["logic"]}))

    def _traced(self, graph, nodes):
        """Игра сказала, что сработало: подсветить, если этот граф сейчас открыт."""
        if graph == self.page.editor.file:
            self.page.editor.flash(nodes)

    def new(self, name, keep=False):
        """Положить логику в Logic/name.pglogic (имя спрашивает окно). keep — взять то, что уже нарисовано без файла."""
        if not self.window.workspace.project:
            self.page.tell(str(tr("logic.no_project")))
            return False
        if not name.strip():
            return False
        items = self.window.doc.data["logic"]
        loose = {item_key: {key: value for key, value in item.items() if key != "file"} for item_key, item in items.items() if not item.get("file")} if keep else {}
        path = free_path(Path(self.window.workspace.project) / "Logic", name_of(name.strip()), logic_files.SUFFIX)
        path.parent.mkdir(parents=True, exist_ok=True)
        logic_files.save(path, loose or logic_files.starter())
        for loose_key in loose:
            items.pop(loose_key)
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
