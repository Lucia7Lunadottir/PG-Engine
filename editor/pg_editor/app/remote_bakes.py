"""Команды пульта и кнопок компонентов: запечь свет, запечь навигацию (app/baking.py), настроить риг."""
from pathlib import Path

from ..kit import tr
from .remote_base import RemoteError, command


class BakeCommands:
    @command
    def bake_light(self, id=None):
        """Bake light probes of the LightProbes component on entity id (or the first one in the scene). Result arrives later in the console."""
        return self._bake(self.window.baking, id)

    @command
    def bake_nav(self, id=None):
        """Bake the navigation map of the NavMesh component on entity id (or the first one); the game then loads it instead of building at start."""
        return self._bake(self.window.nav_baking, id)

    def _bake(self, baking, id):
        if id is not None and id not in self.doc.data["scene"]:
            raise RemoteError(f"no entity {id!r}")
        return baking.bake(id)

    @command
    def rig_setup(self, id):
        """Open the settings of the model used by entity id (or its children): the rig bone chains are edited there. Returns the model path."""
        scene = self.doc.data["scene"]
        if id not in scene:
            raise RemoteError(f"no entity {id!r}")
        family = [id] + [k for k in scene if self._inside(k, id)]
        model = next((m for k in family if (m := scene[k]["components"].get("MeshRenderer", {}).get("Model"))), None)
        if not model:
            raise RemoteError(str(tr("rig.no_model")))
        self.window.assets.open_settings(Path(self.window.workspace.project) / model)
        return model

    def _inside(self, key, root):
        scene = self.doc.data["scene"]
        while (key := scene.get(key, {}).get("parent")) is not None:
            if key == root:
                return True
        return False
