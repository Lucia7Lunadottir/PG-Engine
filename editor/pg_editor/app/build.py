"""Кнопка «Собрать игру»: сохранить, собрать скрипты, упаковать, запустить."""
from pathlib import Path

from PyQt6.QtCore import QObject, QProcess, QUrl
from PyQt6.QtGui import QDesktopServices

from ..core import build_settings
from ..core.document import Document
from ..core.assets.prefab_files import PrefabFiles
from ..engine import scripts
from ..engine.game_build import GameBuilder
from ..engine.scene_sync import whole
from ..kit import tr
from .build_link import BuildLink
from ..core.log import log

FROM_PROJECT = ("input", "mixer")           # это одно на все сцены


def weight(folder):
    return sum(path.stat().st_size for path in Path(folder).rglob("*") if path.is_file()) // (1024 * 1024)


class BuildActions(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.shown = None
        self.opened = None                  # для какого проекта открыто окно
        self.run_after = False
        self.builder = GameBuilder()
        self.scripts = scripts.ScriptBuilder()
        self.builder.step.connect(lambda key, part: self.shown and self.shown.show_step(key, part))
        self.builder.shaders.connect(lambda counts: self.shown and self.shown.show_shaders(counts))
        self.builder.finished.connect(self._finished)
        self.scripts.problem.connect(lambda bad, text: (log.error if bad else log.warning)(text))
        self.scripts.built.connect(self._pack)
        self.scripts.failed.connect(lambda: self._show(str(tr("scripts.failed"))))

    @property
    def workspace(self):
        return self.window.workspace

    @property
    def busy(self):
        return self.builder.busy or self.scripts.busy

    # --- окно ------------------------------------------------------------------------------
    def open(self):
        if not self.workspace.project:
            return self.workspace.explain("assets.no_project")
        if self.shown is None or self.opened != self.workspace.project:
            project = self.opened = self.workspace.project
            # само окно — на C# (engine/src/PG.Editor/Build); здесь его профили и ход сборки
            self.shown = BuildLink(*build_settings.load_profiles(project), build_settings.game(project), build_settings.all_scenes(project))
            self.shown.shown_changed.connect(self.window.extensions.note_changed)
            self.shown.changed.connect(self._save)
            self.shown.build_wanted.connect(self.start)
            self.shown.settings_wanted.connect(lambda: self.window.settings_window.open("Game"))
            self.shown.stop_wanted.connect(self.stop)
            self.shown.folder_wanted.connect(lambda: QDesktopServices.openUrl(QUrl.fromLocalFile(str(build_settings.place(self.shown.values)))))
            self.shown.show_state(self.busy)
        self.shown.known = build_settings.all_scenes(self.workspace.project)        # сцены могли добавить, пока окно было закрыто
        self.window.extensions.windows.open_dialog("build")
        self.window.extensions.note_changed()
        return self.shown

    def _save(self, profiles, active):
        try:
            build_settings.save_profiles(self.workspace.project, profiles, active)
            scripts.write_project(self.workspace.project)       # Defines профиля действуют и в редакторе
        except OSError as error:
            self.workspace.error("file.save_failed", error)

    def _show(self, text):
        if self.shown:
            self.shown.show_end(text)

    # --- сборка -----------------------------------------------------------------------------
    def start(self, run):
        if self.busy or not self.shown:
            return
        self.workspace.finish_typing()
        if not self.window.doc.undo.isClean() and not self.workspace.save():
            return                              # в сборку едет то, что на диске
        self.values = dict(self.shown.values)
        self.run_after = run
        self._save(self.shown.profiles, self.shown.active)
        self.shown.show_step("scripts", 0)
        if scripts.has_scripts(self.workspace.project):
            self.window.controls.write_code()
            self.scripts.build(self.workspace.project, [*build_settings.defines(self.values["defines"]), build_settings.SYSTEM[self.values["target"]]])
        else:
            self._pack()

    def _pack(self):
        project = Path(self.workspace.project)
        try:
            first = Document()
            first.load(project / self.values["scenes"][0])
            prefabs = PrefabFiles()             # свои: чтобы не сбить память открытой сцены
            prefabs.open_project(project)
            prefabs.refresh(first)
        except (OSError, ValueError) as error:
            return self._show(f"{tr('file.open_failed')} {error}")
        for section in FROM_PROJECT:
            first.data[section] = self.window.doc.data[section]
        log.info("%s %s", tr("build.started"), build_settings.place(self.values))
        self.builder.build(project, self.values, {**whole(first, str(project)), "language": ""})

    def game_changed(self):
        """В «Настройках» поменяли название, версию или значок."""
        if self.shown:
            self.shown.show_game(build_settings.game(self.workspace.project))

    def _finished(self, folder, error):
        scripts.write_project(self.workspace.project)           # снова как в редакторе
        if error:
            text = str(tr(error)) if error.startswith("build.") else f"{tr('build.failed')}\n\n{error}"
            log.error(text)
            return self._show(text)
        for problem in self.builder.problems:
            log.warning("%s %s", tr("build.said"), problem)
        text = str(tr("build.done", folder, weight(folder)))
        log.info(text)
        self._show(text)
        if self.run_after and self.values["target"] == build_settings.LINUX:
            QProcess.startDetached(str(Path(folder) / build_settings.safe_name(self.values["name"])), [], folder)

    def stop(self):
        self.scripts.stop()
        self.builder.stop()
        self._show(str(tr("build.stopped")))
