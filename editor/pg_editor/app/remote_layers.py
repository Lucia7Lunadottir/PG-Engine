"""Команды пульта для окна «Слои и теги» (оно на C#: engine/src/PG.Editor/Layers/LayersWindow.cs).
Они пишут файл проекта, а не сцену: Ctrl+Z их не отменяет, поэтому это обычные команды, а не правки (@edit завёл бы пустую отмену)."""
from .layers_link import KINDS
from .remote_base import RemoteError, command


class LayersCommands:
    @property
    def _layers(self):
        return self.window.layers

    def _kind(self, kind):
        if kind not in KINDS:
            raise RemoteError(f"no list {kind}: layers or tags")
        return kind

    @command
    def layers_state(self):
        """What the Layers and Tags window shows: the built-in layer, the project's layers and tags, pairs of layers that do not collide."""
        return self._layers.state()

    @command
    def layers_add(self, kind, name):
        """Add a layer (kind = layers) or a tag (kind = tags). False — the name does not fit: it becomes a C# word."""
        return self._layers.add(self._kind(kind), str(name).strip())

    @command
    def layers_remove(self, kind, name):
        """Remove a layer or a tag. False — there is none."""
        return self._layers.remove(self._kind(kind), str(name))

    @command
    def layers_collide(self, a, b, on):
        """Whether two layers collide. False — no such layer."""
        return self._layers.set_collides(str(a), str(b), bool(on))
