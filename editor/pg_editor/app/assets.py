"""Файлы проекта в сцене: модели, материалы, картинки. Перетаскивание откуда угодно."""
from pathlib import Path
import filecmp
import shutil

from PyQt6.QtCore import QObject, pyqtSignal

from ..core.assets import data_files, model_import
from ..core import presets, schema
from ..core.anim import rigs
from ..core.assets.asset_files import SUFFIX, MaterialFiles
from ..core.document import write_file
from ..core.shapes import learn_model
from ..engine.blender import ModelConverter
from .pony_watch import PonyWatch
from ..kit import tr
from ..core.log import log
from ..core.free_name import free_path
from .project_link import CONVERTIBLE
from . import unity

MODELS = (".glb", ".gltf")
TEXTURES = (".png", ".jpg", ".jpeg", ".bmp", ".tga")
# куда кладём файл, брошенный снаружи
HOMES = {**dict.fromkeys(MODELS + CONVERTIBLE, "Models"), **dict.fromkeys(TEXTURES, "Textures"), SUFFIX: "Materials",
         **dict.fromkeys((".wav", ".ogg", ".mp3", ".flac"), "Audio"), ".cs": "Scripts", ".anim": "Animations"}


class AssetActions(QObject):
    sound_dropped = pyqtSignal(object, object)      # файл, место
    made = pyqtSignal(str)                  # создан файл: его надо назвать
    settings_opened = pyqtSignal(str)       # раздел: materials или models

    def __init__(self, doc, workspace, viewport):
        super().__init__(workspace)
        self.doc = doc
        self.workspace = workspace
        self.viewport = viewport
        self.files = MaterialFiles()
        self.converter = ModelConverter()
        self.place_at = None
        workspace.project_opened.connect(self._project_opened)
        workspace.saving.connect(lambda: self.files.save(doc))
        self.converter.done.connect(self._converted)
        self.converter.failed.connect(lambda key: log.error(str(tr(key))))
        self.ponies = PonyWatch(workspace, self)          # .pony пересохранили — .glb заново

    def _project_opened(self, folder):
        self.files.open_project(folder)
        for model in sorted((Path(folder) / "Models").rglob("*.glb")):
            if not model.name.startswith(".") and not model_import.imported(model):
                self._import(model)

    # --- снаружи — в проект -------------------------------------------------------------
    def bring(self, path, folder=None):
        """Файл проекта: свой — как есть, чужой — копия. None, если скопировать не вышло."""
        if not self.workspace.project:
            return self.workspace.explain("assets.no_project")
        path, project = Path(path), Path(self.workspace.project)
        if path.resolve().is_relative_to(project.resolve()):
            return path
        home = Path(folder) if folder else project / HOMES.get(path.suffix.lower(), "")
        try:
            home.mkdir(parents=True, exist_ok=True)
            same = home / path.name
            if folder is None and same.is_file() and filecmp.cmp(path, same, shallow=False):
                return same                     # этот файл уже приносили
            target = free_path(home, path.stem, path.suffix)
            shutil.copy2(path, target)
        except OSError as error:
            self.workspace.error("file.save_failed", error)
            return None
        log.info("%s %s", tr("assets.added"), target.relative_to(project))
        return target

    def bring_all(self, paths, folder):
        """Бросили файлы в панель «Проект»."""
        for path in unity.expanded(paths):
            if unity.is_unity(path) and self.workspace.project:
                unity.bring(self.workspace.project, path, folder)
                continue
            copy = self.bring(path, folder) if path.is_file() and self.workspace.project else None
            if copy and copy.suffix.lower() == ".glb":
                self._import(copy)
            elif copy and copy.suffix.lower() in CONVERTIBLE:
                self.convert(copy)

    # --- материалы ------------------------------------------------------------------------
    def new_material(self, folder):
        path = free_path(folder, str(tr("material.name")), SUFFIX)
        try:
            self.files.create(path)
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        self.made.emit(str(path))

    def new_data(self, folder, kind):
        """Новый файл данных класса kind."""
        path = free_path(folder, kind, data_files.SUFFIX)
        try:
            data_files.save(path, data_files.make(kind))
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        self.made.emit(str(path))

    def open_settings(self, path):
        """Щёлкнули по файлу: показать в «Свойствах» его настройки."""
        self.open_many([path])

    def open_many(self, paths):
        """Выделили несколько файлов в «Проекте»: «Свойства» покажут общие поля, правка поменяет все (её 10.12).
        Файлы разного вида (материал и модель) вместе не правятся — тогда ничего не показываем."""
        opened = []
        try:
            for path in paths:
                if (found := self._open_one(path)) is not None:
                    opened.append(found)
        except (OSError, ValueError) as error:
            return self.workspace.error("material.bad", error)
        sections = {section for section, _key in opened}
        if len(sections) != 1:
            return
        section = sections.pop()
        self.doc.select(section, [key for _section, key in opened])
        self.settings_opened.emit(section)

    def _open_one(self, path):
        """(раздел документа, ключ) для файла с настройками; None — у файла их нет."""
        suffix = Path(path).suffix.lower()
        if suffix == SUFFIX:
            return "materials", self.files.open(self.doc, path)
        if suffix == data_files.SUFFIX:
            return "data", self.files.open_data(self.doc, path)
        if suffix in MODELS:
            return "models", self.files.open_model(self.doc, path)
        if suffix in TEXTURES:
            return "textures", self.files.open_texture(self.doc, path)
        return None

    def material_for(self, texture):
        """Материал с этой картинкой; второй раз тот же самый."""
        path = Path(self.workspace.project) / "Materials" / f"{model_import.safe(texture.stem)}{SUFFIX}"
        if not path.exists():
            path.parent.mkdir(exist_ok=True)
            write_file(path, {**schema.defaults(schema.MATERIAL), "Texture": self.files.key(texture)})
        return path

    # --- бросили файл на сцену ------------------------------------------------------------------
    def drop(self, path, point, pos):
        if not self.workspace.project:
            return self.workspace.explain("assets.no_project")
        path = unity.bring(self.workspace.project, path) if unity.is_unity(path) else self.bring(path)
        if path is None:
            return
        suffix = path.suffix.lower()
        if suffix in MODELS:
            self.place_model(path, point)
        elif suffix in CONVERTIBLE:
            self.convert(path, point)
        elif suffix in TEXTURES:
            self._paint(self.material_for(path), self.viewport.context.pick(pos))
        elif suffix == SUFFIX:
            self._paint(path, self.viewport.context.pick(pos))
        elif suffix in (".wav", ".mp3", ".ogg", ".flac"):
            self.sound_dropped.emit(path, point)
        else:
            self.workspace.place_prefab(str(path), point)

    def _paint(self, material, target):
        if target and "MeshRenderer" in self.doc.data["scene"][target]["components"]:
            self.doc.patch("edit.material", "scene", target, ["components", "MeshRenderer", "Material"], self.files.key(material))

    # --- модели ---------------------------------------------------------------------------------
    def _import(self, model):
        if model.suffix.lower() != ".glb":
            return
        try:
            made = model_import.import_model(self.workspace.project, model)
        except (OSError, ValueError) as error:
            return log.error("%s: %s", model.name, error)
        if made:
            log.info(str(tr("model.imported", model.name, len(made))))

    def place_model(self, path, point):
        if point is None or not self.workspace.project:
            return
        path = Path(path)
        if not model_import.imported(path):
            self._import(path)
        item = presets.make(self.doc, "model")
        settings = model_import.read_settings(path)
        item["name"] = path.stem
        item["components"]["MeshRenderer"]["Model"] = self.files.key(path)
        item["components"]["Transform"]["Position"] = [round(coordinate, 3) for coordinate in (point.x(), point.y(), point.z())]
        if settings["Collider"] != "None":
            item["components"]["Collider"] = {**schema.defaults(schema.COMPONENTS["Collider"]), "Shape": settings["Collider"]}
        presets.add(self.doc, item)

    def _converted(self, path):
        log.info("%s %s", tr("model.ready"), path)
        self._import(Path(path))
        point, self.place_at = self.place_at, None
        if point is not None:
            self.place_model(path, point)

    def listen(self, engine):
        """Движок рассказывает о моделях: размер и скелет (core/rigs.py); о скелете можно и спросить."""
        engine.model.connect(self.model_loaded)
        rigs.ask = lambda name: engine.send(type="rig", name=name)

    def model_loaded(self, message):
        learn_model(message["name"], message["min"], message["max"])
        rigs.learn(message["name"], message.get("rig"))
        self.viewport.update()

    def convert(self, path, point=None):
        """OBJ, FBX, BLEND, PONY: рядом появится .glb; если файл бросили на сцену, модель встанет туда."""
        if not self.converter.busy:
            self.place_at = point
        log.info("%s %s", tr("model.converting"), Path(path).name)
        self.converter.convert(path)
