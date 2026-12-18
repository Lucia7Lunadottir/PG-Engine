"""Связывает переводы игры с файлами CSV, игрой и холстом."""
import logging
from pathlib import Path

from PyQt6.QtCore import QObject, QTimer
from PyQt6.QtGui import QGuiApplication

from ..core import texts
from ..kit import tr
from ..core.free_name import free_path

log = logging.getLogger("pg")
# через сколько мс правка видна в идущей игре
FOLDER = "Localization"
LIVE = 400


class TextActions(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.doc = window.doc
        self.workspace = window.workspace
        self.panel = window.texts
        self.loaded = {}
        self.timer = QTimer(self, singleShot=True, interval=LIVE)
        self.timer.timeout.connect(self._to_game)
        window.inspector.create_text = self.create
        self.panel.new_table.connect(self.new)
        self.panel.preview_changed.connect(self._preview)
        self.workspace.project_opened.connect(lambda _folder: self._load())
        self.workspace.saving.connect(self.save)
        window.play.starting.connect(self._safe_save)
        self.doc.loaded.connect(self._keep)
        self.doc.changed.connect(lambda section, _ids: section == "texts" and self._changed())
        QGuiApplication.instance().applicationStateChanged.connect(self.look_at_disk)
        self._load()

    def _load(self):
        self.loaded = texts.files(self.workspace.project)
        self._keep(dict(self.loaded))

    def _keep(self, tables=None):
        """Открыли другую сцену: таблицы те же, что были на диске."""
        self.doc.data["texts"] = dict(self.loaded) if tables is None else tables
        self._show()

    def _show(self):
        self.panel.refresh()
        self.window.inspector.refresh()
        self._words()

    def _changed(self):
        self._words()
        if self.window.play.playing:
            self.timer.start()

    # --- язык -------------------------------------------------------------------------
    def _words(self):
        """Холст в редакторе показывает переводы, а не запасные слова."""
        self.window.ui_page.model.use_words(texts.words(self.doc.data["texts"], self.doc.language))

    def _preview(self, language):
        self.doc.language = language
        self._show()

    # --- файлы -----------------------------------------------------------------------------
    def save(self):
        project = self.workspace.project
        for file, table in self.doc.data["texts"].items() if project else ():
            if table == self.loaded.get(file):
                continue
            path = Path(project) / file
            old = path.read_bytes().decode("utf-8") if path.exists() else ""
            if old and file in self.loaded and texts.parse(old) not in (self.loaded[file], table):
                path = free_path(path.parent, f"{path.stem} ({tr('page.conflict')})", path.suffix)
                log.warning("%s %s", tr("page.conflict_told"), path.name)      # чужую правку не затираем
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes((("﻿" if old.startswith("﻿") else "") + texts.write(table, "\r\n" if "\r\n" in old else "\n")).encode())
            self.loaded[file] = table

    def look_at_disk(self, _state=None):
        """Вернулись в редактор: таблицу могли поправить в Excel. Что не трогали здесь, берём оттуда."""
        if not self.workspace.project:
            return
        mine = self.doc.data["texts"]
        disk = texts.files(self.workspace.project, {str(Path(path_key).parent) for path_key in mine} | {FOLDER})
        fresh = {key: value for key, value in disk.items() if mine.get(key) == self.loaded.get(key) and value != mine.get(key)}
        gone = [path_key for path_key in self.loaded if path_key not in disk and mine.get(path_key) == self.loaded[path_key]]
        if fresh or gone:
            self.loaded.update(fresh)
            for file_key in gone:
                del self.loaded[file_key]
            self._keep({key: value for key, value in {**mine, **fresh}.items() if key not in gone})

    def _to_game(self):
        if session := self.window.play.session:
            self._safe_save()
            session.send(type="refresh")

    def _safe_save(self):
        try:
            self.save()
        except OSError as error:
            self.workspace.error("file.save_failed", error)

    def new(self, name):
        if not self.workspace.project:
            return self.workspace.explain("assets.no_project")
        path = free_path(Path(self.workspace.project) / FOLDER, name.replace("/", "_"), ".csv")
        languages = texts.languages(self.doc.data["texts"]) or ("Russian", "English")
        file = path.relative_to(self.workspace.project).as_posix()
        self.doc.edit("texts.change", "texts", {file: texts.empty(languages)})
        self.panel.open(file)

    def create(self, key):
        """Из поля «ключ»: такого ключа ещё нет."""
        if not self.doc.data["texts"]:
            self.new("Main")
        if self.doc.data["texts"]:
            self.panel.create_key(key)
            self.window.docks["texts"].raise_()
