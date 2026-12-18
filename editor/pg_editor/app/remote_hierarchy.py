"""Команды пульта для окна «Иерархия» (оно на C#: engine/src/PG.Editor/Hierarchy/HierarchyWindow.cs): что в сцене,
выделить, переименовать, перенести, меню. Сами дела делают app/hierarchy.py и документ — поэтому всё отменяется Ctrl+Z."""
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QVector3D

from .. import commands
from ..core import presets, scene_ops
from ..kit import tr
from .remote_base import RemoteError, command, edit


class HierarchyCommands:
    @command
    def hierarchy(self):
        """What the Hierarchy shows: rows (id, name, parent, working, folder, prefab, icon), selection, the skeleton of the selected model, the pointed object."""
        # prefab — имя префаба, если открыт он, а не сцена (режим префаба): «Иерархия» показывает «‹ имя» над списком
        return {**self.window.hierarchy.state(), "prefab": self.window.workspace.stage.name}

    @command
    def prefab_close(self):
        """«‹» в шапке «Иерархии»: выйти из префаба к сцене (спросит про несохранённое)."""
        return self.window.workspace.stage.close()

    @command
    def entity_icons(self):
        """Icon files of scene objects by id — the same icons the Hierarchy shows (for object lists in C# windows)."""
        return {entity_id: self.window.hierarchy.icon(entity) for entity_id, entity in self.doc.data["scene"].items()}

    @command
    def hierarchy_select(self, ids, bone=""):
        """Select these objects, as clicking rows does; bone — a bone of the skeleton branch was clicked."""
        self.window.hierarchy.select(list(ids), str(bone or ""))

    @command
    def hierarchy_focus(self):
        """Show the selected object where it is edited (double click on a row)."""
        self.window.hierarchy.focus_requested.emit()

    @edit
    def hierarchy_rename(self, id, name):
        """Rename an object."""
        self._entity(id)
        if str(name).strip():
            self.doc.patch("edit.rename", "scene", id, ["name"], str(name).strip())

    @edit
    def hierarchy_drop(self, ids, target, place):
        """Move objects in the tree: into the target, above or below it (target empty — to the scene root). One undo."""
        if place not in ("into", "above", "below"):
            raise RemoteError("place is into, above or below")
        moved = [item_id for item_id in ids if item_id in self.doc.data["scene"]]
        scene_ops.reparent(self.doc, moved, target or None, place)

    @edit
    def hierarchy_place_files(self, files, target, place):
        """Files dropped onto the Hierarchy from Project (prefab, model, Unity prefab): put them into the scene and then
        into the target, above or below it (target empty — scene root), like dragging a prefab into the Unity hierarchy."""
        if place not in ("into", "above", "below"):
            raise RemoteError("place is into, above or below")
        scene = self.doc.data["scene"]
        before = set(scene)
        for path in files:
            self.window.assets.drop(str(path), QVector3D(0, 0, 0), QPointF(-1, -1))
        added = [item_id for item_id in scene if item_id not in before]
        roots = [item_id for item_id in added if scene[item_id]["parent"] not in added]
        if roots and (target or place != "into"):
            scene_ops.reparent(self.doc, roots, target or None, place)
        return roots

    @command
    def hierarchy_drag(self, ids):
        """Rows were dragged out of the Hierarchy: the editor carries them on (to a reference field, to Project)."""
        self.window.hierarchy.carry(list(ids))

    @command
    def hierarchy_menu(self, id=""):
        """What the context menu offers for the object under the mouse (empty — for the scene): presets by group and editor commands."""
        create = [{"title": str(tr(f"group.{group}")), "items": [{"preset": name, "title": str(tr(f"preset.{name}"))} for name in names]}
                  for group, names in presets.menu_groups().items()]
        offered = [offered_command for offered_command in commands.ORGANIZE + commands.PREFAB + commands.EDIT if id or not offered_command.needs_selection]
        return {"create": create, "commands": [{"key": event.key, "title": str(tr(event.key))} for event in offered]}

    @edit
    def hierarchy_run(self, key):
        """Run an editor command by its key (folder.new, edit.duplicate, prefab.apply…), as its menu item does."""
        found = next((event for event in commands.ORGANIZE + commands.PREFAB + commands.EDIT if event.key == key), None)
        if found is None:
            raise RemoteError(f"no command {key!r}")
        self.window.hierarchy.command.emit(found)

    @command
    def hierarchy_prefab(self):
        """Make a prefab of the selected object."""
        self.window.hierarchy.prefab_requested.emit()
