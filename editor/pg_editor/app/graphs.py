"""Связывает вкладки графов с их файлами: «Шейдеры» — .pgshader, «VFX» — .pgvfx."""
from pathlib import Path

from PyQt6.QtCore import QObject, Qt, QTimer, pyqtSignal, pyqtSlot
from PyQt6.QtGui import QGuiApplication

from ..core import graph_kinds
from ..core.assets import asset_meta, shader_code, shader_files, vfx_files
from ..core.assets.kind_graph_files import FILES as KIND_FILES
from ..kit import tr
from ..core.free_name import free_path


class GraphActions(QObject):
    files = None                    # модуль, который умеет читать и писать такие файлы
    words = ""                      # начало ключей перевода

    made = pyqtSignal(str)          # создан файл: его надо назвать

    def __init__(self, doc, workspace, editor, show):
        """show() — переключиться на вкладку."""
        super().__init__(workspace)
        self.doc = doc
        self.workspace = workspace
        self.editor = editor
        self.show = show
        self.opened = set()
        workspace.project_opened.connect(self._opened)
        workspace.saving.connect(self._save)
        doc.changed.connect(lambda section, _ids: section == self.files.SECTION and self._learn())
        doc.loaded.connect(self._reopen)

    @property
    def project(self):
        return Path(self.workspace.project).resolve()

    def _opened(self, _folder):
        self.files.forget()
        self.opened.clear()
        if self.editor.previews:
            self.editor.previews.project = self.project
        self.editor.open_file("")
        for path in self.project.rglob(f"*{self.files.SUFFIX}"):
            try:
                self.files.learn(path.relative_to(self.project).as_posix(), self.files.load(path))
            except (OSError, ValueError):
                continue                    # скажем, когда его откроют

    def _learn(self):
        """Что графы дают другим (поля, методы). Поменялось то, от чего зависят кружки узлов (методы для CallOn) —
        холст перечитывает узлы после этой правки: сам он уже обновился раньше, чем мы узнали новое."""
        changed = [self.files.learn(key, nodes) for key, nodes in self.files.by_file(self.doc.data[self.files.SECTION]).items()]
        if any(changed):
            QTimer.singleShot(0, self.editor.refresh)

    def _reopen(self):
        """Открыли другую сцену: граф на вкладке остаётся."""
        key = self.editor.file
        self.opened.clear()
        self.editor.open_file("")
        if key and self.workspace.project and (self.project / key).exists():
            self._read(key)

    def _save(self):
        if not self.workspace.project:
            return
        nodes = self.files.by_file(self.doc.data[self.files.SECTION])
        for key in [file_key for file_key in self.opened if not (self.project / file_key).exists()]:
            self.forget(key)                    # файл удалили, пока граф был открыт: не создавать его заново
        for key in self.opened:
            self.files.save(self.project / key, nodes.get(key, {}))

    def forget(self, key):
        """Граф удалён: его узлы — из документа (без отмены: файла уже нет), вкладка — пустая."""
        self.opened.discard(key)
        items = self.doc.data[self.files.SECTION]
        for item in [item_key for item_key, item in items.items() if item.get("file") == key]:
            items.pop(item)
        if self.editor.file == key:
            self.editor.open_file("")

    def _read(self, key):
        if key not in self.opened:
            try:
                self.doc.data[self.files.SECTION].update(self.files.with_file(self.files.load(self.project / key), key))
            except (OSError, ValueError) as error:
                return self.workspace.error(f"{self.words}.bad", error)
            self.opened.add(key)
            self._learn()
        self.editor.open_file(key)

    def open(self, path):
        self._read(Path(path).resolve().relative_to(self.project).as_posix())
        self.show()

    def new(self, folder):
        path = free_path(folder, str(tr(f"{self.words}.name")), self.files.SUFFIX)
        nodes = self.files.starter()
        try:
            self.files.save(path, nodes)
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        self.files.learn(path.resolve().relative_to(self.project).as_posix(), nodes)
        self.made.emit(str(path))

    def renamed(self, old, new):
        """Файл или папку переименовали: открытые графы едут следом, иначе при сохранении вернулся бы старый файл."""
        def fresh(key):
            return asset_meta.relinked(key, old, new)
        items = self.doc.data[self.files.SECTION]
        for item in [item_key for item_key, item in items.items() if item.get("file") and fresh(item["file"]) != item["file"]]:
            items[item] = {**items[item], "file": fresh(items[item]["file"])}
        self.opened = {fresh(key) for key in self.opened}
        for store in self.files.stores():
            known = {fresh(key): fields for key, fields in store.items()}
            store.clear()
            store.update(known)
        if fresh(self.editor.file) != self.editor.file:
            self.editor.open_file(fresh(self.editor.file))


class ShaderActions(GraphActions):
    """Ещё и шейдеры кодом (.pgsl): их правят в другой программе, поэтому поля перечитываются, когда возвращаешься в редактор."""
    files = shader_files
    words = "shader"

    def __init__(self, doc, workspace, editor, show):
        super().__init__(doc, workspace, editor, show)
        # методом, не лямбдой: приложение живёт дольше окна (лямбда звала бы удалённый объект)
        QGuiApplication.instance().applicationStateChanged.connect(self._woke)

    @pyqtSlot(Qt.ApplicationState)
    def _woke(self, state):
        """Вернулась в редактор — перечитать поля шейдеров кодом: их могли поправить в другой программе."""
        if state == Qt.ApplicationState.ApplicationActive:
            self.learn_code()

    def _opened(self, folder):
        super()._opened(folder)
        self.learn_code()

    def learn_code(self):
        if not self.workspace.project:
            return
        for path in self.project.rglob(f"*{shader_code.SUFFIX}"):
            key = path.relative_to(self.project).as_posix()
            if not any(part.startswith(".") for part in Path(key).parts):
                shader_code.learn(self.project, key)


class VfxActions(GraphActions):
    files = vfx_files
    words = "vfx"


class KindGraphActions(GraphActions):
    """Свои виды графов ([GraphKind] на C#): вкладка «Граф» открывает файл любого такого вида, вид — по расширению."""
    files = KIND_FILES
    words = "graph"

    def _opened(self, _folder):
        self.opened.clear()
        self.editor.open_file("")

    def new(self, folder, kind_name=""):
        """Новый файл графа этого вида в папке; сразу ждёт имени."""
        kind = graph_kinds.KINDS.get(kind_name)
        if kind is None:
            return self.workspace.error("graph.bad", kind_name)
        path = free_path(folder, kind.title, kind.suffix)
        try:
            self.files.save(path, self.files.starter())
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        self.made.emit(str(path))
