"""Файл переименовали в «Проекте» или переложили файловым менеджером: паспорт едет следом, ссылки исправляются."""
from pathlib import Path

from PyQt6.QtCore import QObject, Qt, pyqtSignal, pyqtSlot
from PyQt6.QtGui import QGuiApplication

from ..core.assets import asset_meta, script_files
from ..core import schema
from ..core.assets.asset_index import AssetIndex
from ..kit import tr
from ..core.log import log

SECTIONS = ("data", "materials", "models", "textures", "clips", "controllers", "pages")     # разделы документа, где ключ — путь к файлу


class Renames(QObject):
    moved_file = pyqtSignal(str, str)       # прежний ключ, новый

    def __init__(self, doc, workspace, files):
        super().__init__(workspace)
        self.doc = doc
        self.workspace = workspace
        files.renamed.connect(self._renamed)
        files.ops.moved.connect(lambda old, new: self.moved(Path(old), Path(new)))     # переложили в «Проекте»: мышью или вырезать-вставить
        workspace.project_opened.connect(lambda _folder: self.check())
        # вернулась в редактор (например, из файлового менеджера) — посмотреть, что переложили без него.
        # Методом, не лямбдой: приложение живёт дольше окна, и связь с методом Qt разорвёт сам, когда окно удалят
        QGuiApplication.instance().applicationStateChanged.connect(self._woke)

    @pyqtSlot(Qt.ApplicationState)
    def _woke(self, state):
        """Приложение снова активно — проверить, не переложили ли файлы снаружи."""
        if state == Qt.ApplicationState.ApplicationActive:
            self.check()

    def check(self):
        """Файлы, переложенные не в редакторе: ссылки на них исправить так же, как при переименовании."""
        if not self.workspace.project:
            return
        project = Path(self.workspace.project)
        for old, new in AssetIndex(project).moves():
            self.moved(project / old, project / new)

    def _renamed(self, folder, old, new):
        if self.workspace.project:
            self.moved(Path(folder) / old, Path(folder) / new)

    def moved(self, old, new):
        project = Path(self.workspace.project).resolve()
        if not old.is_relative_to(project):
            return
        for suffix in (asset_meta.SUFFIX, ".pgmodel"):
            paper = Path(f"{old}{suffix}")
            if paper.exists() and not Path(f"{new}{suffix}").exists():
                paper.rename(f"{new}{suffix}")
        old_path = old.relative_to(project).as_posix()
        new_path = new.relative_to(project).as_posix()
        relink(self.doc, project, old_path, new_path, after=lambda: self.moved_file.emit(old_path, new_path))


def relink(doc, project, old_path, new_path, after=None):
    """Все ссылки на файл a (ключ от папки проекта) — на b: в открытом документе (с отменой) и в файлах проекта.
    Так же, когда .anim переводят в свой клип («Править» в окне «Анимация»): дальше играет и правится он."""
    for section in SECTIONS:
        data = doc.data[section]
        doc.data[section] = {asset_meta.relinked(key, old_path, new_path): asset_meta.relinked(value, old_path, new_path) for key, value in data.items()}
    if after:
        after()
    scene = doc.data["scene"]
    changes = {key: renamed for key, value in scene.items() if (renamed := asset_meta.relinked(value, old_path, new_path)) != value}
    if changes:
        doc.edit("assets.relinked", "scene", changes)
    # открытую сцену правит документ: её файл запишется при сохранении
    files = asset_meta.relink_files(project, old_path, new_path, skip={Path(doc.path)} if doc.path else ())
    if changes or files:
        log.info("%s %s → %s", tr("assets.relinked"), old_path, new_path)
    return bool(changes or files)


class ScriptWatch(QObject):
    """Скрипт удалили (в «Проекте» или файловым менеджером): его компоненты до следующей сборки — «скрипт не найден»,
    а не обычные карточки, будто ничего не случилось."""
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        window.workspace.project_opened.connect(lambda _folder: self.check())
        # методом, не лямбдой: приложение живёт дольше окна, а подписку метода Qt снимет вместе с этим объектом
        QGuiApplication.instance().applicationStateChanged.connect(self._woke)
        window.files.ops.moved.connect(lambda *_: self.check())

    @pyqtSlot(Qt.ApplicationState)
    def _woke(self, state):
        if state == Qt.ApplicationState.ApplicationActive:
            self.check()

    def check(self):
        project = self.window.workspace.project
        if not project:
            return
        declared = script_files.declared(project)
        gone = {name for name in schema.COMPONENTS if schema.is_project_component(name) and name not in declared}
        if gone:
            schema.forget_project_components(gone)
            self.window.inspector.refresh()
            self.window.extensions.note_selection()        # те же объекты, но другие карточки: «Свойствам» перестроиться
            self.window.extensions.send_schema()
