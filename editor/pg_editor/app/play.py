"""Кнопка «Играть»: собрать скрипты, запустить игру, остановить."""
from pathlib import Path

from PyQt6.QtCore import QObject, QTimer, pyqtSignal

from ..core.assets import data_files
from ..core import scene_ops
from ..core.sections import SECTIONS
from ..engine import scripts
from ..engine.console_lines import to_console
from ..engine.game_channel import GameChannel
from ..engine.play import PlaySession
from ..kit import tr
from ..core.log import log
from .play_revert import PlayRevert
from .play_screen import PlayScreen


class PlayController(QObject):
    changed = pyqtSignal()              # началось, закончилось или собирается
    starting = pyqtSignal()             # сейчас начнётся игра
    building_soon = pyqtSignal()        # сейчас начнётся сборка: дописать файлы

    def __init__(self, doc, workspace, view, preview=False):
        """preview — движок «Сцены»: пока игра стоит, окно Game показывает его мир из игровой камеры."""
        super().__init__(workspace)
        self.doc = doc
        self.workspace = workspace
        self.view = view
        self.screen = PlayScreen(workspace.window, view)     # разрешение и полный экран из меню игры
        self.session = None
        self.revert = PlayRevert(doc)
        self.play_after_build = False
        self.engine_watch = None            # app/engine_watch.py: перед игрой собрать изменившийся движок
        self.preview = None
        self.preview_allowed = preview
        view.visibility.connect(self._update_preview)
        view.camera_shown = self._selected_camera
        doc.selected.connect(lambda _s: (view.update(), self._solo()))
        view.wants_mouse = lambda: scene_ops.has_hero(doc)
        doc.changed.connect(lambda _section, _ids: view.wake())
        doc.loaded.connect(view.wake)
        self.builder = scripts.ScriptBuilder()
        self.builder.problem.connect(lambda bad, text: (log.error if bad else log.warning)(text))
        self.builder.built.connect(self._built)
        self.builder.failed.connect(self._failed)
        workspace.project_opened.connect(self._project_opened)

    def _selected_camera(self):
        items = [self.doc.data["scene"][entity_id] for entity_id in self.doc.selection["scene"] if entity_id in self.doc.data["scene"]]
        return items[-1]["components"].get("VirtualCamera") if items else None

    def _solo(self):
        """Игра стоит, выделили виртуальную камеру — «Игра» показывает, что видит она."""
        if self.preview:
            ids = [entity_id for entity_id in self.doc.selection["scene"] if "VirtualCamera" in self.doc.data["scene"].get(entity_id, {"components": ()})["components"]]
            self.preview.send(type="solo", id=ids[-1] if ids else "")
            self.view.wake()

    @property
    def playing(self):
        return self.session is not None

    @property
    def building(self):
        return self.builder.busy or bool(self.engine_watch and self.engine_watch.busy())

    def toggle(self):
        if self.playing:
            self.stop()
        elif not self.building:
            self.workspace.finish_typing()
            if self.engine_watch and self.engine_watch.before_play(self.toggle):
                self.changed.emit()             # движок собирается: игра начнётся сама, на новом
            elif self._has_scripts():
                self._build(play=True)
            else:
                self._start()

    def build(self):
        if self.engine_watch and not self.playing and self.engine_watch.after(self.build):
            return                          # движок пересобирается: скрипты соберутся сразу после него, а не пропадут молча
        if self.playing or self.building:
            return
        if self._has_scripts():
            self._build(play=False)
        elif self.workspace.project and any((Path(self.workspace.project) / "Editor").rglob("*.cs")):
            self.builder.built.emit()       # кода игры нет, но есть расширения редактора
        else:
            log.warning(str(tr("scripts.none")))

    def _has_scripts(self):
        return bool(self.workspace.project) and scripts.has_scripts(self.workspace.project)

    def _build(self, play):
        self.play_after_build = play
        log.info(str(tr("scripts.building")))
        self.building_soon.emit()
        self.builder.build(self.workspace.project)
        self.changed.emit()

    def _built(self):
        log.info(str(tr("scripts.built")))
        self._refresh_components()
        if self.preview and hasattr(self.preview, "use_game_code"):
            self.preview.use_game_code()            # «Сцена» берёт новый код игры: подсказки OnDrawGizmos — новые
        if self.play_after_build:
            self._start()
        self.changed.emit()

    def _failed(self):
        log.error(str(tr("scripts.failed")))
        self.doc.changed.emit("scene", set())          # «Свойства» перестроятся и покажут плашку «скрипты не собрались»
        self.changed.emit()

    def _project_opened(self, project):
        self.stop()
        self._stop_preview()
        self.builder.stop()
        scripts.load_components(project)        # код проекта при открытии не запускается

    def _refresh_components(self):
        """В коде появились новые поля: дописать их объектам сцены."""
        scene = self.doc.data["scene"]
        SECTIONS["scene"].repair(scene)
        if data := data_files.refresh(self.doc):
            self.doc.data["data"].update(data)
            self.doc.changed.emit("data", set(data))
        self.doc.changed.emit("scene", set(scene))

    # --- игра -------------------------------------------------------------------
    def _update_preview(self):
        """Вид из камеры: живёт, только пока его видно и игра не идёт."""
        wanted = self.preview_allowed and self.view.isVisible() and not self.playing
        if wanted and not self.preview:
            self.preview = GameChannel(self.preview_allowed)
            self.preview.ended.connect(self._stop_preview)
            self.view.show_session(self.preview, playing=False)
            self.preview.start()
            self.preview.ready.connect(lambda _device: self._solo())
        elif not wanted:
            self._stop_preview()

    def _stop_preview(self):
        if self.preview:
            session, self.preview = self.preview, None
            if self.view.session is session:
                self.view.show_session(None)
            session.stop()
            session.deleteLater()

    def _start(self):
        self.starting.emit()
        self._stop_preview()
        project = self.workspace.project
        game = scripts.game_dll(project) if self._has_scripts() else "none"
        self.revert.remember()
        self.session = PlaySession(self.doc, game, project)
        self.session.printed.connect(to_console)
        self.session.error.connect(lambda message: log.error(f"{tr(message['key'])} {message.get('text', '')}".strip() if "key" in message else message.get("text", "")))
        self.session.missing.connect(lambda: self._ended("engine.missing"))
        self.session.ended.connect(lambda: self._ended("play.crashed"))
        self.session.quit.connect(lambda _m: QTimer.singleShot(0, self.stop))
        self.session.screen.connect(self.screen.use)
        self.view.show_session(self.session)
        self.session.start()
        self.changed.emit()

    def _ended(self, key):
        log.error(str(tr(key)))
        self.stop()

    def toggle_pause(self):
        if self.session:
            self.session.pause(not self.session.paused)
            self.changed.emit()

    def step(self):
        if self.session:
            if not self.session.paused:
                self.toggle_pause()
            self.session.step()

    @property
    def paused(self):
        return self.session is not None and self.session.paused

    def stop(self):
        if self.session:
            session, self.session = self.session, None
            self.screen.reset()
            self.view.show_session(None)
            session.stop()
            session.deleteLater()
            self.revert.revert()                        # сцена — как до «Играть»
            self.changed.emit()
            self._update_preview()

    def close(self):
        self.preview_allowed = False
        self.stop()
        self._stop_preview()
        self.builder.stop()
