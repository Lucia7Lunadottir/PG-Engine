"""Кнопка «Играть»: собрать скрипты, запустить игру, остановить."""
from PyQt6.QtCore import QObject, pyqtSignal

from ..core.sections import SECTIONS
from ..engine import scripts
from ..engine.play import PlaySession
from ..kit import tr
from ..panels.console import log


class PlayController(QObject):
    changed = pyqtSignal()              # началось, закончилось или собирается

    def __init__(self, doc, workspace, view):
        super().__init__(view)
        self.doc, self.workspace, self.view = doc, workspace, view
        self.session, self.play_after_build = None, False
        self.builder = scripts.ScriptBuilder()
        self.builder.problem.connect(lambda bad, text: (log.error if bad else log.warning)(text))
        self.builder.built.connect(self._built)
        self.builder.failed.connect(self._failed)
        workspace.project_opened.connect(self._project_opened)

    @property
    def playing(self):
        return self.session is not None

    @property
    def building(self):
        return self.builder.busy

    def toggle(self):
        if self.playing:
            self.stop()
        elif not self.building:
            self.workspace.finish_typing()
            if self._has_scripts():
                self._build(play=True)
            else:
                self._start()

    def build(self):
        if self.playing or self.building:
            return
        if self._has_scripts():
            self._build(play=False)
        else:
            log.warning(str(tr("scripts.none")))

    def _has_scripts(self):
        return bool(self.workspace.project) and scripts.has_scripts(self.workspace.project)

    def _build(self, play):
        self.play_after_build = play
        log.info(str(tr("scripts.building")))
        self.builder.build(self.workspace.project)
        self.changed.emit()

    def _built(self):
        log.info(str(tr("scripts.built")))
        self._refresh_components()
        if self.play_after_build:
            self._start()
        self.changed.emit()

    def _failed(self):
        log.error(str(tr("scripts.failed")))
        self.changed.emit()

    def _project_opened(self, project):
        self.stop()
        self.builder.stop()
        scripts.load_components(project)        # код проекта при открытии не запускается

    def _refresh_components(self):
        """В коде появились новые поля: дописать их объектам сцены."""
        scene = self.doc.data["scene"]
        SECTIONS["scene"].repair(scene)
        self.doc.changed.emit("scene", set(scene))

    # --- игра -------------------------------------------------------------------
    def _start(self):
        project = self.workspace.project
        game = scripts.game_dll(project) if self._has_scripts() else "none"
        self.session = PlaySession(self.doc.data["scene"], game)
        self.session.printed.connect(log.info)
        self.session.error.connect(lambda m: log.error(str(tr(m["key"])) if "key" in m else m.get("text", "")))
        self.session.missing.connect(lambda: self._ended("engine.missing"))
        self.session.ended.connect(lambda: self._ended("play.crashed"))
        self.view.show_session(self.session)
        self.session.start()
        self.changed.emit()

    def _ended(self, key):
        log.error(str(tr(key)))
        self.stop()

    def stop(self):
        if self.session:
            session, self.session = self.session, None
            self.view.show_session(None)
            session.stop()
            session.deleteLater()
            self.changed.emit()

    def close(self):
        self.stop()
        self.builder.stop()
