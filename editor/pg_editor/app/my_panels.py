"""Свои панели проекта: файлы Editor/*.pgpanel. Сохранили файл — панель обновилась."""
from pathlib import Path

from PyQt6.QtCore import QFileSystemWatcher, QObject, Qt, QTimer, pyqtSignal
from PyQt6.QtWidgets import QDockWidget

from ..core.assets import panel_file
from ..kit import tr
from ..core.log import log
from ..core.free_name import free_path
from ..panels.extensions.xml_panel import XmlPanel
from .remote_base import RemoteError
from .remote_commands import RemoteCommands

FOLDER = "Editor"


class MyPanels(QObject):
    changed = pyqtSignal()

    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.docks = {}
        self.folder = None
        self.commands = RemoteCommands(window)
        self.watch, self.later = QFileSystemWatcher(self), QTimer(self)
        self.later.setSingleShot(True)
        self.later.setInterval(150)             # редакторы пишут файл в несколько приёмов
        self.later.timeout.connect(self.reload)
        for signal in (self.watch.fileChanged, self.watch.directoryChanged):
            signal.connect(lambda _path: self.later.start())
        window.workspace.project_opened.connect(self._opened)

    def _opened(self, folder):
        self.folder = Path(folder) / FOLDER
        for path in list(self.docks):
            self._remove(path)
        self.reload()

    def reload(self):
        if self.folder is None:
            return
        found = sorted(self.folder.glob(f"*{panel_file.SUFFIX}")) if self.folder.is_dir() else []
        for path in [dock for dock in self.docks if dock not in found]:
            self._remove(path)
        for path in found:
            self._show(path)
        watched = [str(path) for path in (self.folder.parent, *([self.folder] if self.folder.is_dir() else []), *found, *self.folder.glob("*.qss"))]
        if new := [path for path in watched if path not in self.watch.files() + self.watch.directories()]:
            self.watch.addPaths(new)
        self.changed.emit()

    def _show(self, path):
        dock = self.docks.get(path) or self._make(path)
        panel = dock.widget()
        style = path.with_suffix(".qss")
        try:
            node = panel_file.parse(path.read_text(encoding="utf-8"))
            dock.setWindowTitle(node.values.get("title", path.stem))
            panel.show_panel(node, style.read_text(encoding="utf-8") if style.exists() else "")
        except (OSError, ValueError) as error:
            panel.show_error(str(error))

    def _make(self, path):
        dock = QDockWidget(path.stem)
        panel = XmlPanel(self.window.doc)
        dock.setObjectName(f"my:{path.stem}")
        panel.project = self.folder.parent
        panel.run.connect(self.run)
        dock.setWidget(panel)
        self.docks[path] = dock
        self.window.addDockWidget(Qt.DockWidgetArea.RightDockWidgetArea, dock)
        self.window.tabifyDockWidget(self.window.docks["inspector"], dock)
        return dock

    def _remove(self, path):
        dock = self.docks.pop(path)
        self.window.removeDockWidget(dock)
        dock.deleteLater()

    def new(self):
        """Новая панель с примером внутри."""
        if self.folder is None:
            return self.window.workspace.explain("assets.no_project")
        try:
            self.folder.mkdir(exist_ok=True)
            path = free_path(self.folder, str(tr("panels.name")), panel_file.SUFFIX)
            path.write_text(panel_file.TEMPLATE, encoding="utf-8")
        except OSError as error:
            return self.window.workspace.error("file.save_failed", error)
        self.reload()
        self.docks[path].raise_()
        log.info("%s %s", tr("panels.made"), path.relative_to(self.folder.parent))

    def run(self, text):
        """Нажали кнопку панели."""
        doc = self.window.doc
        try:
            for name, values in panel_file.commands(text, [entity_id for entity_id in doc.selection["scene"] if entity_id in doc.data["scene"]]):
                self.commands.run(name, values)
        except (RemoteError, panel_file.PanelError) as error:
            log.error(str(error))
