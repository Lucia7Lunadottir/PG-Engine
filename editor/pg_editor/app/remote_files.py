"""Команды пульта для файлов проекта в новых «Свойствах»: скрипт и звук (PG.Editor/Inspector/SectionPage.cs, SoundPage.cs).
Звук играет тот же плеер редактора, что и у старых «Свойств»: послушать можно только одно сразу."""
from pathlib import Path

from ..core import schema
from ..core.assets import glb, mesh_materials, script_files, texture_info
from ..kit import tr
from .remote_base import RemoteError, command


class FileCommands:
    def _file(self, path):
        if not Path(path).is_file():
            raise RemoteError(f"no file {path}")
        return str(path)

    @command
    def texture_info(self, id):
        """A texture of the project for the preview: width, height and one line «1024 × 512 · 340 KB · alpha · → 256 × 128»."""
        found = texture_info.info(Path(self.window.workspace.project or ".") / id)
        if found is None:
            raise RemoteError(f"not a picture: {id}")
        size = int(self.doc.data["textures"].get(id, {}).get("MaxSize", 8192) or 8192)
        return {"width": found["width"], "height": found["height"], "line": texture_info.line(found, size)}

    @command
    def open_script(self, path):
        """Open a script file of the project in the code editor."""
        self.window.inspector.script_wanted.emit(self._file(path))

    @command
    def sound_look(self, path):
        """Ask for a sound's length and picture; the answer comes later as a "sound_look" message."""
        self.window.sound.link.look(self._file(path))

    @command
    def sound_play(self, path, start=0.0, loop=None):
        """Listen from start seconds; loop — [start, end] seconds to repeat, or none. Where it plays comes as "sound_at" messages."""
        self.window.sound.play(self._file(path), float(start), tuple(loop) if loop else None)

    @command
    def sound_stop(self):
        """Stop listening."""
        self.window.sound.link.silence()

    @command
    def sound_loop(self, path, start, end):
        """Keep loop marks in the file's passport: start and end seconds; zeros — no loop."""
        self.window.sound.set_loop(self._file(path), float(start), float(end))

    @command
    def point_at(self, scope, key):
        """Show where a reference points (scope scene — the object in the hierarchy, asset — the file in the Project). Selection stays."""
        if scope not in ("scene", "asset"):
            raise RemoteError("scope is scene or asset")
        self.window.inspector.point_at(scope, key)

    @command
    def key_field(self, section, path, value):
        """Animation key for an Inspector field at the current time, as the I key over a field does."""
        self.window.clips.key_field(section, tuple(path), value)

    @command
    def open_asset(self, path):
        """Show a project file's settings in the Inspector (a material, a model…), as clicking it in the Project does."""
        self.window.assets.open_settings(Path(self.window.workspace.project or ".") / path)

    @command
    def model_contents(self, id):
        """What is inside a model (a record of the models section): meshes with triangles, materials with their files, clips, shapes, bones."""
        record = self.doc.data["models"].get(id)
        if record is None or not self.window.workspace.project:
            raise RemoteError(f"no model {id}")
        try:
            inside = glb.contents(Path(self.window.workspace.project) / id)
        except (OSError, ValueError) as error:
            raise RemoteError(str(error)) from error
        links = record.get("Materials", {})
        materials = [[name, mesh_materials.find(links, f"#{number}", name)] for number, name in enumerate(inside["materials"])]
        return {"meshes": [[mesh_key, mesh] for mesh_key, mesh in inside["meshes"].items()], "materials": materials,
                "clips": inside["clips"], "shapes": inside["shapes"], "bones": inside["bones"]}

    @command
    def missing_script(self, component):
        """A component that has no description (its script was deleted or is not built yet): what to tell about it —
        the component and the file to bring back; "" — the component is known."""
        if not schema.is_missing(str(component)):
            return ""
        project = self.window.workspace.project
        file = script_files.last_file(project, component) if project else f"Scripts/{component}.cs"
        return str(tr("inspector.missing_script", component, file))
