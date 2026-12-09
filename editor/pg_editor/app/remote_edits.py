"""Команды пульта, которые меняют сцену. Все идут через документ: отменяются Ctrl+Z."""
from PyQt6.QtGui import QGuiApplication

from ..core import component_ops, presets, rects, scene_ops, schema
from ..core.document import replaced
from .remote_base import RemoteError, command, edit


class EditCommands:
    doc = window = None             # даёт RemoteCommands

    def _entity(self, id):
        if id not in self.doc.data["scene"]:
            raise RemoteError(f"no entity {id!r}")
        return self.doc.data["scene"][id]

    @edit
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
        if spec.kind == "int" and isinstance(value, float) and value.is_integer():
            value = int(value)
        if spec.kind == "vec3" and isinstance(value, list):
            value = [round(v, 5) if isinstance(v, float) else v for v in value]      # из C# числа приходят с хвостами
        if not schema.valid(value, spec) or (spec.options and spec.kind == "enum" and value not in spec.options):
            raise RemoteError(f"{component}.{field} is {spec.kind}" + (f", one of {list(spec.options)}" if spec.options else ""))
        return value

    @edit
    def set(self, id, component, field, value, merge=None):
        """Change one field of a component. Edits with the same merge tag in a row are one undo (dragging a slider)."""
        entity = self._entity(id)
        if component not in entity["components"]:
            raise RemoteError(f"entity has no {component}; use add_component")
        self.doc.patch("agent", "scene", id, ("components", component, field), self._checked(component, field, value),
                       merge=("remote", str(merge)) if merge else None)

    @edit
    def set_fields(self, id, component, values):
        """Change several fields of one component at once: one undo (a UI element's Position and Size)."""
        entity = self._entity(id)
        if component not in entity["components"]:
            raise RemoteError(f"entity has no {component}; use add_component")
        checked = {name: self._checked(component, name, value) for name, value in values.items()}
        component_ops.write(self.doc, [id], component, checked)

    @edit
    def anchor_rect(self, id, across, down, snap=False):
        """Change a UI element's anchors without moving it (Left/Center/Right/Stretch, Top/Center/Bottom/Stretch); snap — also stick it to them."""
        scene = self.doc.data["scene"]
        rect = self._entity(id)["components"].get(rects.RECT)
        if rect is None or across not in rects.ACROSS or down not in rects.DOWN:
            raise RemoteError("needs a RectTransform and anchors from Left/Center/Right/Stretch, Top/Center/Bottom/Stretch")
        parent = scene[id]["parent"]
        around = rects.box_of(scene, parent) if parent in scene else (0, 0, 1920, 1080)
        self.doc.patch("ui.anchors", "scene", id, ["components", rects.RECT], rects.anchored(rect, across, down, around, bool(snap)))

    @edit
    def set_material(self, key, path, value, merge=None):
        """Change one value of a material file (path inside it, like ["Values", "Tint"]); merge — same tag in a row is one undo."""
        record = self.doc.data["materials"].get(key)
        if record is None:
            raise RemoteError(f"material {key} is not open")
        self.doc.edit(f"change {path[-1]}", "materials", {key: replaced(record, tuple(path), value)}, ("remote", str(merge)) if merge else None)

    @edit
    def add_component(self, id, component):
        """Add a component with default values."""
        if component not in schema.COMPONENTS:
            raise RemoteError(f"unknown component {component!r}")
        if component not in self._entity(id)["components"]:
            component_ops.add(self.doc, [id], component)        # и то, без чего он не работает (COMPONENT_NEEDS)

    @command
    def selection(self):
        """Ids of selected entities."""
        return [i for i in self.doc.selection["scene"] if i in self.doc.data["scene"] and not self.doc.data["scene"][i]["folder"]]

    @command
    def exists(self, id):
        """Whether the entity is in the scene."""
        return id in self.doc.data["scene"]

    @edit
    def remove_component(self, id, component):
        """Remove a component (not Transform)."""
        if component == "Transform" or component not in self._entity(id)["components"]:
            raise RemoteError(f"cannot remove {component}")
        component_ops.remove(self.doc, [id], component)

    @edit
    def switch_component(self, id, component, on):
        """Switch a component on or off (the checkbox in its header)."""
        if component not in self._entity(id)["components"]:
            raise RemoteError(f"entity has no {component}")
        component_ops.switch(self.doc, [id], component, bool(on))

    @edit
    def reset_component(self, id, component):
        """Put every field of a component back to its default."""
        if component not in self._entity(id)["components"]:
            raise RemoteError(f"entity has no {component}")
        component_ops.reset(self.doc, [id], component)

    @edit
    def move_component(self, id, component, step):
        """Move a component up (-1) or down (1) in its entity's list."""
        if component not in self._entity(id)["components"]:
            raise RemoteError(f"entity has no {component}")
        component_ops.move(self.doc, [id], component, int(step))

    @command
    def copy_component(self, id, component):
        """Copy a component's values to the clipboard (as the card menu does)."""
        if component not in self._entity(id)["components"]:
            raise RemoteError(f"entity has no {component}")
        QGuiApplication.clipboard().setText(component_ops.to_text(self._entity(id), component))

    @edit
    def paste_component(self, id, component):
        """Paste values copied from the same kind of component."""
        if component not in self._entity(id)["components"]:
            raise RemoteError(f"entity has no {component}")
        if values := component_ops.from_text(QGuiApplication.clipboard().text(), component):
            component_ops.write(self.doc, [id], component, values)

    @command
    def open_code(self, component):
        """Open the script of a component from the project's code."""
        if not schema.is_project_component(component):
            raise RemoteError(f"{component} is not from the project's scripts")
        self.window.inspector.code_wanted.emit(component)

    @edit
    def set_active(self, id, active):
        """Switch an entity on or off."""
        self._entity(id)
        self.doc.patch("agent", "scene", id, ("active",), bool(active))

    @edit
    def set_parent(self, id, parent=None):
        """Move an entity inside another one (or to the root)."""
        self._entity(id)
        if parent is not None:
            self._entity(parent)
        scene_ops.reparent(self.doc, [id], parent, "into")

    @command
    def menu(self, path):
        """Run a menu item of a C# editor extension, e.g. 'Мои/MyWindow'."""
        self.window.extensions.run_menu(path)

    @edit
    def rename(self, id, name):
        """Rename an entity."""
        self._entity(id)
        self.doc.patch("agent", "scene", id, ("name",), str(name))

    @edit
    def delete(self, id):
        """Delete an entity and its children. Undoable."""
        self._entity(id)
        self.doc.delete("agent", "scene", [id])

    @command
    def select(self, ids):
        """Select entities so the person sees them."""
        self.doc.select("scene", [i for i in ids if self._entity(i)])
