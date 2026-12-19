"""Проект и файл сцены: создать, открыть, сохранить. Спрашивает и показывает ошибки."""
from pathlib import Path
import re

from PyQt6.QtCore import QObject, pyqtSignal
from PyQt6.QtWidgets import QApplication, QFileDialog, QInputDialog, QMessageBox

from ..core import layout, presets, prefabs, project_templates
from ..core.document import Document
from ..core.assets.prefab_files import SUFFIX, PrefabFiles
from ..engine.scripts import script_text, write_project
from ..kit import tr
from ..core.log import log
from .editor_memory import EditorMemory

SCENE_FILTER = "PG Scene (*.pgscene)"
FOLDERS = ("Scenes", "Prefabs", "Materials", "Scripts", "Models", "Textures", "Audio")


class Workspace(QObject):
    """
    Открытый проект и его сцена: пункты меню «Файл» (новая, открыть, сохранить, проект) и префабы.
    Здесь же окна с вопросами и ошибками — поэтому слой app, а не core: core окон не показывает.
    """
    project_opened = pyqtSignal(str)    # папка проекта: панели перечитывают файлы
    saving = pyqtSignal()               # сцену сейчас запишут: записать и всё остальное

    def __init__(self, doc, window):
        super().__init__(window)
        self.doc = doc
        self.window = window            # главное окно: родитель для диалогов
        self.project = None             # папка Assets открытого проекта (строка) или None
        self.prefabs = PrefabFiles()
        self.memory = None              # EditorMemory открытого проекта: последняя сцена и камера сцены
        from .prefab_stage import PrefabStage
        self.stage = PrefabStage(self)      # режим префаба (двойной щелчок по .pgprefab)

    def error(self, key, error):
        """Ошибка, после которой нужно решение (не сохранилось, не открылось): в «Консоль» и окном."""
        log.error("%s %s", tr(key), error)
        QMessageBox.warning(self.window, "PG Engine", f"{tr(key)}\n\n{error}")

    def explain(self, key):
        """Подсказка окном: почему действие не сделано (например, «сначала выдели объект»)."""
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
        """Файл → Новая сцена: камера, свет и небо. Сначала спросит про несохранённое."""
        if self.can_discard():
            self.stage.forget()
            self.doc.reset(presets.starter(self.doc))

    def open_scene(self, path):
        """Открыть .pgscene (двойной щелчок в «Проекте»), спросив про несохранённое."""
        if self.can_discard():
            self.load(path)

    def load(self, path):
        """Открыть сцену без вопросов. False — файл не прочитался, открытая сцена осталась как была."""
        self.remember_view()
        try:
            self.doc.load(path)
        except (OSError, ValueError) as error:
            self.error("file.open_failed", error)
            return False
        if self.memory is not None:
            if not self.memory.restore(path):
                self._first_view()
            self.window.viewport.update()
            self.memory.remember(path)
        self.stage.forget()
        log.info("%s %s", tr("file.opened"), path)
        for problem in self.prefabs.refresh(self.doc):
            log.warning("%s %s", tr("prefab.bad"), problem)
        return True

    def save(self):
        """Ctrl+S: в тот же файл, а новую сцену — через «Сохранить как». В режиме префаба — файл префаба. False — не сохранилось."""
        if self.stage.key is not None:
            return self.stage.save()
        if self.doc.path:
            return self.save_to(self.doc.path)
        return self.save_as()

    def save_as(self):
        """Спросить имя файла и сохранить. Чужой существующий файл без вопроса не заменяет."""
        start = str(Path(self.project or Path.home()) / "Scene.pgscene")
        path, _ = QFileDialog.getSaveFileName(self.window, str(tr("file.save_as")), start, SCENE_FILTER)
        if path and not path.endswith(".pgscene"):
            path += ".pgscene"
            if Path(path).exists():             # о замене этого имени диалог не спрашивал
                self.error("file.save_failed", f"{path}: {tr('file.exists')}")
                return False
        return bool(path) and self.save_to(path)

    def save_to(self, path):
        """Сохранить сцену, префабы и всё, что слушает saving (материалы, графы), в этот файл."""
        self.finish_typing()
        try:
            self.prefabs.save(self.doc)
            self.saving.emit()
            self.doc.save(path)
        except OSError as error:
            self.error("file.save_failed", error)
            return False
        log.info("%s %s", tr("file.saved"), path)
        self.remember_view()
        return True

    def remember_view(self):
        """Запомнить в Library открытую сцену и где стоит камера окна «Сцена»: при следующем запуске будет так же."""
        if self.memory is not None and self.doc.path:
            self.memory.remember(self.doc.path)

    # --- проект ---------------------------------------------------------------
    def new_project(self):
        """Файл → Новый проект: выбрать папку, создать Assets/ProjectSettings и первую сцену."""
        folder = QFileDialog.getExistingDirectory(self.window, str(tr("file.new_project")))
        if folder and self.can_discard():
            self.make_project(folder, like_unity=True)

    def open_project(self):
        """Файл → Открыть проект: выбрать папку и показать её."""
        folder = QFileDialog.getExistingDirectory(self.window, str(tr("file.open_project")))
        if folder and self.can_discard():
            self.show_project(folder)

    def make_project(self, folder, like_unity=False, template="3d"):
        """Создать папки и первую сцену (template — шаблон лаунчера, core/project_templates.py); существующие файлы не трогаем."""
        try:
            folder = layout.prepare(folder) if like_unity else layout.content(folder)
            scene = Path(folder) / "Scenes" / "Main.pgscene"
            for name in FOLDERS:
                (Path(folder) / name).mkdir(exist_ok=True)
            if not scene.exists():
                project_templates.of(template).write(folder)      # скрипты и картинки шаблона (у карт)
                fresh = Document()
                fresh.reset(presets.starter(fresh, template))
                fresh.save(scene)
        except OSError as error:
            return self.error("file.save_failed", error)
        self.show_project(folder)

    def show_project(self, folder):
        """Сделать папку открытым проектом: префабы, файл для подсказок в редакторе кода, сцена Main."""
        folder = layout.content(folder)         # окно выбора папки KDE дописывает черту на конце, Path её убирает
        self.remember_view()
        self.project = str(folder)
        self.memory = EditorMemory(folder, self.window.viewport.camera)
        self.prefabs.open_project(folder)
        try:
            write_project(folder)               # чтобы UniPy Studio сразу подсказывала
        except OSError as error:
            log.warning("%s", error)
        self.project_opened.emit(self.project)
        main = self.memory.last_scene() or Path(folder) / "Scenes" / "Main.pgscene"
        if not (main.exists() and self.load(main)):
            self.doc.reset(presets.starter(self.doc))   # чтобы Ctrl+S не записал сцену прошлого проекта

    def _first_view(self):
        """Сцену открыли впервые: у 2D-игры (камера без перспективы) «Сцена» сразу в виде 2D, иначе — обычный вид."""
        flat = any(item["components"].get("Camera", {}).get("Orthographic") for item in self.doc.data["scene"].values())
        camera = self.window.viewport.camera
        camera.look_from("2d" if flat else "perspective")
        if flat:
            from PyQt6.QtGui import QVector3D
            camera.target = QVector3D(0, 0, 0)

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
        """Сделать префаб из выделенного объекта (последнего, если выделено несколько) — файл в Prefabs."""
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
        """Поставить префаб из файла в сцену в точку point (куда бросили мышью)."""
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
        """«Создать → Скрипт»: спросить имя и сделать файл."""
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
            with open(folder / f"{name}.cs", "x", encoding="utf-8") as file:       # "x": существующий файл не затрём
                file.write(script_text(name))
        except OSError as error:
            return self.error("file.save_failed", error)
        log.info("%s %s", tr("scripts.created"), folder / f"{name}.cs")
