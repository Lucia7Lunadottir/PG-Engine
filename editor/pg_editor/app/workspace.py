"""Проект и файл сцены: создать, открыть, сохранить. Спрашивает и показывает ошибки."""
from pathlib import Path
import re

from PyQt6.QtCore import QObject, pyqtSignal
from PyQt6.QtWidgets import QApplication, QFileDialog, QInputDialog, QMessageBox

from ..core import layout, presets, prefabs
from ..core.document import Document
from ..core.assets.prefab_files import SUFFIX, PrefabFiles
from ..engine.scripts import script_text, write_project
from ..kit import tr
from ..panels.console.panel import log

SCENE_FILTER = "PG Scene (*.pgscene)"
FOLDERS = ("Scenes", "Prefabs", "Materials", "Scripts", "Models", "Textures", "Audio")


class Workspace(QObject):
    project_opened = pyqtSignal(str)
    saving = pyqtSignal()               # сцену сейчас запишут: записать и всё остальное

    def __init__(self, doc, window):
        super().__init__(window)
        self.doc, self.window, self.project = doc, window, None
        self.prefabs = PrefabFiles()

    def error(self, key, error):
        log.error("%s %s", tr(key), error)
        QMessageBox.warning(self.window, "PG Engine", f"{tr(key)}\n\n{error}")

    def explain(self, key):
        QMessageBox.information(self.window, "PG Engine", str(tr(key)))

    @staticmethod
    def finish_typing():
        """Дописать значение из поля, которое ещё редактируют."""
        if focus := QApplication.focusWidget():
            focus.clearFocus()

    def can_discard(self):
        """Спросить про несохранённое. False — остаёмся в текущей сцене."""
        self.finish_typing()
        if self.doc.undo.isClean():
            return True
        box = QMessageBox(QMessageBox.Icon.Question, "PG Engine", str(tr("save.question")), parent=self.window)
        save = box.addButton(str(tr("save.yes")), QMessageBox.ButtonRole.AcceptRole)
        drop = box.addButton(str(tr("save.no")), QMessageBox.ButtonRole.DestructiveRole)
        box.setEscapeButton(box.addButton(str(tr("save.cancel")), QMessageBox.ButtonRole.RejectRole))
        box.setDefaultButton(save)
        box.exec()
        return box.clickedButton() is drop or (box.clickedButton() is save and self.save())

    # --- сцена ----------------------------------------------------------------
    def new_scene(self):
        if self.can_discard():
            self.doc.reset(presets.starter(self.doc))

    def open_scene(self, path):
        if self.can_discard():
            self.load(path)

    def load(self, path):
        try:
            self.doc.load(path)
        except (OSError, ValueError) as error:
            self.error("file.open_failed", error)
            return False
        log.info("%s %s", tr("file.opened"), path)
        for problem in self.prefabs.refresh(self.doc):
            log.warning("%s %s", tr("prefab.bad"), problem)
        return True

    def save(self):
        return self.save_to(self.doc.path) if self.doc.path else self.save_as()

    def save_as(self):
        start = str(Path(self.project or Path.home()) / "Scene.pgscene")
        path, _ = QFileDialog.getSaveFileName(self.window, str(tr("file.save_as")), start, SCENE_FILTER)
        if path and not path.endswith(".pgscene"):
            path += ".pgscene"
            if Path(path).exists():             # о замене этого имени диалог не спрашивал
                self.error("file.save_failed", f"{path}: {tr('file.exists')}")
                return False
        return bool(path) and self.save_to(path)

    def save_to(self, path):
        self.finish_typing()
        try:
            self.prefabs.save(self.doc)
            self.saving.emit()
            self.doc.save(path)
        except OSError as error:
            self.error("file.save_failed", error)
            return False
        log.info("%s %s", tr("file.saved"), path)
        return True

    # --- проект ---------------------------------------------------------------
    def new_project(self):
        folder = QFileDialog.getExistingDirectory(self.window, str(tr("file.new_project")))
        if folder and self.can_discard():
            self.make_project(folder, like_unity=True)

    def open_project(self):
        folder = QFileDialog.getExistingDirectory(self.window, str(tr("file.open_project")))
        if folder and self.can_discard():
            self.show_project(folder)

    def make_project(self, folder, like_unity=False, template="3d"):
        """Создать папки и первую сцену (template — шаблон лаунчера: «3d» или «empty»); существующие файлы не трогаем."""
        try:
            folder = layout.prepare(folder) if like_unity else layout.content(folder)
            scene = Path(folder) / "Scenes" / "Main.pgscene"
            for name in FOLDERS:
                (Path(folder) / name).mkdir(exist_ok=True)
            if not scene.exists():
                fresh = Document()
                fresh.reset(presets.starter(fresh, template))
                fresh.save(scene)
        except OSError as error:
            return self.error("file.save_failed", error)
        self.show_project(folder)

    def show_project(self, folder):
        folder = layout.content(folder)         # окно выбора папки KDE дописывает черту на конце, Path её убирает
        self.project = str(folder)
        self.prefabs.open_project(folder)
        try:
            write_project(folder)               # чтобы UniPy Studio сразу подсказывала
        except OSError as error:
            log.warning("%s", error)
        self.project_opened.emit(self.project)
        main = Path(folder) / "Scenes" / "Main.pgscene"
        if not (main.exists() and self.load(main)):
            self.doc.reset(presets.starter(self.doc))   # чтобы Ctrl+S не записал сцену прошлого проекта

    def migrate(self):
        """Старый проект — в Assets, ProjectSettings и Library."""
        if not self.project or not layout.can_migrate(self.project):
            return self.explain("project.already_new" if self.project else "assets.no_project")
        sure = QMessageBox.question(self.window, "PG Engine", str(tr("project.migrate_sure")))
        if sure != QMessageBox.StandardButton.Yes or not self.can_discard():
            return
        try:
            layout.migrate(self.project)
        except (OSError, ValueError) as error:
            return self.error("project.migrate_failed", error)
        self.show_project(self.project)

    # --- префабы --------------------------------------------------------------
    def create_prefab(self):
        chosen = self.doc.selection["scene"]
        if not chosen:
            return self.explain("prefab.select")
        if not self.project:
            return self.explain("prefab.no_project")
        key = self.prefabs.free_key(self.doc.data["scene"][chosen[-1]]["name"], self.doc.data["prefabs"])
        try:
            prefabs.create(self.doc, chosen[-1], key)
            self.prefabs.write(key, self.doc.data["prefabs"][key])
        except prefabs.PrefabError as error:
            return self.explain(str(error))
        except OSError as error:
            return self.error("file.save_failed", error)
        log.info("%s %s", tr("prefab.created"), key)

    def place_prefab(self, path, point):
        if not path.endswith(SUFFIX) or point is None or not self.project:
            return
        try:
            key = self.prefabs.key(path)
            # если образец уже правили в этой сцене, он новее файла
            content = self.doc.data["prefabs"].get(key) or self.prefabs.read(key)
        except (OSError, ValueError) as error:
            return self.error("prefab.bad", error)
        prefabs.instantiate(self.doc, key, content, point)

    # --- скрипты --------------------------------------------------------------
    def ask_script(self, folder):
        name, ok = QInputDialog.getText(self.window, str(tr("scripts.new")), str(tr("scripts.name")), text="Mover")
        if ok:
            self.new_script(folder, name)

    def new_script(self, folder, name):
        """Файл с заготовкой компонента и системы. Скрипты собираются только из папки Scripts."""
        name = name.strip()[:1].upper() + name.strip()[1:]
        if not re.fullmatch(r"[A-Z][A-Za-z0-9]*", name):
            return self.explain("scripts.bad_name")
        home = Path(self.project) / "Scripts"
        folder = Path(folder) if home in (Path(folder), *Path(folder).parents) else home
        try:
            folder.mkdir(exist_ok=True)
            with open(folder / f"{name}.cs", "x", encoding="utf-8") as f:       # "x": существующий файл не затрём
                f.write(script_text(name))
        except OSError as error:
            return self.error("file.save_failed", error)
        log.info("%s %s", tr("scripts.created"), folder / f"{name}.cs")
