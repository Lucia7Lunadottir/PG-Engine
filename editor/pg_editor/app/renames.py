"""Файл переименовали в «Проекте» или переложили файловым менеджером: паспорт едет следом, ссылки исправляются."""
from pathlib import Path

from PyQt6.QtCore import QObject, Qt, pyqtSignal
from PyQt6.QtGui import QGuiApplication

from ..core import asset_meta
from ..core.asset_index import AssetIndex
from ..kit import tr
from ..panels.console.panel import log

SECTIONS = ("data", "materials", "models", "clips", "controllers", "pages")     # разделы документа, где ключ — путь к файлу


class Renames(QObject):
    moved_file = pyqtSignal(str, str)       # прежний ключ, новый

    def __init__(self, doc, workspace, files):
        super().__init__(workspace)
        self.doc, self.workspace = doc, workspace
        files.model.fileRenamed.connect(self._renamed)
        files.ops.moved.connect(lambda old, new: self.moved(Path(old), Path(new)))     # переложили в «Проекте»: мышью или вырезать-вставить
        workspace.project_opened.connect(lambda _folder: self.check())
        # вернулась в редактор (например, из файлового менеджера) — посмотреть, что переложили без него
        QGuiApplication.instance().applicationStateChanged.connect(lambda state: state == Qt.ApplicationState.ApplicationActive and self.check())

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
        a, b = old.relative_to(project).as_posix(), new.relative_to(project).as_posix()
        for section in SECTIONS:
            data = self.doc.data[section]
            self.doc.data[section] = {asset_meta.relinked(k, a, b): asset_meta.relinked(v, a, b) for k, v in data.items()}
        self.moved_file.emit(a, b)
        scene = self.doc.data["scene"]
        changes = {i: r for i, e in scene.items() if (r := asset_meta.relinked(e, a, b)) != e}
        if changes:
            self.doc.edit("assets.relinked", "scene", changes)
        # открытую сцену правит документ: её файл запишется при сохранении
        files = asset_meta.relink_files(project, a, b, skip={Path(self.doc.path)} if self.doc.path else ())
        if changes or files:
            log.info("%s %s → %s", tr("assets.relinked"), a, b)
