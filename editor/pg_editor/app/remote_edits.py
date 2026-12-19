"""Команды пульта, которые меняют сцену. Все идут через документ: отменяются Ctrl+Z."""
from ..core.project_templates import with_model
from ..core import component_ops, presets, scene_ops, schema, ui_templates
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
        if preset in ui_templates.TEMPLATES:
            if parent is not None:
                self._entity(parent)
            return ui_templates.create(self.doc, preset, self.window.workspace.project, self.doc.path, parent)
        if preset not in presets.PRESETS:
            raise RemoteError(f"unknown preset {preset!r}; known: {', '.join(presets.PRESETS)}")
        if parent is not None:
            self._entity(parent)
        item = with_model(presets.make(self.doc, preset, parent), preset, self.window.workspace.project)     # пони — Pony, не капсула
        if name:
            item["name"] = str(name)
        if position is not None:
            item["components"]["Transform"]["Position"] = self._checked("Transform", "Position", position)
        return presets.add(self.doc, item)

    @staticmethod
    def _checked(component, field, value):
        spec = next((found_field for found_field in schema.COMPONENTS.get(component, ()) if found_field.name == field), None)
        if spec is None:
            raise RemoteError(f"no field {component}.{field}")
        if spec.kind == "int" and isinstance(value, float) and value.is_integer():
            value = int(value)
        if spec.kind == "vec3" and isinstance(value, list):
            value = [round(number, 5) if isinstance(number, float) else number for number in value]      # из C# числа приходят с хвостами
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
    def add_component(self, id, component):
        """Add a component with default values."""
        if component not in schema.COMPONENTS:
            raise RemoteError(f"unknown component {component!r}")
        if component not in self._entity(id)["components"]:
            component_ops.add(self.doc, [id], component)        # и то, без чего он не работает (COMPONENT_NEEDS)

    @command
    def selection(self):
        """Ids of selected entities."""
        return [entity_id for entity_id in self.doc.selection["scene"] if entity_id in self.doc.data["scene"] and not self.doc.data["scene"][entity_id]["folder"]]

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
        self.doc.select("scene", [item_id for item_id in ids if self._entity(item_id)])
