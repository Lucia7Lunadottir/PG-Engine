"""Команды пульта для страницы модели в «Свойствах» (engine/src/PG.Editor/Inspector/ModelMaterials.cs): общий материал модели
для всех её объектов и «Достать материалы» (материалы из файла модели — отдельными .pgmat)."""
from pathlib import Path

from ..core.assets import glb, mesh_materials, model_import
from .remote_base import RemoteError, command, edit


class ModelCommands:
    def _model_record(self, id):
        """Папка проекта и запись модели; нет — отказ."""
        project = self.window.workspace.project
        if id not in self.doc.data["models"] or not project:
            raise RemoteError(f"no model {id}")
        return Path(project), self.doc.data["models"][id]

    @command
    def model_materials(self, id):
        """Material slots of a model: [[slot key, name in the model, the .pgmat file all its objects use ("" — none)]]."""
        project, record = self._model_record(id)
        links = record.get("Materials", {})
        return [[key, name, mesh_materials.find(links, key, name)] for key, name in mesh_materials.parts_of(project, id)]

    @edit
    def model_remap(self, id, slot, file):
        """Give a model's material slot a .pgmat file for all objects with this model ("" — take it away). An object's own slot still wins."""
        project, record = self._model_record(id)
        parts = mesh_materials.parts_of(project, id)
        if slot not in [key for key, _name in parts]:
            raise RemoteError(f"the model has no slot {slot}")
        links = mesh_materials.keyed(record.get("Materials", {}), parts)       # старые записи по имени — на ключи
        if file:
            links[slot] = str(file)
        else:
            links.pop(slot, None)
        self.doc.patch("model.remap", "models", id, ["Materials"], links)

    @edit
    def model_extract(self, id):
        """Extract Materials: materials from the model file become separate .pgmat files, and the model is linked to them."""
        project, _record = self._model_record(id)
        model = project / id
        try:
            model_import.import_model(project, model)
        except (OSError, ValueError) as error:
            raise RemoteError(str(error)) from error
        self.doc.patch("model.extract", "models", id, ["Materials"], model_import.read_settings(model)["Materials"])

    @command
    def lod_preview(self, id):
        """LOD levels of a model as its settings are now (with unsaved edits): {levels: [{triangles, image}], screens, impostor, cull} or {busy: true} while the engine renders them."""
        project, record = self._model_record(id)
        preview = self.window.lod_preview
        answer = preview.get(project / id, {key: value for key, value in record.items() if key != "Materials"})
        return answer if answer is not None else {"busy": True}

    @command
    def model_nodes(self, id=""):
        """Parts (mesh nodes) of a model for the LOD rows: the given model, or the model the Inspector shows now."""
        panel = self.window.inspector
        if not id and panel.section == "models":
            id = panel.item_id or ""
        project, _record = self._model_record(id)
        try:
            return glb.mesh_nodes(project / id)
        except (OSError, ValueError) as error:
            raise RemoteError(str(error)) from error

