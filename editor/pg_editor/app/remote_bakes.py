"""Команды пульта и кнопок компонентов: запечь свет, запечь навигацию (app/baking.py)."""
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
