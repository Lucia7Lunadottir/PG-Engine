"""Файлы проекта в сцене: материалы и модели."""
from pathlib import Path

from PyQt6.QtCore import QObject, pyqtSignal

from ..core import presets
from ..core.asset_files import SUFFIX, MaterialFiles
from ..core.shapes import learn_model
from ..engine.blender import ModelConverter
from ..kit import tr
from ..panels.console import log
from ..panels.project import CONVERTIBLE, free_path

MODELS = (".glb", ".gltf")


class AssetActions(QObject):
    material_opened = pyqtSignal()

    def __init__(self, doc, workspace, viewport):
        super().__init__(workspace)
        self.doc, self.workspace, self.viewport = doc, workspace, viewport
        self.files, self.converter = MaterialFiles(), ModelConverter()
        workspace.project_opened.connect(self.files.open_project)
        workspace.saving.connect(lambda: self.files.save(doc))
        self.place_at = None            # куда поставить модель, когда Blender её приготовит
        self.converter.done.connect(self._converted)
        self.converter.failed.connect(lambda key: log.error(str(tr(key))))

    # --- материалы --------------------------------------------------------------
    def new_material(self, folder):
        path = free_path(folder, str(tr("material.name")), SUFFIX)
        try:
            self.files.create(path)
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        self.open_material(path)

    def open_material(self, path):
        try:
            key = self.files.open(self.doc, path)
        except (OSError, ValueError) as error:
            return self.workspace.error("material.bad", error)
        self.doc.select("materials", [key])
        self.material_opened.emit()

    # --- бросили файл на сцену ------------------------------------------------------
    def drop(self, path, point, pos):
        suffix = Path(path).suffix.lower()
        if suffix in MODELS:
            self.place_model(path, point)
        elif suffix in CONVERTIBLE:
            self.convert(path, point)
        elif suffix == SUFFIX:
            self._paint(path, self.viewport.context.pick(pos))
        else:
            self.workspace.place_prefab(path, point)

    def _paint(self, path, target):
        if target and "MeshRenderer" in self.doc.data["scene"][target]["components"]:
            self.doc.patch("edit.material", "scene", target, ["components", "MeshRenderer", "Material"], self.files.key(path))

    def place_model(self, path, point):
        if point is None or not self.workspace.project:
            return
        item = presets.make(self.doc, "model")
        item["name"] = Path(path).stem
        item["components"]["MeshRenderer"]["Model"] = self.files.key(path)
        item["components"]["Transform"]["Position"] = [round(n, 3) for n in (point.x(), point.y(), point.z())]
        presets.add(self.doc, item)

    def _converted(self, path):
        log.info("%s %s", tr("model.ready"), path)
        point, self.place_at = self.place_at, None
        if point is not None:
            self.place_model(path, point)

    def model_loaded(self, message):
        learn_model(message["name"], message["min"], message["max"])
        self.viewport.update()

    def convert(self, path, point=None):
        """OBJ, FBX, BLEND: рядом появится .glb; если файл бросили на сцену, модель встанет туда."""
        if not self.converter.busy:
            self.place_at = point
        log.info("%s %s", tr("model.converting"), Path(path).name)
        self.converter.convert(path)
