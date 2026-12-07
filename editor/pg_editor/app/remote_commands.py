"""Что агент может сделать с редактором. Новая команда = метод с @command: в списке она появится сама.

Все правки идут через документ, поэтому человек отменит любую из них обычным Ctrl+Z.
"""
import inspect
from pathlib import Path
import tempfile
import uuid

from ..core import presets, schema
from ..core.document import replaced
from ..panels.console import log

COMMANDS = {}


class RemoteError(ValueError):
    """Понятная агенту причина отказа."""


def command(method):
    COMMANDS[method.__name__] = method
    return method


def describe():
    """[{name, description, parameters: {имя: обязателен}}]"""
    return [{"name": name, "description": inspect.getdoc(method),
             "parameters": {p.name: p.default is p.empty for p in list(inspect.signature(method).parameters.values())[1:]}}
            for name, method in COMMANDS.items()]


class RemoteCommands:
    def __init__(self, window):
        self.window, self.doc, self.history = window, window.doc, []
        window.console.written.connect(lambda level, text: self.history.append({"level": level, "text": text}))

    def run(self, name, arguments):
        if name not in COMMANDS:
            raise RemoteError(f"unknown command {name!r}; known: {', '.join(COMMANDS)}")
        try:
            inspect.signature(COMMANDS[name]).bind(self, **arguments)
        except TypeError as error:
            raise RemoteError(str(error)) from error
        return COMMANDS[name](self, **arguments)

    def _entity(self, id):
        if id not in self.doc.data["scene"]:
            raise RemoteError(f"no entity {id!r}")
        return self.doc.data["scene"][id]

    # --- смотреть ---------------------------------------------------------------
    @command
    def status(self):
        """Project, open scene, unsaved changes, whether the game is playing."""
        play = self.window.play
        return {"project": self.window.workspace.project, "scene": self.doc.path, "unsaved": not self.doc.undo.isClean(),
                "playing": play.playing, "paused": play.paused, "building": play.building, "entities": len(self.doc.data["scene"])}

    @command
    def scene(self):
        """List entities: id, name, parent, active, component names."""
        return [{"id": i, "name": e["name"], "parent": e["parent"], "active": e["active"], "folder": e["folder"],
                 "components": list(e["components"])} for i, e in self.doc.ordered("scene")]

    @command
    def get(self, id):
        """Full data of one entity with all component values."""
        return self._entity(id)

    @command
    def components(self):
        """Every component type and its fields."""
        return {name: {f.name: {"kind": f.kind, "default": f.default, **({"options": list(f.options)} if f.options else {})}
                       for f in fields if f.kind != "hidden"} for name, fields in schema.COMPONENTS.items()}

    @command
    def presets(self):
        """Names accepted by 'create'."""
        return list(presets.PRESETS)

    @command
    def console(self, last=50):
        """Latest console messages: level and text."""
        return self.history[-int(last):]

    @command
    def screenshot(self, what="window"):
        """Save a PNG and return its path. what: window, scene or game."""
        views = {"window": self.window, "scene": self.window.viewport, "game": self.window.game_view}
        if what not in views:
            raise RemoteError(f"what must be one of {list(views)}")
        folder = Path(tempfile.gettempdir()) / "pg-engine-shots"
        folder.mkdir(mode=0o700, exist_ok=True)
        path = folder / f"{uuid.uuid4().hex[:8]}.png"
        views[what].grab().save(str(path))
        return str(path)

    # --- менять -----------------------------------------------------------------
    @command
    def create(self, preset, name=None, position=None, parent=None):
        """Create an entity from a preset. Returns its id."""
        if preset not in presets.PRESETS:
            raise RemoteError(f"unknown preset {preset!r}; known: {', '.join(presets.PRESETS)}")
        if parent is not None:
            self._entity(parent)
        item = presets.make(self.doc, preset, parent)
        if name:
            item["name"] = str(name)
        if position is not None:
            item["components"]["Transform"]["Position"] = self._checked("Transform", "Position", position)
        return presets.add(self.doc, item)

    @staticmethod
    def _checked(component, field, value):
        spec = next((f for f in schema.COMPONENTS.get(component, ()) if f.name == field), None)
        if spec is None:
            raise RemoteError(f"no field {component}.{field}")
        if not schema.valid(value, spec) or (spec.options and spec.kind == "enum" and value not in spec.options):
            raise RemoteError(f"{component}.{field} is {spec.kind}" + (f", one of {list(spec.options)}" if spec.options else ""))
        return value

    @command
    def set(self, id, component, field, value):
        """Change one field of a component."""
        entity = self._entity(id)
        if component not in entity["components"]:
            raise RemoteError(f"entity has no {component}; use add_component")
        self.doc.patch("agent", "scene", id, ("components", component, field), self._checked(component, field, value))

    @command
    def add_component(self, id, component):
        """Add a component with default values."""
        if component not in schema.COMPONENTS:
            raise RemoteError(f"unknown component {component!r}")
        if component not in self._entity(id)["components"]:
            self.doc.edit("agent", "scene", {id: replaced(self._entity(id), ("components", component), schema.defaults(schema.COMPONENTS[component]))})

    @command
    def rename(self, id, name):
        """Rename an entity."""
        self._entity(id)
        self.doc.patch("agent", "scene", id, ("name",), str(name))

    @command
    def delete(self, id):
        """Delete an entity and its children. Undoable."""
        self._entity(id)
        self.doc.delete("agent", "scene", [id])

    @command
    def select(self, ids):
        """Select entities so the person sees them."""
        self.doc.select("scene", [i for i in ids if self._entity(i)])

    @command
    def undo(self):
        """Undo the last edit."""
        self.doc.undo.undo()

    @command
    def save(self):
        """Save the scene (only if it already has a file)."""
        if not self.doc.path:
            raise RemoteError("the scene has no file yet: the person must choose one")
        return self.window.workspace.save()

    # --- игра ---------------------------------------------------------------------
    @command
    def play(self):
        """Build scripts and start the game. Check 'status' and 'console' afterwards."""
        if not self.window.play.playing:
            self.window.play.toggle()

    @command
    def stop(self):
        """Stop the game."""
        self.window.play.stop()

    @command
    def build(self):
        """Build C# scripts. Errors appear in 'console'."""
        self.window.play.build()


def announce(name, arguments):
    """Человек видит в консоли всё, что делает агент."""
    if name in ("create", "set", "add_component", "rename", "delete", "undo", "save", "play", "stop", "build"):
        log.info("🤖 %s %s", name, " ".join(f"{k}={v}" for k, v in arguments.items()))
