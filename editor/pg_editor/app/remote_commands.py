"""Что агент может сделать с редактором. Новая команда = метод с @command: в списке она появится сама.

Все правки идут через документ, поэтому человек отменит любую из них обычным Ctrl+Z.
"""
import inspect
from pathlib import Path
import tempfile
import uuid

from ..core import field_choices, presets, schema
from ..core.assets import mesh_materials
from .inspector_sources import SOURCES
from ..core.log import log
from .remote_base import COMMANDS, RemoteError, command
from .remote_bakes import BakeCommands
from .remote_edits import EditCommands
from .remote_graphs import GraphCommands
from .remote_files import FileCommands
from .remote_pictures import PictureCommands
from .remote_inspector import InspectorCommands
from .remote_play import PlayCommands
from .remote_project import ProjectCommands
from .remote_animation import AnimationCommands
from .remote_build import BuildCommands
from .remote_canvas import CanvasCommands
from .remote_console import ConsoleCommands
from .remote_hierarchy import HierarchyCommands
from .remote_input import InputBindingCommands, InputCommands
from .remote_interface import InterfaceCommands
from .remote_layers import LayersCommands
from .remote_tiles import TilesCommands
from .remote_sprites import SpritesCommands
from .remote_bones import BonesCommands
from .remote_logic import LogicCommands
from .remote_menus import MenuCommands
from .remote_animator import AnimatorCommands
from .remote_mixer import MixerCommands
from .remote_models import ModelCommands
from .remote_pages import PageCommands
from .remote_settings import SettingsCommands
from .remote_profiler import ProfilerCommands
from .remote_texts import TextsCommands
from .remote_terrain import TerrainCommands
from .remote_timeline import TimelineCommands

def describe():
    """[{name, description, parameters: {имя: обязателен}}]"""
    return [{"name": name, "description": inspect.getdoc(method),
             "parameters": {parameter.name: parameter.default is parameter.empty for parameter in list(inspect.signature(method).parameters.values())[1:]}}
            for name, method in COMMANDS.items()]


class RemoteCommands(EditCommands, CanvasCommands, InspectorCommands, HierarchyCommands, ConsoleCommands, AnimationCommands, ProfilerCommands, MixerCommands, AnimatorCommands, TextsCommands, InputCommands, InputBindingCommands, InterfaceCommands, LayersCommands, TilesCommands, SpritesCommands, BonesCommands, LogicCommands, MenuCommands, ModelCommands, PageCommands, SettingsCommands, ProjectCommands, BuildCommands, TerrainCommands, TimelineCommands, FileCommands, GraphCommands, PictureCommands, BakeCommands, PlayCommands):
    def __init__(self, window):
        self.window = window
        self.doc = window.doc
        self.history = []
        window.console.written.connect(lambda level, text: self.history.append({"level": level, "text": text}))

    def run(self, name, arguments):
        if name not in COMMANDS:
            raise RemoteError(f"unknown command {name!r}; known: {', '.join(COMMANDS)}")
        try:
            inspect.signature(COMMANDS[name]).bind(self, **arguments)
        except TypeError as error:
            raise RemoteError(str(error)) from error
        return COMMANDS[name](self, **arguments)

    def pressed(self, name, id):
        """Кнопка компонента в «Свойствах»: отказ — строкой в «Консоли», а не падением редактора."""
        try:
            return self.run(name, {"id": id})
        except RemoteError as error:
            log.warning("%s", error)
            return None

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
        return [{"id": entity_id, "name": entity["name"], "parent": entity["parent"], "active": entity["active"], "folder": entity["folder"],
                 "components": list(entity["components"])} for entity_id, entity in self.doc.ordered("scene")]

    @command
    def get(self, id):
        """Full data of one entity with all component values."""
        return self._entity(id)

    @command
    def components(self):
        """Every component type and its fields."""
        return {name: {field.name: {"kind": field.kind, "default": field.default, **({"options": list(field.options)} if field.options else {})}
                       for field in fields if field.kind != "hidden"} for name, fields in schema.COMPONENTS.items()}

    @command
    def choices(self, id, component, field, kind="", row=-1):
        """What a list field can be set to: [[value, title]] (clips, bones, mixer groups). kind — the field's kind, for fields that are not component fields (a clip on a Timeline track)."""
        found = next((found_field for found_field in schema.COMPONENTS.get(component, ()) if found_field.name == field), None)
        if found is None and not kind:
            raise RemoteError(f"no field {component}.{field}")
        # kind главнее: поле строки списка (Events → Element) спрашивают по имени всего списка, а вид у него свой
        listed = field_choices.choices(self.doc, self.window.workspace.project, id, kind or found.kind, component, field, row)
        if listed is None:
            raise RemoteError(f"{component}.{field} is not a list field")
        return [list(pair) for pair in listed]

    @command
    def listen(self, path):
        """Play a sound file of the project in the editor; the same file again stops it."""
        full = Path(self.window.workspace.project or ".") / path
        if not full.is_file():
            raise RemoteError(f"no file {path}")
        self.window.sound.listen(str(full))

    @command
    def materials_of(self, id):
        """Materials the entity uses, read into the document: [{key, title, groups: [{title, path, fields}]}] — to edit them right on the object."""
        item = self.doc.data["scene"].get(id)
        mesh = (item or {"components": {}})["components"].get("MeshRenderer")
        project = self.window.workspace.project
        result = []
        for key in mesh_materials.used(self.doc, project, mesh) if mesh and project else ():
            try:
                key = self.window.assets.files.open(self.doc, Path(project) / key)
            except (OSError, ValueError):
                continue                    # испорченный файл: о нём скажут, когда его откроют
            groups = SOURCES["materials"].groups([self.doc.data["materials"][key]])
            result.append({"key": key, "title": Path(key).stem,
                           "groups": [{"title": group.title, "path": list(group.path), "fields": schema.plain({group.title: group.fields})[group.title]} for group in groups]})
        return result

    @command
    def get_material(self, key):
        """A material's values, as edited right now."""
        if key not in self.doc.data["materials"]:
            raise RemoteError(f"material {key} is not open")
        return self.doc.data["materials"][key]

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

    # --- остальное ---------------------------------------------------------------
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
        log.info("🤖 %s %s", name, " ".join(f"{key}={value}" for key, value in arguments.items()))
